using Engine;
using Game;
using GameEntitySystem;
using RecipaediaEX;
using SCIENEW;
using SCIENEW.ProductionIO;
using SCIENEW.RecipaediaEX;
using SCIENEW.RecipaediaEX.Recipes;
using SCIENEW.Utils;

namespace OpenWorkshop;

/// <summary>Bridge between the fixed step line and IE2. Never extract machine upgrades or fuel.</summary>
internal sealed class WorkshopWorld(Project project) : ILineWorld {
    readonly EnginePorts m_ports = new(project.FindSubsystem<SubsystemEnginePower>(true));
    readonly SubsystemBlockEntities m_blocks = project.FindSubsystem<SubsystemBlockEntities>(true);
    readonly SubsystemSoundMaterials m_sounds = project.FindSubsystem<SubsystemSoundMaterials>(true);
    readonly SubsystemTerrain m_terrain = project.FindSubsystem<SubsystemTerrain>(true);
    readonly SubsystemParticles m_particles = project.FindSubsystem<SubsystemParticles>(true);

    public bool IsClear(Point3 cell) =>
        m_terrain.Terrain.GetChunkAtCell(cell.X,cell.Z) is { State: > TerrainChunkState.InvalidContents4 } &&
        m_terrain.Terrain.IsCellValid(cell.X,cell.Y,cell.Z) &&
        m_terrain.Terrain.GetCellContents(cell.X,cell.Y,cell.Z) == 0;

    public bool HasMechanicalPower(Point3 position, int port) => m_ports.Input(position, port);
    public void SetOutlet(Station s, bool connected) => m_ports.SetOutlet(s, connected);

    public FormingJob? Match(Part die, int value) => Lookup(die, value);

    internal static FormingJob? Lookup(Part die, int value) {
        var query = new One2OneRecipe {
            ProcessType = die == Part.Platen ? RecipaediaEXHelper.Constants.Pressing : RecipaediaEXHelper.Constants.Kibbling,
            Ingredient = RecipesUtils.BlockToCratingID(value),
            IngredientCount = 1
        };
        var match = RecipaediaEXManager.FindMatchingRecipe<One2OneRecipe>(query);
        return match is { IngredientCount: 1, ResultCount: > 0 }
            ? new FormingJob(match.ResultID, match.ResultCount, die == Part.Platen ? 2 : 3)
            : null;
    }

    IInventory? InventoryAt(Point3 p) => m_blocks.GetBlockEntity(p.X, p.Y, p.Z)?.Entity.FindComponent<IInventory>();

    internal static IEnumerable<int> Slots(IInventory inventory, ProductionSlotKind purpose) {
        if (inventory is IInventoryProductionSlots machine) return machine.GetSlotIndices(purpose);
        if (inventory is ComponentChest or ComponentPureChest or ComponentDispenser)
            return Enumerable.Range(0, inventory.SlotsCount);
        return [];
    }

    public int TakeOne(Point3 inventory) => Extract(InventoryAt(inventory));
    internal static int Extract(IInventory? source) {
        if (source == null) return 0;
        foreach (int slot in Slots(source, ProductionSlotKind.Output)) {
            if ((uint)slot >= source.SlotsCount || source.GetSlotCount(slot) < 1) continue;
            int value = source.GetSlotValue(slot);
            if (value != 0 && source.RemoveSlotItems(slot, 1) == 1) return value;
        }
        return 0;
    }

    public bool PutOne(Point3 inventory, int value) => Insert(InventoryAt(inventory), value);
    internal static bool Insert(IInventory? dest, int value) {
        if (dest == null) return false;
        foreach (int slot in Slots(dest, ProductionSlotKind.Input)) {
            if ((uint)slot >= dest.SlotsCount) continue;
            int count = dest.GetSlotCount(slot);
            if ((count > 0 && dest.GetSlotValue(slot) != value) || dest.GetSlotCapacity(slot, value) <= count) continue;
            dest.AddSlotItems(slot, value, 1);
            return true;
        }
        return false;
    }

    public void Contact(Station bed, bool finished) {
        m_sounds.PlayImpactSound(WorkshopBlock.Make(bed.Kind), bed.WorkPosition, finished ? .85f : .45f);
        if (bed.Die == Part.Breaker) {
            Block material = BlocksManager.Blocks[Terrain.ExtractContents(bed.Value)];
            var fragments = material.CreateDebrisParticleSystem(m_terrain, bed.WorkPosition, bed.Value, .18f);
            if (fragments != null) m_particles.AddParticleSystem(fragments);
        }
    }
}

/// <summary>The host models drive as a directional on/off signal. A relay is never an input
/// to another shaft, even when a neighboring drive has multiple powered faces.</summary>
internal sealed class EnginePorts(SubsystemEnginePower engines) {
    sealed class Relay(Station outlet) : IEngineComponent {
        public Station Station { get; } = outlet;
        public bool IsPowering() => Station.Delivering;
    }

    static CellFace Port(Point3 p, int face) => new(p.X, p.Y, p.Z, face);

    public bool Input(Point3 p, int face) =>
        engines.IsPowered(Port(p, face), out var engine) && engine is not Relay;

    public void SetOutlet(Station s, bool connected) {
        var port = Port(s.Position, s.Face);
        s.EngineDriven = false;
        if (connected) {
            if (!engines.m_engines.ContainsKey(port)) engines.Add(port, new Relay(s));
        }
        else if (engines.m_engines.TryGetValue(port, out var engine) &&
                 engine is Relay relay && relay.Station == s) engines.Remove(port);
    }
}
