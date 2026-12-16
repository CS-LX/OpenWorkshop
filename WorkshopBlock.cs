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
    static readonly BoundingBox[] Shaft = [
        new(new(.08f, 0, .08f), new(.92f, .685f, .92f)),
        new(new(.35f, .685f, .35f), new(.65f, .825f, .65f))
    ];
    static readonly BoundingBox[] RodZ = [new(new(.384f,.384f,0), new(.616f,.616f,1))];
    static readonly BoundingBox[] RodX = [new(new(0,.384f,.384f), new(1,.616f,.616f))];
    static readonly BoundingBox[] RodY = [new(new(.384f,0,.384f), new(.616f,1,.616f))];
    static readonly BoundingBox[] Rotary = [new(new(.1f,0,.1f), new(.9f,.82f,.9f))];
    internal static Part Kind(int value) {
        int code = (Terrain.ExtractData(value) >> 2) & 15;
        return code <= (int)Part.Outlet ? (Part)code : Part.Roller;
    }
    // An undirected rod needs three axes. Reuse its own two orientation bits, leaving
    // the existing directional values and every legacy item id unchanged.
    internal static int Face(int value) {
        int code = Terrain.ExtractData(value) & 3;
        return Kind(value) == Part.Rod ? code == 2 ? 4 : code & 1 : code;
    }
    internal static int Make(Part kind, int face = 0) {
        int orientation = kind.Orientation(face);
        return Terrain.MakeBlockValue(Index, 0, ((int)kind << 2) | (orientation == 4 ? 2 : orientation));
    }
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
        Part.Drive => Drive, Part.Shaft => Shaft, Part.Ram => Head,
        Part.Rod => Face(value) switch { 1 => RodX, 4 => RodY, _ => RodZ },
        Part.Flywheel or Part.Outlet => Rotary, _ => Table
    };
    public override BoundingBox[] GetCustomInteractionBoxes(SubsystemTerrain terrain, int value) =>
        GetCustomCollisionBoxes(terrain, value);

    public override BlockPlacementData GetPlacementValue(SubsystemTerrain terrain, ComponentMiner miner, int value,
        TerrainRaycastResult raycast) {
        Vector3 view = miner.ComponentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
        int face = Math.Abs(view.X) > Math.Abs(view.Z) ? view.X > 0 ? 1 : 3 : view.Z > 0 ? 0 : 2;
        // A shaft placed against a machine points away from that mounting face, even
        // when the player is standing to the side. Floor placement follows the view.
        Part kind = Kind(value);
        int hit = raycast.CellFace.Face;
        if (kind is Part.Rod or Part.Shaft or Part.Flywheel or Part.Outlet) {
            Point3 p = raycast.CellFace.Point;
            int mount = Terrain.ExtractContents(terrain.Terrain.GetCellValue(p.X, p.Y, p.Z));
            if (kind == Part.Rod && (hit < 4 || mount == Index || mount == BaseDeviceBlock.Index))
                face = hit;
            else if (hit < 4 && mount == Index) face = hit;
            else if (hit < 4 && kind == Part.Outlet && mount == BaseDeviceBlock.Index) face = Layout.Opposite(hit);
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
