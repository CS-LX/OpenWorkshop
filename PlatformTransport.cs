using Engine;
using Game;

namespace OpenWorkshop;

// Only dedicated deck tiles can leave the terrain. The host owns their collision,
// rider velocity, motion and persistence until they are seated at a grid point.
internal sealed class PlatformTransport : IDisposable {
    internal const string Id = "OpenWorkshop.Platform";
    readonly WorkshopLine m_line;
    readonly SubsystemMovingBlocks m_sets;
    readonly Func<Point3,int?> m_read;
    readonly Action<Point3,int> m_change;
    readonly Action<Point3,int> m_drop;

    public PlatformTransport(WorkshopLine line, SubsystemMovingBlocks sets, Func<Point3,int?> read,
        Action<Point3,int> change, Action<Point3,int> drop) {
        m_line = line;
        m_sets = sets;
        m_read = read;
        m_change = change;
        m_drop = drop;
        sets.CollidedWithTerrain += Collide;
        sets.Stopped += Stopped;
    }

    public void Dispose() {
        m_sets.CollidedWithTerrain -= Collide;
        m_sets.Stopped -= Stopped;
    }

    static bool Tile(int? value) => value is int v && Terrain.ExtractContents(v) == WorkshopBlock.Index &&
        WorkshopBlock.Kind(v) == Part.Platform;
    static bool Air(int? value) => value is int v && Terrain.ExtractContents(v) == 0;
    static Point3 Grid(Vector3 v) => new((int)MathF.Round(v.X),(int)MathF.Round(v.Y),(int)MathF.Round(v.Z));
    static float Travel(Station drive,Vector3 p) =>
        Vector3.Dot(p-new Vector3(drive.Forward),new Vector3(drive.Rail));
    static float Velocity(Station drive,int tiles) =>
        Math.Min(3,drive.Speed * (drive.Kind == Part.Hoist ? .9f : 1.35f) / (1+.07f*(tiles-1)));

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

    static void Collide(IMovingBlockSet set,Point3 p) {
        if (set.Id == Id) set.Stop();
    }

    void Stopped(IMovingBlockSet set) {
        if (set.Id != Id || set.Tag is not Point3 owner || m_line.At(owner) is not { } drive) return;
        Dock(drive,set);
    }

    void Dock(Station drive,IMovingBlockSet set) {
        var origin=Grid(set.Position);
        m_sets.RemoveMovingBlockSet(set);
        foreach (var block in set.Blocks) {
            var cell=origin+block.Offset;
            if (Air(m_read(cell))) {
                m_change(cell,block.Value);
                if (Tile(m_read(cell))) continue;
            }
            // A late edit or protected cell must not eat a tile or overwrite the edit.
            m_drop(cell,block.Value);
        }
        drive.PlatformAttached=false;
        drive.Dock=Math.Clamp((int)MathF.Round(Travel(drive,new Vector3(origin))),0,drive.Range);
        drive.Displacement=drive.Dock;
    }

    public void Detach(Station drive) {
        if (!drive.Kind.IsPlatformDrive()) return;
        if (m_sets.FindMovingBlocks(Id,drive.Position) is { } set) Dock(drive,set);
        drive.Displacement=drive.Dock=0;
    }

    public string Command(Station drive,bool adjust) {
        var set = m_sets.FindMovingBlocks(Id,drive.Position) as SubsystemMovingBlocks.MovingBlockSet;
        if (adjust) {
            if (set != null || drive.Dock != 0) return "Home";
            drive.Range=drive.Range%4+1;
            return "Range";
        }
        if (set != null) {
            bool returning=Travel(drive,set.TargetPosition)>.5f;
            set.TargetPosition=new Vector3(drive.Forward+drive.Rail*(returning?0:drive.Range));
            return "Changed";
        }
        var anchor=drive.Forward+drive.Rail*drive.Dock;
        var blocks=Collect(anchor);
        if (blocks==null) return "Missing";
        var current=blocks.Select(b=>anchor+b.Offset).ToHashSet();
        int end=drive.Dock==0 ? drive.Range : 0;
        int step=Math.Sign(end-drive.Dock);
        for (int n=drive.Dock+step;n!=end+step;n+=step) {
            foreach (var block in blocks) {
                var q=drive.Forward+drive.Rail*n+block.Offset;
                if (!current.Contains(q) && !Air(m_read(q))) return "Blocked";
            }
        }
        float speed=Velocity(drive,blocks.Count);
        if (speed<=0) return "Waiting";
        var moving=m_sets.AddMovingBlockSet(new Vector3(anchor),new Vector3(drive.Forward+drive.Rail*end),
            speed,0,0,Vector2.Zero,blocks,Id,drive.Position,true);
        if (moving==null) return "Blocked";
        foreach (var b in blocks) m_change(anchor+b.Offset,0);
        if (current.Any(q=>!Air(m_read(q)))) {
            // A protection hook vetoed removal. Return all tiles already removed.
            m_sets.RemoveMovingBlockSet(moving);
            foreach (var b in blocks) {
                var p=anchor+b.Offset;
                if (!Air(m_read(p))) continue;
                m_change(p,b.Value);
                if (!Tile(m_read(p))) m_drop(p,b.Value);
            }
            return "Blocked";
        }
        drive.PlatformAttached=true;
        return "Changed";
    }

    public void Update() {
        foreach (var drive in m_line.Stations) {
            if (!drive.Kind.IsPlatformDrive() || drive.Dock == 0 || drive.PlatformAttached) continue;
            var at=m_read(drive.Forward+drive.Rail*drive.Dock);
            if (at.HasValue && !Tile(at) && m_sets.FindMovingBlocks(Id,drive.Position)==null)
                drive.Displacement=drive.Dock=0;
        }
        foreach (var moving in m_sets.MovingBlockSetEnumerable) {
            if (moving is not SubsystemMovingBlocks.MovingBlockSet set || set.Id!=Id || set.Tag is not Point3 pos) continue;
            var drive=m_line.At(pos);
            if (drive==null || !drive.Kind.IsPlatformDrive()) { set.Speed=0; continue; }
            drive.PlatformAttached=true;
            drive.Displacement=Travel(drive,set.Position);
            set.Speed=Velocity(drive,set.Blocks.Count);
            var destination=Grid(set.TargetPosition);
            foreach (var block in set.Blocks)
                if (m_read(destination+block.Offset)==null) { set.Speed=0; break; }
        }
    }
}
