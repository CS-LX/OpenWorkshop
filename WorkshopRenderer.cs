using Engine;
using Engine.Graphics;
using Game;
using SCIENEW;

namespace OpenWorkshop;

internal sealed class WorkshopRenderer(SubsystemTerrain terrain) {
    readonly PrimitivesRenderer3D m_batch = new();
    readonly DrawBlockEnvironmentData m_env = new() { SubsystemTerrain = terrain };
    readonly List<Pose> m_poses = new(16);
    public void Draw(Camera camera, WorkshopLine line) {
        float range = Math.Min(72, SettingsManager.VisibilityRange);
        m_env.BillboardDirection = camera.ViewDirection;
        foreach (Station s in line.Stations) {
            Vector3 center = new Vector3(s.Position) + new Vector3(.5f, 0, .5f);
            if (Vector3.DistanceSquared(center, camera.ViewPosition) > range * range ||
                !camera.ViewFrustum.Intersection(new BoundingBox(center - new Vector3(1.5f), center + new Vector3(1.5f)))) continue;
            Point3 p = s.Position;
            TerrainChunk chunk = terrain.Terrain.GetChunkAtCell(p.X, p.Z);
            if (chunk is not { State: >= TerrainChunkState.InvalidVertices1 }) continue;
            m_env.Light = terrain.Terrain.GetCellLightFast(p.X, p.Y, p.Z);
            m_env.Humidity = terrain.Terrain.GetHumidity(p.X, p.Z);
            m_env.Temperature = terrain.Terrain.GetTemperature(p.X, p.Z);
            Matrix world = s.Frame.Basis * Matrix.CreateTranslation(center);
            DrawMoving(m_batch, s, line, world, m_env, m_poses);
            if (s.Busy) DrawItem(m_batch, s, line, m_env);
        }
        m_batch.Flush(camera.ViewProjectionMatrix);
    }

    internal static void DrawMoving(PrimitivesRenderer3D batch, Station s, WorkshopLine line, Matrix world,
        DrawBlockEnvironmentData env, List<Pose> poses) {
        float height = 0;
        // Start lifting as the leading edge approaches the follower. The latch senses the
        // pass independently, so a passing plate cannot trip a jam-only probe.
        if (s.Kind == Part.Probe && s.ControlTarget is { Busy: true } target) {
            float front = target.Travel + StockRadius(target.Value, alongFeed: true);
            float lift = Math.Clamp((front - .205f) / .085f, 0, 1);
            height = StockDimensions(target.Value).Height * Math.Max(lift, s.Feeler);
        }
        var stock = s.Kind == Part.Ram ? line.At(s.Forward) : s;
        float radius = stock is { Busy: true, Kind: Part.Roller or Part.Feeder } ? StockRadius(stock.Value) : .114f;
        Motion.PoseParts(s, line, poses, height, radius);
        foreach (Pose part in poses) {
            Matrix matrix = part.Matrix * world;
            BlocksManager.DrawMeshBlock(batch, WorkshopMeshes.Lit(part.Name, matrix, part.SurfacePhase), WorkshopMeshes.Skin, Color.White, 1, ref matrix, env);
        }
        // A bare shaft has no housing to carry a lamp.
        if (s.Kind is Part.Rod or Part.Pushrod or Part.Cable) return;
        var (spot, light) = Lamp(s);
        Matrix lamp = Matrix.CreateTranslation(spot) * world;
        BlocksManager.DrawMeshBlock(batch, WorkshopMeshes.Get("Signal"), WorkshopMeshes.Skin, light, 1, ref lamp, env);
    }

    internal static (Vector3 Spot, Color Light) Lamp(Station s) {
        Color light = s.State switch {
            Condition.NoTarget or Condition.NoRecipe or Condition.Stalled or Condition.Conflict or Condition.GearConflict => new Color(255, 67, 35),
            Condition.Held or Condition.Pulled or Condition.Blocked or Condition.NoRam or Condition.NeedEngine or Condition.UnderSpeed => new Color(255, 177, 26),
            _ when s.Kind == Part.Shaft && s.Coupling == Coupling.Neutral => new Color(255, 177, 26),
            Condition.Idle => new Color(49, 67, 71),
            _ => new Color(88, 178, 96)
        };
        Vector3 spot = s.Kind switch {
            Part.Probe or Part.Fork => new Vector3(.089f,.652f,-.073f),
            Part.Stop => new Vector3(0,.925f,-.054f),
            Part.Ram => new Vector3(.226f, .962f, -.306f),
            Part.Drive => new Vector3(0, .82f, .048f),
            Part.Shaft when s.Coupling == Coupling.Distributor => new Vector3(.15f,Layout.AxisHeight+.218f,-.151f),
            Part.Shaft => new Vector3(.05f, Layout.AxisHeight+.166f, -.233f),
            Part.Flywheel => new Vector3(0,Layout.AxisHeight+.136f,-.262f),
            Part.Outlet => new Vector3(.174f,Layout.AxisHeight+.253f,-.129f),
            Part.Feeder => new Vector3(.414f, .457f, .071f),
            _ => new Vector3(.414f, .457f, -.148f)
        };
        return (spot, light);
    }

    internal const float StockSize = .285f;
    static float StockRadius(int value, bool alongFeed = false) {
        int contents = Terrain.ExtractContents(value);
        if (BlocksManager.Blocks[contents] is IngotBlock ||
            contents == BaseItemBlock.Index && ItemsBlockManager.GetItem(value) is MetalIngotItem)
            return (alongFeed ? .8f : .4f)*StockSize;
        if (contents == BaseItemBlock.Index && ItemsBlockManager.GetItem(value) is PlateItem plate)
            return (plate.isSmall ? .5f : 1)*.6632f*StockSize;
        return StockSize/2;
    }

    internal static (float Bottom,float Height) StockDimensions(int value) {
        int contents = Terrain.ExtractContents(value);
        if (BlocksManager.Blocks[contents] is IngotBlock) return (.2f*StockSize,.4f*StockSize);
        if (contents == BaseItemBlock.Index) {
            if (ItemsBlockManager.GetItem(value) is MetalIngotItem) return (.2f*StockSize,.4f*StockSize);
            if (ItemsBlockManager.GetItem(value) is PlateItem plate) return (0,(plate.isSmall ? .5f : 1)*.0415f*StockSize);
        }
        return (StockSize/2,StockSize);
    }

    internal static void DrawItem(PrimitivesRenderer3D batch, Station s, WorkshopLine line, DrawBlockEnvironmentData env) {
        var (bottom,height) = StockDimensions(s.Value);
        float squash = s is { Kind: Part.Platen, Hits: > 0, Released: false } ? .58f : 1;
        if (s.Kind.IsDie() && Math.Abs(s.Travel) < .40f && line.ToolAt(s.Position) is { } head && !line.Conflicted(s.Position)) {
            float gap = Layout.PunchBottom - Layout.RamTravel * head.Extension - Layout.DeckHeight;
            squash = Math.Min(squash, gap / height);
        }
        Vector3 pos = s.WorkPosition + (Layout.DeckHeight + bottom * squash - .588f) * Vector3.UnitY;
        float spread = s is { Kind: Part.Platen, Released: false } ? 1 + (1 - squash) * .62f : 1;
        // A cross slide pushes sideways. It never spins the blank through its own shoe.
        int facing = s.Kind == Part.Roller && line.ToolAt(s.Position) is { } ram && !line.Conflicted(s.Position)
            ? (ram.Face + 1) & 3 : s.Travel < 0 ? s.Entry : s.Exit;
        Matrix item = Matrix.CreateScale(spread, squash, 1) * WorkshopMeshes.Basis(facing)
            * Matrix.CreateTranslation(pos);
        BlocksManager.Blocks[Terrain.ExtractContents(s.Value)].DrawBlock(batch, s.Value, Color.White, StockSize, ref item, env);
    }
}
