using Engine;
using Game;

namespace OpenWorkshop;

internal sealed partial class PlatformTransport {
    // A rotating grid has no native translating set to own its block entities.
    // Relinquish slots before ChangeCell so the chest removal callback sees no loot.
    bool LiftLocal(Point3 origin,List<MovingBlock> blocks,MobileRig rig,Matrix local) {
        var removed=new List<MovingBlock>();
        foreach (var b in blocks) {
            var p=origin+b.Offset;
            if (!Placed(p,b.Value)) break;
            var chest=Chest(b) ? m_work.Inventory(p) as ComponentChest : null;
            if (Chest(b) && chest==null) break;
            ComponentChest? cargo=null;
            if (chest!=null) {
                cargo=new ComponentChest { m_slots=chest.m_slots };
                chest.m_slots=[];
            }
            m_change(p,0);
            if (!Air(m_read(p))) {
                if (chest!=null) chest.m_slots=cargo!.m_slots;
                break;
            }
            if (cargo!=null) rig.Attach(SwingLoad.Rotated(b.Offset,local),cargo);
            removed.Add(b);
        }
        if (removed.Count==blocks.Count) return true;
        foreach (var b in removed) {
            var p=origin+b.Offset;
            bool placed=PlaceOrDrop(p,b.Value);
            if (rig.ChestAt(SwingLoad.Rotated(b.Offset,local)) is { } box) ReturnCargo(p,box,placed);
        }
        return false;
    }

    void ReturnCargo(Point3 p,ComponentChest cargo,bool placed=true) {
        if (placed && m_work.Inventory(p) is ComponentChest chest) chest.m_slots=cargo.m_slots;
        else {
            for (int i=0;i<cargo.SlotsCount;i++)
                for (int n=0;n<cargo.GetSlotCount(i);n++) m_drop(p,cargo.GetSlotValue(i));
        }
        cargo.m_slots=[];
    }

    // Keep the original body and all cargo until every destination accepted its
    // block, including real chest entities. A protected cell cancels disassembly.
    bool SeatLocal(Point3 origin,List<MovingBlock> blocks,MobileRig rig,Matrix rotation) {
        var inverse=Matrix.Transpose(rotation);
        foreach (var b in blocks)
            if (!Air(m_read(origin+b.Offset)) || Chest(b) &&
                (rig.ChestAt(SwingLoad.Rotated(b.Offset,inverse))==null || m_work.Inventory(origin+b.Offset)!=null))
                return false;
        int count=0;
        foreach (var b in blocks) {
            var p=origin+b.Offset;
            if (!Air(m_read(p))) break;
            m_change(p,b.Value);
            if (!Placed(p,b.Value)) break;
            count++;
            if (Chest(b) && m_work.Inventory(p) is not ComponentChest) {
                count--;
                m_change(p,0);
                break;
            }
        }
        if (count!=blocks.Count) {
            for (int i=count-1;i>=0;i--) m_change(origin+blocks[i].Offset,0);
            return false;
        }
        foreach (var b in blocks)
            if (Chest(b)) ReturnCargo(origin+b.Offset,rig.ChestAt(SwingLoad.Rotated(b.Offset,inverse))!);
        return true;
    }
}
