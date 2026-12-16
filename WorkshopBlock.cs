using Engine;
using Engine.Graphics;
using Game;
using SCIENEW;

namespace OpenWorkshop;

public sealed class WorkshopLoader : ModLoader {
    public override void __ModInitialize() {
        base.__ModInitialize();
        Entity.GetAssetsFile("Workshop/Parts.bin", WorkshopMeshes.Read);
        Log.Information("[OpenWorkshop] Loaded modern workshop parts.");
    }
}

public sealed class WorkshopBlock : Block {
    public static int Index = 555;
    public override bool IsIndexDynamic => false;
    static readonly BoundingBox[] Table = [new(new(0, 0, 0), new(1, .47f, 1))];
    static readonly BoundingBox[] Drive = [new(new(.025f, 0, .025f), new(.975f, .86f, .975f))];
    static readonly BoundingBox[] Head = [new(new(.04f, 0, .04f), new(.96f, 1, .96f))];
    static readonly BoundingBox[] Shaft = [new(new(0, .10f, 0), new(1, .59f, 1))];
    internal static Part Kind(int value) {
        int code = (Terrain.ExtractData(value) >> 2) & 15;
        return code <= (int)Part.Belt ? (Part)code : Part.Roller;
    }
    internal static int Face(int value) => Terrain.ExtractData(value) & 3;
    internal static int Make(Part kind, int face = 0) => Terrain.MakeBlockValue(Index, 0, ((int)kind << 2) | (face & 3));
    internal static string Label(string key) => LanguageControl.Get("OpenWorkshop", key);

    public override void Initialize() {
        base.Initialize();
        WorkshopMeshes.Initialize();
    }
    public override bool IsFaceTransparent(SubsystemTerrain terrain, int face, int value) => true;
    public override bool IsPlacementTransparent_(int value) => true;
    public override bool IsInteractive(SubsystemTerrain terrain, int value) => true;
    public override string GetCategory(int value) => IEConstants.BlockCategory.Devices;
    public override string GetDisplayName(SubsystemTerrain terrain, int value) => Label(Kind(value).ToString());
    public override string GetDescription(int value) => Label(Kind(value) + "Guide");
    public override string GetCraftingId(int value) => "ow" + Kind(value).ToString().ToLowerInvariant();
    public override IEnumerable<int> GetCreativeValues() {
        foreach (Part kind in Enum.GetValues<Part>()) yield return Make(kind);
    }

    public override void GetDropValues(SubsystemTerrain terrain, int oldValue, int newValue, int toolLevel,
        List<BlockDropValue> drops, out bool showDebris) {
        showDebris = true;
        drops.Add(new BlockDropValue { Value = Make(Kind(oldValue)), Count = 1 });
    }
    public override BoundingBox[] GetCustomCollisionBoxes(SubsystemTerrain terrain, int value) => Kind(value) switch {
        Part.Drive => Drive, Part.Shaft => Shaft, Part.Ram => Head, _ => Table
    };
    public override BoundingBox[] GetCustomInteractionBoxes(SubsystemTerrain terrain, int value) =>
        GetCustomCollisionBoxes(terrain, value);

    public override BlockPlacementData GetPlacementValue(SubsystemTerrain terrain, ComponentMiner miner, int value,
        TerrainRaycastResult raycast) {
        Vector3 view = miner.ComponentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
        int face = Math.Abs(view.X) > Math.Abs(view.Z) ? view.X > 0 ? 1 : 3 : view.Z > 0 ? 0 : 2;
        // A shaft placed against a machine points away from that mounting face, even
        // when the player is standing to the side. Floor placement follows the view.
        if (Kind(value) == Part.Shaft && raycast.CellFace.Face < 4) {
            Point3 p = raycast.CellFace.Point;
            int mount = terrain.Terrain.GetCellValue(p.X, p.Y, p.Z);
            if (Terrain.ExtractContents(mount) == Index) face = raycast.CellFace.Face;
        }
        return new BlockPlacementData { Value = Make(Kind(value), face), CellFace = raycast.CellFace };
    }

    public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry,
        int value, int x, int y, int z) {
        generator.GenerateShadedMeshVertices(this, x, y, z, WorkshopMeshes.Body(Kind(value), Face(value)), Color.White,
            null, null, geometry.GetGeometry(WorkshopMeshes.Skin).SubsetOpaque);
    }
    public override void DrawBlock(PrimitivesRenderer3D renderer, int value, Color color, float size,
        ref Matrix matrix, DrawBlockEnvironmentData environment) {
        BlocksManager.DrawMeshBlock(renderer, WorkshopMeshes.Icon(Kind(value)), WorkshopMeshes.Skin,
            color, size, ref matrix, environment);
    }
    public override BlockDebrisParticleSystem CreateDebrisParticleSystem(SubsystemTerrain terrain, Vector3 position, int value, float strength)
        => new(terrain, position, strength, DestructionDebrisScale, Color.White, 0, WorkshopMeshes.Skin);
}
