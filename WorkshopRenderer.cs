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
            Matrix world = WorkshopMeshes.Basis(s.Face) * Matrix.CreateTranslation(center);
            DrawMoving(m_batch, s, line, world, m_env, m_poses);
            if (s.Busy) DrawItem(m_batch, s, line, m_env);
        }
        m_batch.Flush(camera.ViewProjectionMatrix);
    }

    internal static void DrawMoving(PrimitivesRenderer3D batch, Station s, WorkshopLine line, Matrix world,
        DrawBlockEnvironmentData env, List<Pose> poses) {
        Motion.PoseParts(s, line, poses);
        foreach (Pose part in poses) {
            Matrix matrix = part.Matrix * world;
            BlocksManager.DrawMeshBlock(batch, WorkshopMeshes.Lit(part.Name, matrix, part.SurfacePhase), WorkshopMeshes.Skin, Color.White, 1, ref matrix, env);
        }
        // A bare shaft has no housing to carry a lamp.
        if (s.Kind == Part.Rod) return;
        Color light = s.State switch {
            Condition.NoRecipe or Condition.Stalled or Condition.Conflict or Condition.GearConflict => new Color(255, 67, 35),
            Condition.Blocked or Condition.NoRam or Condition.NeedEngine or Condition.UnderSpeed => new Color(255, 177, 26),
            _ when s.Kind == Part.Shaft && s.Coupling == Coupling.Neutral => new Color(255, 177, 26),
            Condition.Idle => new Color(49, 67, 71),
            _ => new Color(88, 178, 96)
        };
        Vector3 spot = s.Kind switch {
            Part.Ram => new Vector3(.226f, .962f, -.19f),
            Part.Drive => new Vector3(0, .82f, .048f),
            Part.Shaft when s.Coupling == Coupling.Distributor => new Vector3(.15f,Layout.AxisHeight+.218f,-.151f),
            Part.Shaft => new Vector3(.05f, Layout.AxisHeight+.166f, -.233f),
            Part.Flywheel => new Vector3(0,Layout.AxisHeight+.136f,-.262f),
            Part.Outlet => new Vector3(.174f,Layout.AxisHeight+.253f,-.129f),
            Part.Feeder => new Vector3(.414f, .457f, .071f),
            _ => new Vector3(.414f, .457f, -.148f)
        };
        Matrix lamp = Matrix.CreateTranslation(spot) * world;
        BlocksManager.DrawMeshBlock(batch, WorkshopMeshes.Get("Signal"), WorkshopMeshes.Skin, light, 1, ref lamp, env);
    }

    internal static void DrawItem(PrimitivesRenderer3D batch, Station s, WorkshopLine line, DrawBlockEnvironmentData env) {
        const float size = .285f;
        // IE2 casts ingots about their center and sheets from the bottom of the plate.
        float bottom = size / 2, height = size;
        if (BlocksManager.Blocks[Terrain.ExtractContents(s.Value)] is IngotBlock) {
            bottom = size * .2f;
            height = size * .4f;
        }
        if (Terrain.ExtractContents(s.Value) == BaseItemBlock.Index) {
            switch (ItemsBlockManager.GetItem(s.Value)) {
                case MetalIngotItem: bottom = .2f * size; height = .4f * size; break;
                case PlateItem: bottom = 0; height = .0415f * size; break;
            }
        }
        float squash = s.Kind == Part.Platen && s.Hits > 0 && !s.Released ? .58f : 1;
        if (s.Kind.IsDie() && Math.Abs(s.Travel) < .24f && line.ToolAt(s.Position) is { } head && !line.Conflicted(s.Position))
            squash = Math.Clamp((.731f - .27f * head.Extension - .461f) / height, .12f, squash);
        Vector3 pos = s.WorkPosition + (.464f + bottom * squash - .588f) * Vector3.UnitY;
        float spread = s.Kind == Part.Platen && !s.Released ? 1 + (1 - squash) * .62f : 1;
        Matrix item = Matrix.CreateScale(spread, squash, 1) * WorkshopMeshes.Basis(s.Travel < 0 ? s.Entry : s.Exit)
            * Matrix.CreateTranslation(pos);
        BlocksManager.Blocks[Terrain.ExtractContents(s.Value)].DrawBlock(batch, s.Value, Color.White, size, ref item, env);
    }
}
