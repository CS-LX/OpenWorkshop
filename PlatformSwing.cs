using Engine;
using Game;

namespace OpenWorkshop;

internal sealed partial class PlatformTransport {
    readonly List<Station> m_pivots=[];

    PlatformCommand Turn(Station drive,bool adjust) {
        if (adjust) {
            if (drive.Swing!=null || drive.Dock!=0) return PlatformCommand.Home;
            drive.Range=drive.Range%drive.Kind.MaxRange()+1;
            return PlatformCommand.Angle;
        }
        if (drive.Swing is { } active) {
            active.Returning=!active.Returning;
            return PlatformCommand.Changed;
        }
        var result=m_assembly.Trace(drive.Anchor,out var blocks);
        if (result!=PlatformCommand.Ready) return result;
        if (drive.Speed<=0) return PlatformCommand.Waiting;
        var swing=new SwingLoad(blocks,drive.Dock>0);
        var original=blocks.Select(b=>drive.Anchor+b.Offset).ToHashSet();
        float target=swing.Returning ? 0 : drive.Range;
        // Test the entire sweep before lifting anything. Retest each short arc
        // while moving because the player can build or enter after departure.
        if (!ClearArc(drive,swing,drive.Dock,target,original)) return PlatformCommand.Blocked;
        if (!LiftLocal(drive.Anchor,blocks,swing.Rig,Matrix.Identity)) return PlatformCommand.Blocked;
        drive.Swing=swing;
        drive.StructureMass=swing.Mass;
        drive.PlatformAttached=true;
        if (!m_pivots.Contains(drive)) m_pivots.Add(drive);
        return PlatformCommand.Changed;
    }

    bool Lift(Point3 origin,List<MovingBlock> blocks) {
        foreach (var b in blocks) {
            var cell=origin+b.Offset;
            if (Placed(cell,b.Value)) m_change(cell,0);
            if (Air(m_read(cell))) continue;
            foreach (var removed in blocks) {
                var p=origin+removed.Offset;
                if (Air(m_read(p))) PlaceOrDrop(p,removed.Value);
                if (p==cell) break;
            }
            return false;
        }
        return true;
    }

    bool PlaceOrDrop(Point3 cell,int value) {
        if (Air(m_read(cell))) {
            m_change(cell,value);
            if (Placed(cell,value)) return true;
        }
        m_drop(cell,value);
        return false;
    }

    void SeatSwing(Station s,int target,bool removing=false) {
        var swing=s.Swing!;
        var rot=SwingLoad.Rotation(s.Rail,target-s.Dock);
        var landed=swing.Cells.Select(b=>SwingLoad.Land(b,rot)).ToList();
        if (!SeatLocal(s.Anchor,landed,swing.Rig,rot)) {
            if (!removing) { s.State=Condition.Held; return; }
            for (int i=0;i<landed.Count;i++) {
                var member=landed[i];
                var p=s.Anchor+member.Offset;
                bool placed=PlaceOrDrop(p,member.Value);
                if (swing.Rig.ChestAt(swing.Cells[i].Offset) is { } cargo) ReturnCargo(p,cargo,placed);
            }
        }
        s.Swing=null;
        s.Dock=target;
        s.Displacement=target;
        s.StructureMass=0;
        s.PlatformAttached=false;
    }

    bool ClearArc(Station s,SwingLoad swing,float from,float to,HashSet<Point3>? original=null) {
        int steps=Math.Max(1,(int)MathF.Ceiling(Math.Abs(to-from)*MathF.PI/2*swing.Radius/.04f));
        var axis=s.Rail;
        var center=SwingLoad.Center(s);
        m_nearby.Clear();
        var low=center-new Vector3(swing.Radius);
        var high=center+new Vector3(swing.Radius);
        m_bodies?.FindBodiesInArea(new(low.X,low.Z),new(high.X,high.Z),m_nearby);
        m_others.Clear();
        m_sets.FindMovingBlocks(new(low,high),false,m_others);
        for (int i=0;i<=steps;i++) {
            var rot=SwingLoad.Rotation(axis,from-s.Dock+(to-from)*i/steps);
            foreach (var member in swing.Cells) {
                var pos=center+Vector3.Transform(new Vector3(member.Offset),rot);
                var cell=new SwingCell(pos,rot);
                var bounds=cell.Bounds;
                var a=Terrain.ToCell(bounds.Min+new Vector3(.0001f));
                var b=Terrain.ToCell(bounds.Max-new Vector3(.0001f));
                for (int x=a.X;x<=b.X;x++)
                    for (int y=a.Y;y<=b.Y;y++)
                        for (int z=a.Z;z<=b.Z;z++) {
                            var p=new Point3(x,y,z);
                            if (original?.Contains(p)==true || Air(m_read(p))) continue;
                            if (cell.Overlaps(new(new Vector3(p),new Vector3(p)+Vector3.One))) return false;
                        }
                for (int j=0;j<m_nearby.Count;j++) {
                    var body=m_nearby.Array[j];
                    if (body.TerrainCollidable && cell.Overlaps(body.BoundingBox)) return false;
                }
                for (int j=0;j<m_others.Count;j++)
                    if (cell.Overlaps(m_others.Array[j].BoundingBox(false))) return false;
                if (IntersectsSwing(bounds,s) || IntersectsVehicle(bounds)) return false;
            }
        }
        return true;
    }

    bool IntersectsSwing(BoundingBox bounds,Station? ignore=null) {
        foreach (var pivot in m_pivots) {
            if (pivot==ignore || pivot.Swing is not { } load) continue;
            var matrix=SwingLoad.Transform(pivot);
            foreach (var member in load.Cells) {
                var center=Vector3.Transform(new Vector3(member.Offset),matrix);
                if (new SwingCell(center,matrix).Overlaps(bounds)) return true;
            }
        }
        return false;
    }

    public void QuerySwing(BoundingBox bounds,DynamicArray<ComponentBody.CollisionBox> result) {
        QueryVehicles(bounds,result);
        foreach (var pivot in m_pivots) {
            if (pivot.Swing is not { } load) continue;
            var matrix=SwingLoad.Transform(pivot);
            foreach (var member in load.Cells) {
                var center=Vector3.Transform(new Vector3(member.Offset),matrix);
                var cell=new SwingCell(center,matrix);
                if (cell.Overlaps(bounds)) result.Add(new ComponentBody.CollisionBox {
                    Box=cell.Bounds,BlockValue=member.Value
                });
            }
        }
    }

    void UpdateSwings(float dt) {
        m_pivots.Clear();
        foreach (var s in m_line.Stations)
            if (s.Swing!=null) m_pivots.Add(s);
        foreach (var s in m_pivots) {
            if (s.Swing is not { } swing) continue;
            int target=swing.Returning ? 0 : s.Range;
            bool tilted=s.Kind==Part.Hinge && swing.Rig.Parts.Count>0 && target!=s.Dock;
            if (s.Speed<=0 || tilted && s.Displacement==target) {
                foreach (var tool in swing.Rig.Parts) tool.Speed=0;
                continue;
            }
            float delta=s.Speed*dt/(1+.05f*swing.Mass);
            float next=s.Displacement+Math.Clamp(target-s.Displacement,-delta,delta);
            if (!ClearArc(s,swing,s.Displacement,next)) {
                s.State=Condition.Held;
                continue;
            }
            var previous=SwingLoad.Transform(s);
            s.Displacement=next;
            swing.Rig.Move(previous,SwingLoad.Transform(s),dt,m_work);
            // An inverted gearbox or chest cannot be represented by an upright
            // terrain block. Hold it assembled at the far end until reversal.
            if (Math.Abs(target-next)<.00001f && !tilted) SeatSwing(s,target);
        }
    }
}
