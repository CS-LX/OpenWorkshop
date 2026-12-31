using Engine;
using Engine.Graphics;
using Game;
using SCIENEW;

namespace OpenWorkshop;

public sealed class WorkshopLoader : ModLoader {
    public override void FindTerrainCollisionBoxes(ComponentBody body,BoundingBox box,
        DynamicArray<ComponentBody.CollisionBox> result,out bool skip) {
        skip=false;
        body.Project.FindSubsystem<SubsystemWorkshopBlockBehavior>(false)?.QuerySwing(box,result);
    }

    public override void __ModInitialize() {
        base.__ModInitialize();
        Entity.GetAssetsFile("Workshop/Parts.bin", WorkshopMeshes.Read);
        ModsManager.RegisterHook("FindTerrainCollisionBoxes",this);
        Log.Information("[OpenWorkshop] Loaded modern workshop parts.");
    }
}

public sealed class WorkshopBlock : Block, IRotatableDevice {
    public static int Index = 555;
    public override bool IsIndexDynamic => false;
    static readonly BoundingBox[] DeckTile = [new(new(0,0,0), new(1,PlatformSafety.DeckHeight,1))];
    static readonly BoundingBox[] TrussBox = [new(Vector3.Zero,Vector3.One)];
    static readonly BoundingBox[][] LatchBoxes = MountedBoxes([
        new(new(.13f,0,.13f),new(.87f,.11f,.87f)),
        new(new(.27f,.11f,.27f),new(.73f,.87f,.73f)),
        new(new(.14f,.87f,.14f),new(.86f,1,.86f))
    ]);
    static readonly BoundingBox[] Table = [new(new(0, 0, 0), new(1, .47f, 1))];
    static readonly BoundingBox[][] Control = MountedBoxes([new(new(.25f, 0, .24f), new(.75f, .76f, .85f))]);
    static readonly BoundingBox[][] Stop = MountedBoxes([new(new(.25f, 0, .24f), new(.75f, .94f, .97f))]);
    static readonly BoundingBox[] Cable = [new(new(.34f,.34f,.34f), new(.66f,.66f,.66f))];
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
        int data = Terrain.ExtractData(value);
        int code = ((data >> 2) & 15) | ((data >> 5) & 16);
        // Mount selectors 0..5 retain all old values. Row 7 is the horizontal extension page.
        if (((data>>6)&7)==7) code+=(int)Part.Turntable;
        return code <= (int)Part.LiftFan ? (Part)code : Part.Roller;
    }
    // Bits 2..5 keep the saved part ID. Bits 0..1 turn in the mounting plane and
    // bits 6..8 select the supporting surface. Bit 9 extends the part ID without changing existing mounts.
    internal static Mounting Frame(int value) {
        int data = Terrain.ExtractData(value);
        int turn = data & 3;
        Part kind = Kind(value);
        if (kind.IsBar()) return Mounting.For(kind,turn == 2 ? 4 : turn & 1);
        int surface = (data >> 6) & 7;
        return new Mounting(kind.HasBase() && surface < 6 ? surface*4+turn : turn);
    }
    // Bits 10..15 are reserved for lesson poses. Keep lock state independent of rotation.
    internal const int LockBit=1<<16;
    internal static bool Locked(int value) => Terrain.ExtractContents(value)==Index &&
        Kind(value)==Part.Latch && (Terrain.ExtractData(value)&LockBit)!=0;
    internal static int Face(int value) => Frame(value).Front;
    internal static int Make(Part kind, int face = 0, int up = 4) => Make(kind,Mounting.For(kind,face,up));
    internal static int Make(Part kind, Mounting frame) {
        int orientation = kind.IsBar() ? (frame.Front == 4 ? 2 : frame.Front & 1) :
            (frame.Index & 3) | (kind.HasBase() ? (frame.Index >> 2) << 6 : 0);
        int ordinal=(int)kind;
        if (kind>=Part.Turntable) {
            ordinal-=(int)Part.Turntable;
            orientation|=7<<6;
        }
        int code = ((ordinal & 15) << 2) | ((ordinal & 16) << 5);
        return Terrain.MakeBlockValue(Index,0,code | orientation);
    }

    static readonly BoundingBox[][] DriveBoxes = MountedBoxes(Drive);
    static readonly BoundingBox[][] ShaftBoxes = MountedBoxes(Shaft);
    static readonly BoundingBox[][] RotaryBoxes = MountedBoxes(Rotary);
    static BoundingBox[][] MountedBoxes(BoundingBox[] source) {
        return Enumerable.Range(0,Mounting.Count).Select(i => {
            Vector3 centre = new(.5f,0,.5f);
            var matrix = new Mounting(i).Basis;
            return source.Select(box => {
                // Signed permutations map opposite corners to opposite corners.
                var a = Vector3.Transform(box.Min-centre,matrix)+centre;
                var b = Vector3.Transform(box.Max-centre,matrix)+centre;
                return new BoundingBox(Vector3.Min(a,b),Vector3.Max(a,b));
            }).ToArray();
        }).ToArray();
    }
    internal static string Label(string key) => LanguageControl.Get("OpenWorkshop", key);

    public override void Initialize() {
        base.Initialize();
        WorkshopMeshes.Initialize();
    }
    public override bool IsPlaceable_(int value) => Kind(value)!=Part.Spanner && base.IsPlaceable_(value);
    public override int GetMaxStacking(int value) => Kind(value)==Part.Spanner ? 1 : base.GetMaxStacking(value);
    public override bool IsFaceTransparent(SubsystemTerrain terrain, int face, int value) => true;
    public override bool IsPlacementTransparent_(int value) => true;
    public override bool IsInteractive(SubsystemTerrain terrain, int value) => true;
    // The industrial screwdriver calls this through BlockInterfaceResolver for both tool directions.
    // Rotation only touches the low two bits. The mounting plane, part ID and light stay intact.
    public int GetNextDirection(int value, bool reverse = false) {
        Part kind = Kind(value);
        if (kind == Part.Cable) return value;
        int data = Terrain.ExtractData(value);
        int count = kind.IsBar() ? 3 : 4;
        int current = kind.IsBar() && (data & 3) == 3 ? 1 : data & 3;
        int turn = (current + (reverse ? count - 1 : 1)) % count;
        return Terrain.ReplaceData(value, (data & ~3) | turn);
    }

    // Let a held workshop part extend a line against another interactive block first.
    public override int GetPriorityPlace(int value, ComponentMiner miner) =>
        IsPlaceable_(value) ? Math.Max(PriorityPlace, PriorityInteract + 1) : 0;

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
        Part.Truss or Part.Carrier => TrussBox,
        _ when Kind(value).IsVehicle() => TrussBox,
        Part.PowerDock or Part.ItemDock => Head,
        _ when Kind(value).IsMobileTool() => Head,
        Part.Latch => LatchBoxes[Frame(value).Index],
        Part.Platform or Part.Rack or Part.EndStop => DeckTile,
        Part.Pulley => Head,
        _ when Kind(value).IsPlatformDrive() => Head,
        Part.Elevator => Head,
        Part.Probe or Part.Fork => Control[Frame(value).Index], Part.Stop => Stop[Frame(value).Index], Part.Cable => Cable,
        Part.Drive => DriveBoxes[Frame(value).Index], Part.Shaft => ShaftBoxes[Frame(value).Index], Part.Ram or Part.Timer or Part.Crank or Part.StrokeRod or Part.StampHead or Part.CrushHead => Head,
        Part.Rod or Part.Pushrod => Face(value) switch { 1 => RodX, 4 => RodY, _ => RodZ },
        Part.Flywheel or Part.Outlet => RotaryBoxes[Frame(value).Index], _ => Table
    };
    public override BoundingBox[] GetCustomInteractionBoxes(SubsystemTerrain terrain, int value) =>
        GetCustomCollisionBoxes(terrain, value);

    public override BlockPlacementData GetPlacementValue(SubsystemTerrain terrain, ComponentMiner miner, int value,
        TerrainRaycastResult raycast) {
        Vector3 view = miner.ComponentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
        var p = raycast.CellFace.Point;
        int target = terrain.Terrain.GetCellValue(p.X,p.Y,p.Z);
        int hit = raycast.CellFace.Face;
        var kind = Kind(value);
        bool flush = miner.ComponentCreature.ComponentBody.IsCrouching;
        int support = 4;
        if (kind.HasBase() && !kind.IsPassive() && !flush && Terrain.ExtractContents(target) == Index) {
            var next = p + Layout.Steps[hit];
            // When extending a bare rod, favour a wall or roof actually touching the new foot.
            foreach (int normal in SupportOrder) {
                if (normal == hit || normal == Layout.Opposite(hit)) continue;
                var q = next - Layout.Steps[normal];
                int at = terrain.Terrain.GetCellValue(q.X,q.Y,q.Z);
                if (Terrain.ExtractContents(at) != Index && BlocksManager.Blocks[Terrain.ExtractContents(at)].IsCollidable_(at)) {
                    support = normal;
                    break;
                }
            }
        }
        return new BlockPlacementData {
            Value = Placement(kind,hit,view,target,flush,support), CellFace = raycast.CellFace
        };
    }

    static readonly int[] SupportOrder = [4,5,0,1,2,3];
    internal static int Placement(Part kind,int hit,Vector3 view,int target,bool flush,int support = 4) {
        if (kind==Part.Latch) return Make(kind,Mounting.OnSurface(hit,view));
        int block = Terrain.ExtractContents(target);
        int horizontal = Mounting.OnSurface(4,view).Front;
        if (kind.IsBar())
            return Make(kind,hit < 4 || block == Index || block == BaseDeviceBlock.Index ? hit : horizontal);
        if (kind.IsControl() && hit < 4 && block == Index && !Kind(target).IsControl())
            return Make(kind,Layout.Opposite(hit));
        if (!kind.HasBase() || kind==Part.Truss) return Make(kind,horizontal);
        if (!flush && (block == Index || (block == BaseDeviceBlock.Index && kind == Part.Outlet))) {
            int forward = block == Index ? hit : Layout.Opposite(hit);
            if (block == Index && Kind(target).HasBase()) {
                int inherited = Frame(target).Up;
                if (inherited != hit && inherited != Layout.Opposite(hit)) support = inherited;
            }
            return Make(kind,forward,support);
        }
        return Make(kind,Mounting.OnSurface(hit,view));
    }

    public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry,
        int value, int x, int y, int z) {
        BlockMesh mesh = WorkshopMeshes.Body(Kind(value), Frame(value), Locked(value));
        // Ponder meshes each visible section in a separate terrain, without the world's IDrawable.
        if (PonderAssembly.IsSnapshot(value) && generator.Terrain != generator.SubsystemTerrain?.Terrain)
            mesh = PonderAssembly.Mesh(generator.Terrain, new(x, y, z), mesh);
        generator.GenerateShadedMeshVertices(this, x, y, z, mesh, Color.White,
            null, null, geometry.GetGeometry(WorkshopMeshes.Skin).SubsetOpaque);
    }
    public override void DrawBlock(PrimitivesRenderer3D renderer, int value, Color color, float size,
        ref Matrix matrix, DrawBlockEnvironmentData environment) {
        if (PonderAssembly.DrawSample(renderer, value, matrix.Translation, environment)) return;
        BlocksManager.DrawMeshBlock(renderer, WorkshopMeshes.Icon(Kind(value)), WorkshopMeshes.Skin,
            color, size, ref matrix, environment);
    }
    public override BlockDebrisParticleSystem CreateDebrisParticleSystem(SubsystemTerrain terrain, Vector3 position, int value, float strength)
        => new(terrain, position, strength, DestructionDebrisScale, Color.White, 0, WorkshopMeshes.Skin);
}
