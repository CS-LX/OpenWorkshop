using Engine;
using Game;

namespace OpenWorkshop;

internal sealed partial class PlatformTransport {
    readonly MobileWork m_work;
    readonly Action<Point3,int,MovingBlock> m_moveChest;
    readonly List<List<Station>> m_bays=[];
    int m_revision=-1;

    // An ordinary ChangeCell would eject the inventory. Pass the actual member
    // and mark the set stopped even for normal arrivals (the host only sets
    // Stop itself on collision). A denied landing keeps the same live set.
    static bool Chest(MovingBlock member) => Terrain.ExtractContents(member.Value)==ChestBlock.Index;

    bool MoveChests(SubsystemMovingBlocks.MovingBlockSet set,Point3 origin,bool landing) {
        foreach (var b in set.Blocks) {
            if (!Chest(b)) continue;
            var cell=origin+b.Offset;
            if (landing ? !Air(m_read(cell)) || m_work.MovingChest(b)==null || m_work.Inventory(cell)!=null :
                !Placed(cell,b.Value) || m_work.Inventory(cell) is not ComponentChest) return false;
        }
        set.Stop=landing;
        foreach (var b in set.Blocks) {
            if (!Chest(b)) continue;
            var p=origin+b.Offset;
            m_moveChest(p,landing ? b.Value : 0,b);
            if (landing ? Placed(p,b.Value) : Air(m_read(p))) continue;
            set.Stop=!landing;
            foreach (var previous in set.Blocks) {
                if (previous==b) break;
                if (Chest(previous)) m_moveChest(origin+previous.Offset,landing ? 0 : previous.Value,previous);
            }
            return false;
        }
        return true;
    }

    static void MountRig(Station drive,IMovingBlockSet set) {
        drive.Rig=set.Blocks.Any(b=>StructureAssembly.Is(b.Value,Part.Carrier)) ? new MobileRig(set.Blocks) : null;
        drive.Rig?.Pose(drive.Displacement);
    }

    void WorkAt(Station drive,int pitch) {
        if (drive.Rig==null || drive.WorkedAt==pitch) return;
        drive.WorkedAt=pitch;
        drive.Rig.Stroke(drive.Anchor+drive.Rail*pitch,m_work);
    }

    // Each face-connected row of seated gearboxes is its own transmission.
    // A power shoe must face a gearbox. Merging two live sources locks the row.
    void RebuildBays() {
        m_revision=m_line.Revision;
        m_bays.Clear();
        var seen=new HashSet<Point3>();
        var queue=new Queue<Station>();
        foreach (var part in m_line.Stations) {
            if (part.Kind==Part.PowerDock) part.StructureMass=0;
            if (part.Kind==Part.Carrier || part.Kind.IsMobileTool() || part.Kind==Part.ItemDock) {
                part.Turns=part.Speed=0;
                part.ToolReach=false;
                part.State=Condition.Idle;
            }
        }
        foreach (var input in m_line.Stations) {
            if (input.Kind!=Part.PowerDock || m_line.At(input.Forward) is not { Kind:Part.Carrier } start ||
                !seen.Add(start.Position)) continue;
            var bay=new List<Station>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var basePart)) {
                bay.Add(basePart);
                if (m_line.At(basePart.Position+Point3.UnitY) is { } tool && tool.Kind.IsMobileTool()) bay.Add(tool);
                for (int i=0;i<4;i++) {
                    var near=m_line.At(basePart.Position+Layout.Steps[i]);
                    if (near==null) continue;
                    if (near.Kind==Part.Carrier && seen.Add(near.Position)) queue.Enqueue(near);
                    if (near.Kind is Part.PowerDock or Part.ItemDock && near.Forward==basePart.Position) bay.Add(near);
                }
            }
            bay.Sort((a,b)=>a.Position.X!=b.Position.X ? a.Position.X.CompareTo(b.Position.X) :
                a.Position.Z!=b.Position.Z ? a.Position.Z.CompareTo(b.Position.Z) : a.Position.Y.CompareTo(b.Position.Y));
            foreach (var s in bay)
                if (s.Kind==Part.PowerDock) s.StructureMass=bay.Count(t=>t.Kind.IsMobileTool() || t.Kind==Part.ItemDock);
            m_bays.Add(bay);
        }
    }

    void UpdateBays(float dt) {
        if (m_revision!=m_line.Revision) RebuildBays();
        foreach (var bay in m_bays) {
            Station? source=null;
            bool conflict=false;
            foreach (var s in bay) {
                if (s.Kind!=Part.PowerDock || s.Speed<=0) continue;
                if (source!=null) conflict=true;
                source=s;
            }
            float power=conflict ? 0 : source?.Speed ?? 0;
            foreach (var s in bay) {
                if (s.Kind==Part.PowerDock) continue;
                s.State=conflict ? Condition.Conflict : power>0 ? Condition.Running : Condition.Idle;
                s.Speed=power;
                if (s.Kind==Part.Tiller) s.ToolReach=power>0 && m_work.CanReach(s.Forward);
                if (power>0) s.Turns=source!.Turns;
            }
            if (power<=0) continue;
            source!.DockCycle+=power*Math.Clamp(dt,0,.25f)*2;
            while (source.DockCycle>=1) {
                source.DockCycle-=1;
                var boxes=bay.Where(s=>s.Kind==Part.Carrier).Select(s=>m_work.Inventory(s.Position+Point3.UnitY))
                    .OfType<ComponentChest>().ToArray();
                m_work.Stroke(default,bay,boxes);
            }
        }
    }
}
