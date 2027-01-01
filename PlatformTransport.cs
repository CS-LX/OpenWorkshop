using Engine;
using Game;

namespace OpenWorkshop;

internal enum PlatformCommand {
    Home, Range, Changed, Missing, Blocked, Waiting, Ready, Unknown, TooLarge, Overload,
    NoFrame, Unsupported, Locked, Released, Protected, NeedRack, NeedPulley, Angle, BadMount,
    NeedHelm, NeedMotor, AlignWheel, NeedRunningGear, Heavy, Board, Piloting, Flying, Parked, NoBerth, Resumed,
    Assembled, Dismantled, InUse, ToolsOn, ToolsOff, Engaged, Disengaged, Towing, Unhitched, StepOff
}

// Move decks or explicitly framed loads. The host owns their collision,
// rider velocity, motion and persistence until they are seated at a grid point.
internal sealed partial class PlatformTransport : IDisposable {
    internal const string Id = "OpenWorkshop.Platform";
    const string Parked = Id + ".Parked";
    readonly WorkshopLine m_line;
    readonly StructureAssembly m_assembly;
    readonly SubsystemBodies? m_bodies;
    readonly DynamicArray<ComponentBody> m_nearby = [];
    readonly DynamicArray<ComponentBody.CollisionBox> m_obstacles = [];
    readonly DynamicArray<IMovingBlockSet> m_others = [];
    readonly List<ComponentBody> m_riders = [];
    readonly List<SubsystemMovingBlocks.MovingBlockSet> m_recover = [];
    readonly SubsystemMovingBlocks m_sets;
    readonly Func<Point3,int?> m_read;
    readonly Action<Point3,int> m_change;
    readonly Action<Point3,int> m_drop;

    public PlatformTransport(WorkshopLine line, SubsystemMovingBlocks sets, Func<Point3,int?> read,
        Action<Point3,int> change, Action<Point3,int> drop,Action<Point3,int,MovingBlock>? moveChest=null) {
        m_work=new MobileWork(sets.m_subsystemTerrain,sets.Project.FindSubsystem<SubsystemBlockEntities>(false),read,change);
        m_moveChest=moveChest ?? ((p,v,b)=>sets.m_subsystemTerrain.ChangeCell(p.X,p.Y,p.Z,v,true,b));
        m_line = line;
        m_sets = sets;
        m_bodies = sets.Project.FindSubsystem<SubsystemBodies>(false);
        m_read = read;
        m_assembly = new StructureAssembly(read);
        m_change = change;
        m_drop = drop;
        sets.CollidedWithTerrain += Collide;
        sets.Stopped += Stopped;
    }

    public void Dispose() {
        m_sets.CollidedWithTerrain -= Collide;
        m_sets.Stopped -= Stopped;
    }

    static bool Tile(int? value) => StructureAssembly.Is(value,Part.Platform);
    static bool Anchor(int? value) => Tile(value) || StructureAssembly.Is(value,Part.Truss);
    bool Placed(Point3 p,int value) => m_read(p) is { } actual &&
        Terrain.ReplaceLight(actual,0)==Terrain.ReplaceLight(value,0);
    static bool Air(int? value) => value is { } v && Terrain.ExtractContents(v) == 0;
    static Point3 Grid(Vector3 v) => new((int)MathF.Round(v.X),(int)MathF.Round(v.Y),(int)MathF.Round(v.Z));
    static float Travel(Station drive,Vector3 p) =>
        Vector3.Dot(p-new Vector3(drive.Anchor),new Vector3(drive.Rail));
    internal static float Velocity(Station drive,int mass) =>
        Math.Min(3,drive.Speed * (drive.Kind is Part.Hoist or Part.Winch ? .9f : 1.35f) / (1+.07f*(mass-1)));

    // Breadth-first capture rejects holes, unknown chunk edges and oversized rafts as a unit.
    internal List<MovingBlock>? Collect(Point3 anchor) {
        var queue = new Queue<Point3>();
        var seen = new HashSet<Point3>();
        var blocks = new List<MovingBlock>();
        queue.Enqueue(anchor);
        Point3 min=anchor,max=anchor;
        while (queue.TryDequeue(out var p)) {
            if (!seen.Add(p)) continue;
            var value=m_read(p);
            if (!value.HasValue) return null;
            if (!Tile(value)) continue;
            min=Point3.Min(min,p);
            max=Point3.Max(max,p);
            if (max.X-min.X>=3 || max.Z-min.Z>=3) return null;
            blocks.Add(new MovingBlock { Offset=p-anchor, Value=value.Value });
            for (int face=0;face<4;face++) queue.Enqueue(p+Layout.Steps[face]);
        }
        return blocks.Count == (1+max.X-min.X)*(1+max.Z-min.Z) ? blocks : null;
    }

    // The host reports every solid cell in the enclosing box, including empty
    // space in a U-shaped frame. Only a swept member can stop this assembly.
    static void Collide(IMovingBlockSet set,Point3 p) {
        if (set.Id!=Id) return;
        var cell=new Vector3(p);
        foreach (var member in set.Blocks) {
            var relative=set.Position+new Vector3(member.Offset)-cell;
            if (Math.Abs(relative.X)<1 && Math.Abs(relative.Y)<1 && Math.Abs(relative.Z)<1) {
                set.Stop();
                return;
            }
        }
    }

    void Stopped(IMovingBlockSet set) {
        if (set is not SubsystemMovingBlocks.MovingBlockSet moving || moving.Id != Id ||
            moving.Tag is not Point3 owner) return;
        if (m_line.At(owner) is { } drive && drive.Kind.IsPlatformDrive()) {
            if (moving.Position==moving.TargetPosition)
                WorkAt(drive,(int)MathF.Round(Travel(drive,moving.Position)));
            if (Dock(moving,drive)) return;
        }
        // Keep the load collidable while its owner or a landing cell is asleep.
        Brake(moving);
    }

    static void Brake(SubsystemMovingBlocks.MovingBlockSet set) {
        set.Speed = 0;
        set.CurrentVelocity = Vector3.Zero;
        set.Stop = false;
    }

    bool Dock(SubsystemMovingBlocks.MovingBlockSet set,Station? drive) {
        var origin=Grid(set.Position);
        foreach (var block in set.Blocks)
            if (m_read(origin+block.Offset)==null) return false;
        if (!MoveChests(set,origin,true)) return false;
        m_sets.RemoveMovingBlockSet(set);
        foreach (var block in set.Blocks) {
            if (Chest(block)) continue;
            var cell=origin+block.Offset;
            PlaceOrDrop(cell,block.Value);
        }
        if (drive!=null) {
            drive.Rig=null;
            drive.WorkedAt=-1;
            drive.PlatformAttached=false;
            drive.StructureMass=0;
            drive.Dock=Math.Clamp((int)MathF.Round(Travel(drive,new Vector3(origin))),0,drive.Range);
            drive.Displacement=drive.Dock;
        }
        return true;
    }

    public void Detach(Station drive) {
        if (!drive.Kind.IsPlatformDrive()) return;
        if (drive.Swing!=null) SeatSwing(drive,drive.Dock,true);
        if (m_sets.FindMovingBlocks(Id,drive.Position) is SubsystemMovingBlocks.MovingBlockSet set &&
            !Dock(set,drive)) {
            // Drive dismantled at a chunk seam. This independently saved set must
            // land once, even if a new drive is later placed at the same cell.
            Brake(set);
            set.Id=Parked;
        }
        drive.PlatformAttached=false;
        drive.StructureMass=0;
        drive.Displacement=drive.Dock=0;
        drive.Rig=null;
        drive.WorkedAt=-1;
    }

    public PlatformCommand UseSpanner(Station station,out int count,out int mass,out int capacity) {
        capacity=StructureAssembly.MaxMass;
        count=mass=0;
        if (station.Kind==Part.Latch) return m_assembly.Toggle(station.Position,m_change);
        if (station.Kind.IsPlatformDrive() && m_sets.FindMovingBlocks(Id,station.Position) is { } active) {
            count=active.Blocks.Count;
            mass=active.Blocks.Sum(b=>StructureAssembly.Mass(b.Value));
            return PlatformCommand.Ready;
        }
        if (station.Swing is { } swing) {
            count=swing.Cells.Count;
            mass=swing.Mass;
            return PlatformCommand.Ready;
        }
        var anchor=station.Kind.IsPivot() ? station.Anchor :
            station.Kind.IsPlatformDrive() ? station.Anchor+station.Rail*station.Dock : station.Position;
        var result=station.Kind==Part.Truss ? m_assembly.Trace(anchor,out var blocks,true) : Scan(anchor,out blocks);
        if (station.Kind==Part.Truss) {
            if (blocks.Any(b=>StructureAssembly.Is(b.Value,Part.Helm))) capacity=StructureAssembly.VehicleMass;
            else result=Scan(anchor,out blocks);
        }
        if (result==PlatformCommand.Ready) {
            count=blocks.Count;
            mass=blocks.Sum(b=>StructureAssembly.Mass(b.Value));
        }
        return result;
    }

    PlatformCommand Scan(Point3 anchor,out List<MovingBlock> blocks) {
        if (StructureAssembly.Is(m_read(anchor),Part.Truss)) return m_assembly.Trace(anchor,out blocks);
        blocks=Collect(anchor) ?? [];
        return blocks.Count>0 ? PlatformCommand.Ready : PlatformCommand.Missing;
    }

    PlatformCommand ReadRack(Station drive) {
        int length=0;
        for (int n=1;n<=drive.Kind.MaxRange();n++) {
            var v=m_read(drive.Position+drive.Rail*n);
            if (!v.HasValue) return PlatformCommand.Unknown;
            if (!Track(v.Value,drive)) break;
            length=n;
            if (StructureAssembly.Is(v,Part.EndStop)) break;
        }
        if (length==0) return PlatformCommand.NeedRack;
        drive.Range=length;
        return PlatformCommand.Range;
    }

    static bool Track(int v,Station drive) =>
        (StructureAssembly.Is(v,Part.Rack) || StructureAssembly.Is(v,Part.EndStop)) &&
        (WorkshopBlock.Face(v)&1)==(drive.Face&1);

    PlatformCommand Guide(Station drive) {
        if (drive.Kind==Part.Winch) {
            var wheel=m_read(drive.Forward);
            if (!StructureAssembly.Is(wheel,Part.Pulley) || WorkshopBlock.Face(wheel!.Value)!=drive.Face)
                return PlatformCommand.NeedPulley;
        }
        if (drive.Kind==Part.RackDrive) {
            for (int n=1;n<=drive.Range;n++) {
                var v=m_read(drive.Position+drive.Rail*n);
                if (!v.HasValue) return PlatformCommand.Unknown;
                if (!Track(v.Value,drive) || n<drive.Range && StructureAssembly.Is(v,Part.EndStop))
                    return PlatformCommand.NeedRack;
            }
        }
        return PlatformCommand.Ready;
    }

    public PlatformCommand Command(Station drive,bool adjust) {
        if (drive.Kind.IsPivot()) return Turn(drive,adjust);
        var set = m_sets.FindMovingBlocks(Id,drive.Position) as SubsystemMovingBlocks.MovingBlockSet;
        if (adjust) {
            if (set != null || drive.Dock != 0) return PlatformCommand.Home;
            if (drive.Kind==Part.RackDrive) return ReadRack(drive);
            drive.Range=drive.Range%drive.Kind.MaxRange()+1;
            return PlatformCommand.Range;
        }
        if (set != null) {
            bool returning=Travel(drive,set.TargetPosition)>.5f;
            set.TargetPosition=new Vector3(drive.Anchor+drive.Rail*(returning?0:drive.Range));
            return PlatformCommand.Changed;
        }
        if (drive.Kind==Part.RackDrive && drive.Dock==0) {
            var scan=ReadRack(drive);
            if (scan!=PlatformCommand.Range) return scan;
        }
        var guide=Guide(drive);
        if (guide!=PlatformCommand.Ready) return guide;
        var anchor=drive.Anchor+drive.Rail*drive.Dock;
        var result=Scan(anchor,out var blocks);
        if (result!=PlatformCommand.Ready) return result;
        var current=blocks.Select(b=>anchor+b.Offset).ToHashSet();
        int end=drive.Dock==0 ? drive.Range : 0;
        int step=Math.Sign(end-drive.Dock);
        for (int n=drive.Dock+step;n!=end+step;n+=step) {
            foreach (var block in blocks) {
                var q=drive.Anchor+drive.Rail*n+block.Offset;
                if (!current.Contains(q) && !Air(m_read(q))) return PlatformCommand.Blocked;
            }
        }
        int mass=blocks.Sum(b=>StructureAssembly.Mass(b.Value));
        float speed=Velocity(drive,mass);
        if (speed<=0) return PlatformCommand.Waiting;
        var moving=m_sets.AddMovingBlockSet(new Vector3(anchor),new Vector3(drive.Anchor+drive.Rail*end),
            0,0,0,Vector2.Zero,blocks,Id,drive.Position,true);
        if (moving==null) return PlatformCommand.Blocked;
        var frame=blocks.Where(b=>!Chest(b)).ToList();
        if (!Lift(anchor,frame)) {
            m_sets.RemoveMovingBlockSet(moving);
            return PlatformCommand.Blocked;
        }
        if (!MoveChests((SubsystemMovingBlocks.MovingBlockSet)moving,anchor,false)) {
            m_sets.RemoveMovingBlockSet(moving);
            foreach (var b in frame) PlaceOrDrop(anchor+b.Offset,b.Value);
            return PlatformCommand.Blocked;
        }
        drive.WorkedAt=-1;
        MountRig(drive,moving);
        drive.StructureMass=mass;
        drive.PlatformAttached=true;
        return PlatformCommand.Changed;
    }

    bool Loaded(BoundingBox bounds) {
        Point3 a = Terrain.ToCell(bounds.Min);
        Point3 b = Terrain.ToCell(bounds.Max-new Vector3(.0001f));
        for (int x=a.X;x<=b.X;x++)
            for (int z=a.Z;z<=b.Z;z++)
                if (m_read(new(x,a.Y,z))==null || m_read(new(x,b.Y,z))==null) return false;
        return true;
    }

    PlatformContact Contact(IMovingBlockSet support,ComponentBody body,Vector3 delta) {
        var result=PlatformContact.Clear;
        var bounds=body.BoundingBox;
        foreach (var member in support.Blocks) {
            var part=BlocksManager.Blocks[Terrain.ExtractContents(member.Value)];
            if (!part.GetIsCollidable(body,member.Value)) continue;
            var at=support.Position+new Vector3(member.Offset);
            foreach (var box in part.GetCustomCollisionBoxes(m_sets.m_subsystemTerrain,member.Value)) {
                var hit=PlatformSafety.Contact(new(at+box.Min,at+box.Max),bounds,delta);
                if (hit==PlatformContact.Riding) return hit;
                if (hit==PlatformContact.Obstructed) result=hit;
            }
        }
        return result;
    }

    bool ClearForRider(ComponentBody body,IMovingBlockSet support,Vector3 delta) {
        var path=PlatformSafety.Swept(body.BoundingBox,delta);
        if (!Loaded(path)) return false;
        m_obstacles.Clear();
        body.FindTerrainCollisionBoxes(path,m_obstacles);
        for (int i=0;i<m_obstacles.Count;i++)
            if (PlatformSafety.Overlaps(path,m_obstacles.Array[i].Box)) return false;
        // Query geometry directly. Asking the body to perform a second contact
        // pass would also emit its collision callbacks a second time.
        m_others.Clear();
        m_sets.FindMovingBlocks(path,false,m_others);
        for (int i=0;i<m_others.Count;i++) {
            var other=m_others.Array[i];
            if (other==support) continue;
            foreach (var part in other.Blocks) {
                var block=BlocksManager.Blocks[Terrain.ExtractContents(part.Value)];
                if (!block.GetIsCollidable(body,part.Value)) continue;
                var origin=other.Position+new Vector3(part.Offset);
                foreach (var box in block.GetCustomCollisionBoxes(m_sets.m_subsystemTerrain,part.Value))
                    if (PlatformSafety.Overlaps(path,new(origin+box.Min,origin+box.Max))) return false;
            }
        }
        for (int i=0;i<m_nearby.Count;i++) {
            var other=m_nearby.Array[i];
            if (other==body || !other.BodyCollidable || other.ParentBody==body) continue;
            if (Contact(support,other,delta)!=PlatformContact.Riding &&
                PlatformSafety.Overlaps(path,other.BoundingBox)) return false;
        }
        return true;
    }

    void Prepare(SubsystemMovingBlocks.MovingBlockSet set,Station drive,float dt) {
        var target=set.TargetPosition-set.Position;
        float speed=Velocity(drive,drive.StructureMass);
        float distance=target.Length();
        float step=Math.Min(Math.Min(.95f,speed*dt),distance);
        var direction=distance>0 ? target/distance : Vector3.Zero;
        var delta=direction*step;
        // Keep a visible gap at a safety stop without looking beyond the landing.
        var sweep=direction*Math.Min(distance,step+.075f);
        var deck=set.BoundingBox(false);
        var path=PlatformSafety.Swept(deck,sweep);
        // A single loaded anchor is insufficient for a 3x3 platform on a seam.
        bool clear=Loaded(path) && Guide(drive)==PlatformCommand.Ready && !IntersectsSwing(path) && !IntersectsVehicle(path);
        if (m_bodies!=null) {
            m_nearby.Clear();
            m_riders.Clear();
            m_bodies.FindBodiesInArea(new(path.Min.X,path.Min.Z),new(path.Max.X,path.Max.Z),m_nearby);
            for (int i=0;i<m_nearby.Count;i++) {
                var body=m_nearby.Array[i];
                if (!body.TerrainCollidable || body.ParentBody!=null) continue;
                switch (Contact(set,body,sweep)) {
                    case PlatformContact.Riding:
                        if (step>0 && !ClearForRider(body,set,sweep)) clear=false;
                        // Immediately after a load, the host has not rebuilt foot contacts yet.
                        bool resting=body.StandingOnValue==null && body.IsGravityEnabled && Math.Abs(body.Velocity.Y)<.001f;
                        if (resting || body.StandingOnValue.HasValue && body.Velocity.Y<=body.StandingOnVelocity.Y+.05f)
                            m_riders.Add(body);
                        break;
                    case PlatformContact.Obstructed:
                        clear=false;
                        break;
                }
            }
            // Transfer only changes in support velocity. Keep walking and jump input.
            bool docking=step==distance;
            var velocity=clear && !docking && dt>0 ? delta/dt : Vector3.Zero;
            foreach (var body in m_riders) {
                // Ascending contact is resolved by the new deck height. Feeding the
                // upward speed back as a jump clears StandingOnValue in ComponentBody.
                var relative=body.Velocity-body.StandingOnVelocity;
                body.Velocity=relative+new Vector3(velocity.X,Math.Min(0,velocity.Y),velocity.Z);
                body.StandingOnVelocity=velocity;
                if (step>0) body.m_stoppedTime=0;
                if (clear && docking && delta.Y<=0) body.ApplyDirectMove(delta);
            }
        }
        if (drive.Rig is { } rig) {
            foreach (var tool in rig.Parts) {
                tool.Speed=clear && dt>0 ? step/dt : 0;
                if (tool.Kind!=Part.Tiller) continue;
                // Clear both sides of the seam before lowering tines beside a crop.
                var near=drive.Anchor+tool.Forward;
                tool.ToolReach=m_work.CanReach(near+drive.Rail*(int)MathF.Floor(drive.Displacement)) &&
                    m_work.CanReach(near+drive.Rail*(int)MathF.Ceiling(drive.Displacement));
            }
            // Only service a pitch the host actually reached. Predicting the
            // next tick would cut a cell beyond an emergency stop or reversal.
            if (clear && step>0) {
                if (drive.WorkedAt<0) WorkAt(drive,drive.Dock);
                float passed=drive.Displacement-drive.WorkedAt;
                if (Math.Abs(passed)>=1) WorkAt(drive,drive.WorkedAt+Math.Sign(passed));
            }
        }
        if (clear) set.Speed=speed;
        else {
            Brake(set);
            if (drive.State is Condition.Running or Condition.Coasting) drive.State=Condition.Held;
        }
    }

    public void SyncPoses() {
        foreach (var set in m_sets.MovingBlockSetEnumerable)
            if (set.Id==Id && set.Tag is Point3 owner && m_line.At(owner) is { } drive)
            {
                drive.Displacement=Travel(drive,set.Position);
                drive.Rig?.Pose(drive.Displacement);
            }
    }

    public void Update(float dt=WorkshopLine.Step) {
        UpdateVehicles(dt);
        UpdateSwings(dt);
        UpdateBays(dt);
        foreach (var drive in m_line.Stations) {
            if (!drive.Kind.IsPlatformDrive() || drive.Dock == 0 || drive.PlatformAttached || drive.Kind.IsPivot()) continue;
            var at=m_read(drive.Anchor+drive.Rail*drive.Dock);
            if (at.HasValue && !Anchor(at) && m_sets.FindMovingBlocks(Id,drive.Position)==null)
                drive.Displacement=drive.Dock=0;
        }
        m_recover.Clear();
        foreach (var moving in m_sets.MovingBlockSetEnumerable) {
            if (moving is not SubsystemMovingBlocks.MovingBlockSet set) continue;
            if (set.Id==Parked) {
                Brake(set);
                m_recover.Add(set);
                continue;
            }
            if (set.Id!=Id || set.Tag is not Point3 pos) continue;
            var drive=m_line.At(pos);
            if (drive==null || !drive.Kind.IsPlatformDrive()) { Brake(set); continue; }
            if (!drive.PlatformAttached || drive.StructureMass==0) {
                drive.StructureMass=set.Blocks.Sum(b=>StructureAssembly.Mass(b.Value));
                MountRig(drive,set);
            }
            drive.PlatformAttached=true;
            drive.Displacement=Travel(drive,set.Position);
            drive.Rig?.Pose(drive.Displacement);
            Prepare(set,drive,dt);
        }
        foreach (var set in m_recover) Dock(set,null);
    }
}
