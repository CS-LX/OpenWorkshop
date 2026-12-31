using Engine;
using Game;
using SCIENEW.ProductionIO;

namespace OpenWorkshop;

// Mobile stations use set-local coordinates. The host owns all chest slots, even
// in flight. Resolving the entity on each stroke also respects a reloaded world.
internal sealed class MobileRig {
    readonly List<MovingBlock> m_chests = [];
    public readonly List<Station> Parts = [];

    public MobileRig(IEnumerable<MovingBlock> blocks) {
        foreach (var b in blocks) {
            if (Terrain.ExtractContents(b.Value)==ChestBlock.Index) m_chests.Add(b);
            if (Terrain.ExtractContents(b.Value)!=WorkshopBlock.Index) continue;
            var kind=WorkshopBlock.Kind(b.Value);
            if (kind==Part.Carrier || kind.IsMobileTool())
                Parts.Add(new Station(b.Offset,kind,WorkshopBlock.Face(b.Value)));
        }
    }

    public void Pose(float distance) {
        foreach (var s in Parts) s.Turns=distance;
    }

    public void Stroke(Point3 origin, MobileWork work) {
        var boxes=m_chests.Select(work.MovingChest).OfType<ComponentChest>().ToArray();
        work.Stroke(origin,Parts,boxes);
    }
}

// No item enters a private buffer. Reserve the entire result in the destination
// before removing a source item or making a change to the terrain.
internal static class MobileStock {
    static int Reserve(IInventory dest,int value,int count,int consumed=-1) {
        if (value==0 || count<1) return -1;
        int empty=-1;
        foreach (int slot in WorkshopWorld.Slots(dest,ProductionSlotKind.Input)) {
            if ((uint)slot>=dest.SlotsCount) continue;
            int held=dest.GetSlotCount(slot)-(slot==consumed ? 1 : 0);
            if (held+count>dest.GetSlotCapacity(slot,value)) continue;
            if (held==0) { if (empty<0) empty=slot; }
            else if (dest.GetSlotValue(slot)==value) return slot;
        }
        return empty;
    }

    public static bool Transfer(IInventory? from,IInventory? to,Func<int,bool>? keep=null) {
        if (from==null || to==null || from==to) return false;
        foreach (int slot in WorkshopWorld.Slots(from,ProductionSlotKind.Output)) {
            if ((uint)slot>=from.SlotsCount || from.GetSlotCount(slot)<1) continue;
            int value=from.GetSlotValue(slot);
            if (keep?.Invoke(value)==true) continue;
            int target=Reserve(to,value,1);
            if (target<0 || from.RemoveSlotItems(slot,1)!=1) continue;
            to.AddSlotItems(target,value,1);
            return true;
        }
        return false;
    }

    static FormingJob? Recipe(int item,Func<Part,int,FormingJob?> match) =>
        match(Part.Platen,item) ?? match(Part.Breaker,item);
    public static bool Feedstock(int item) => Recipe(item,WorkshopWorld.Lookup) is { } job && job.Product!=item;

    public static bool Mill(ComponentChest chest,Func<Part,int,FormingJob?> match) {
        for (int i=0;i<chest.SlotsCount;i++) {
            if (chest.GetSlotCount(i)<1) continue;
            int item=chest.GetSlotValue(i);
            var result=Recipe(item,match);
            if (result is not { } job || job.Product==item) continue;
            int target=Reserve(chest,job.Product,job.Count,i);
            if (target<0 || chest.RemoveSlotItems(i,1)!=1) continue;
            chest.AddSlotItems(target,job.Product,job.Count);
            return true;
        }
        return false;
    }

    public static bool Harvest(ComponentChest[] boxes,BlockDropValue drop,Func<bool> remove) {
        foreach (var chest in boxes) {
            int slot=Reserve(chest,drop.Value,drop.Count);
            if (slot<0) continue;
            if (!remove()) return false;
            chest.AddSlotItems(slot,drop.Value,drop.Count);
            return true;
        }
        return false;
    }
}

internal sealed class MobileWork(SubsystemTerrain terrain,SubsystemBlockEntities? entities,
    Func<Point3,int?> read,Action<Point3,int> change) {
    readonly List<BlockDropValue> m_drops=[];
    public ComponentChest? MovingChest(MovingBlock block) =>
        entities?.GetBlockEntity(block)?.Entity.FindComponent<ComponentChest>();
    public IInventory? Inventory(Point3 p) => entities?.GetBlockEntity(p)?.Entity.FindComponent<IInventory>();

    static bool Rock(int id) => id==GraniteBlock.Index || id==LimestoneBlock.Index || id==BasaltBlock.Index ||
        id==SandstoneBlock.Index || id==IronOreBlock.Index || id==CopperOreBlock.Index || id==CoalOreBlock.Index;

    bool Replace(Point3 p,int before,int after) {
        if (read(p)!=before) return false;
        change(p,after);
        return read(p) is { } value && Terrain.ReplaceLight(value,0)==after;
    }

    public bool CanReach(Point3 p) =>
        read(p) is { } front && Terrain.ExtractContents(front)==0 &&
        read(p-Point3.UnitY) is { } above && Terrain.ExtractContents(above)==0;

    public bool Work(Station tool,Point3 origin,ComponentChest[] boxes) {
        if (tool.Kind==Part.Mill) return boxes.Any(c=>MobileStock.Mill(c,WorkshopWorld.Lookup));
        var p=origin+tool.Forward;
        if (read(p) is not { } value) return false;
        int id=Terrain.ExtractContents(value);
        if (tool.Kind==Part.Grab) {
            var source=Inventory(p);
            return boxes.Any(c=>MobileStock.Transfer(source,c));
        }
        if (tool.Kind==Part.Tiller) {
            if (!CanReach(p)) return false;
            p-=Point3.UnitY*2;
            if (read(p) is not { } soil) return false;
            int ground=Terrain.ExtractContents(soil);
            return (ground==DirtBlock.Index || ground==GrassBlock.Index) && Replace(p,soil,SoilBlock.Index);
        }
        if (boxes.Length==0 || !(tool.Kind==Part.Drill && Rock(id) && Terrain.ExtractData(value)==0 ||
            tool.Kind==Part.Saw && StructureAssembly.IsLog(id))) return false;
        m_drops.Clear();
        BlocksManager.Blocks[id].GetDropValues(terrain,value,0,3,m_drops,out _);
        // Reject modded blocks with multiple byproducts rather than losing the extras.
        return m_drops.Count==1 && MobileStock.Harvest(boxes,m_drops[0],()=>Replace(p,value,0));
    }

    public void Stroke(Point3 origin,List<Station> tools,ComponentChest[] boxes) {
        // Feed before forming, then dispatch. Slot order is stable across save/load.
        foreach (var s in tools)
            if (s.Kind.IsMobileTool() && s.Kind!=Part.Mill) Work(s,origin,boxes);
        foreach (var s in tools)
            if (s.Kind==Part.Mill) Work(s,origin,boxes);
        // The first slot often still holds unprocessed ingots on a short run.
        Func<int,bool>? reserve=tools.Any(s=>s.Kind==Part.Mill) ? MobileStock.Feedstock : null;
        foreach (var s in tools) {
            if (s.Kind!=Part.ItemDock) continue;
            var p=s.Position-Layout.Steps[s.Face];
            if (read(p)==null) continue;
            var dest=Inventory(p);
            foreach (var chest in boxes)
                if (MobileStock.Transfer(chest,dest,reserve)) break;
        }
    }
}
