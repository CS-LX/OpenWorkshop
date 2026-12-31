using System.Runtime.CompilerServices;
using Engine;
using Engine.Graphics;
using Game;
using SCIENEW;

namespace OpenWorkshop;

// A Ponder section has no WorkshopBlockBehavior. Rebuild its visible connections from the
// section's own terrain, never the player project. A seek creates a fresh mesh terrain.
// Bits 10..15 store 1 + the lesson pose. Runtime flags above them survive a lesson.
internal sealed class PonderAssembly : ILineWorld {
    static readonly ConditionalWeakTable<Terrain, PonderAssembly> Sections = new();
    readonly WorkshopLine m_line;
    readonly List<Pose> m_poses = [];
    internal PonderAssembly() => m_line = new(this);
    internal static bool IsSnapshot(int value) => ((Terrain.ExtractData(value) >> 10) & 63) != 0;
    static int PoseAt(Terrain terrain, Point3 p) => ((Terrain.ExtractData(terrain.GetCellValue(p.X, p.Y, p.Z)) >> 10) & 63) - 1;

    // PJS item actors have one fixed icon scale. These display-only samples use the same
    // dimensions and industrial item meshes as the deck, so they fit under the ram and probe.
    // No samples are registered as blocks, recipes or creative items.
    enum Sample { Blank = 32, Flattened, Plate, Copper, Ore, Powder }
    internal static bool DrawSample(PrimitivesRenderer3D batch, int value, Vector3 surface, DrawBlockEnvironmentData env) {
        int data = Terrain.ExtractData(value);
        var sample = (Sample)(data >> 10);
        if (sample is < Sample.Blank or > Sample.Powder) return false;
        int item = sample switch {
            Sample.Blank or Sample.Flattened => ItemsBlockManager.GetItemID("SteelIngot"),
            Sample.Plate => ItemsBlockManager.GetItemID("SteelPlate"),
            Sample.Copper => ItemsBlockManager.GetItemID("CopperPlate"),
            Sample.Ore => ItemsBlockManager.GetItemIdByMaterial<OreChunkItem>(Materials.Iron),
            _ => ItemsBlockManager.GetItemID("IronOrePowder")
        };
        float squash = sample == Sample.Flattened ? .58f : 1;
        float bottom = WorkshopRenderer.StockDimensions(item).Bottom * squash;
        Matrix transform = Matrix.CreateScale(1 + (1 - squash) * .62f, squash, 1) * WorkshopMeshes.Basis(data & 3)
            * Matrix.CreateTranslation(surface + bottom * Vector3.UnitY);
        if (sample == Sample.Powder && env.ViewProjectionMatrix is { } projection) {
            // Ponder supplies an orthographic projection but no billboard direction.
            // Face the camera even when the player orbits to look along the discharge lane.
            Matrix camera = Matrix.Invert(projection);
            transform.Right = Vector3.Normalize(camera.Right);
            transform.Up = Vector3.Normalize(camera.Up);
        }
        BlocksManager.Blocks[Terrain.ExtractContents(item)].DrawBlock(batch, item, Color.White,
            WorkshopRenderer.StockSize, ref transform, env);
        return true;
    }

    internal static BlockMesh Mesh(Terrain terrain, Point3 point, BlockMesh body) {
        var section = Sections.GetValue(terrain, _ => new());
        if (section.m_line.At(point) == null) section.Connect(terrain, point);
        Station s = section.m_line.At(point)!;
        var mesh = new BlockMesh();
        mesh.AppendBlockMesh(body);
        Matrix basis = s.Frame.Basis * Matrix.CreateTranslation(.5f, 0, .5f);
        Motion.PoseParts(s, section.m_line, section.m_poses, s.Feeler * .4f * WorkshopRenderer.StockSize);
        foreach (var pose in section.m_poses) {
            Matrix transform = pose.Matrix * basis;
            BlockMesh part = WorkshopMeshes.Lit(pose.Name, transform, pose.SurfacePhase, copy: true);
            part.TransformPositions(transform);
            mesh.AppendBlockMesh(part);
        }
        if (s.Kind<Part.Carrier && s.Kind is not (Part.Rod or Part.Pushrod or Part.Cable or Part.Chute or Part.StrokeRod or Part.Platform or Part.Truss or Part.Latch or Part.Spanner or Part.Rack or Part.EndStop or Part.Pulley)) {
            var (spot, light) = WorkshopRenderer.Lamp(s);
            var lamp = new BlockMesh();
            lamp.AppendBlockMesh(WorkshopMeshes.Get("Signal"));
            lamp.TransformPositions(Matrix.CreateTranslation(spot) * basis);
            for (int i = 0; i < lamp.Vertices.Count; i++) lamp.Vertices.Array[i].Color = light;
            mesh.AppendBlockMesh(lamp);
        }
        return mesh;
    }

    internal WorkshopLine Connect(Terrain terrain, Point3 point) {
        var queue = new Queue<Point3>();
        queue.Enqueue(point);
        while (queue.TryDequeue(out Point3 p)) {
            if (m_line.At(p) != null) continue;
            int value = terrain.GetCellValue(p.X, p.Y, p.Z);
            if (Terrain.ExtractContents(value) != WorkshopBlock.Index || !IsSnapshot(value)) continue;
            var frame = WorkshopBlock.Frame(value);
            var s = new Station(p, WorkshopBlock.Kind(value), frame.Front, frame.Up);
            int pose = PoseAt(terrain, p);
            if (s.Kind==Part.Steering && pose>0) s.Steer=.34f;
            if (s.Kind>=Part.Carrier && pose>0) { s.Turns=pose/8f; s.Speed=1; s.ToolReach=true; }
            if (s.Kind == Part.Shaft && pose <= (int)Coupling.Neutral) s.Coupling = (Coupling)pose;
            if (s.Kind == Part.Elevator) s.Lift = Math.Clamp(pose/4f,0,1);
            if (s.Kind.IsPlatformDrive()) s.Displacement = Math.Clamp(pose/4f,0,4);
            if (s.Kind is Part.Timer or Part.Crank) s.Quarter = pose & 3;
            if (s.Kind == Part.Junction) {
                s.Mirrored = (pose & 2) != 0;
                if ((pose & 1) != 0) s.GateAngle = (s.Mirrored ? -1 : 1) * MathF.PI / 2;
            }
            m_line.Add(s);
            foreach (var step in Layout.Steps) queue.Enqueue(p + step);
        }
        m_line.Advance(0);
        // Hold a sample under the follower. Let the actual cable network decide which
        // blades and clutches move. Pose 2 is the waiting period of a delayed probe.
        foreach (var s in m_line.Stations) {
            int pose = PoseAt(terrain, s.Position);
            if (s.Kind != Part.Probe || pose == 0 || s.ControlTarget is not { } bed) continue;
            s.Reversed = pose == 2;
            bed.TryLoad(ItemsBlockManager.GetItemID("SteelIngot"), bed.Face);
            bed.Released = true;
            bed.Travel = bed.Handoff;
        }
        m_line.Advance(.12f);
        // Each clock in the script is an absolute eighth-turn sample. Follow only
        // connected ports and reflect the real gear ratio, including an open clutch.
        var seen = new HashSet<Station>();
        foreach (var source in m_line.Stations) {
            if (source.Kind is not (Part.Drive or Part.Rod or Part.Flywheel)) continue;
            int pose = PoseAt(terrain, source.Position);
            if (pose == 0) continue;
            var running = new Queue<Station>();
            running.Enqueue(source);
            while (running.TryDequeue(out var s)) {
                if (!seen.Add(s)) continue;
                s.Turns = (pose - 1) / 8f * s.Gain / source.Gain;
                s.State = s.Kind == Part.Outlet && source.Kind != Part.Rod ? Condition.NeedEngine :
                    s.Interlocked ? Condition.Held :
                    s.Kind.IsTable() && s.Kind != Part.Junction && PoseAt(terrain, s.Position) == 1 ? Condition.Blocked :
                    source.Kind == Part.Flywheel ? Condition.Coasting : Condition.Running;
                for (int port = 0; port < 6; port++)
                    if (s.HasPort(port) && m_line.At(s.Position + Layout.Steps[port]) is { } next) running.Enqueue(next);
            }
        }
        // Settle the cable after applying the sampled input angle. A paused lesson
        // must not depend on how many frames were played before a seek.
        if (m_line.Stations.Any(s => s.Kind == Part.Timer)) {
            var cable = new Interlocks();
            cable.Connect(m_line);
            for (int i = 0; i < 7; i++) cable.Advance();
        }
        foreach (var s in m_line.Stations)
            if (s.Kind == Part.Fixture && PoseAt(terrain, s.Position) == 1)
                s.TryLoad(ItemsBlockManager.GetItemID("SteelIngot"), s.Face, true);
        return m_line;
    }

    // The only inventory is the scripted actor. Never touch real engines, inventories or effects.
    public bool HasMechanicalPower(Point3 position, int port) => false;
    public void SetOutlet(Station station, bool connected) { }
    public FormingJob? Match(Part die, int value) => null;
    public int TakeOne(Point3 inventory) => 0;
    public bool PutOne(Point3 inventory, int value) => false;
    public void Contact(Station bed, bool finished) { }
}
