using Engine;
using Game;
using TemplatesDatabase;
using static OpenWorkshop.WorkshopBlock;

namespace OpenWorkshop;

public sealed class SubsystemWorkshopBlockBehavior : SubsystemBlockBehavior, IUpdateable, IDrawable {
    readonly Dictionary<Point3, Station> m_sleeping = [];
    WorkshopLine m_line = null!;
    WorkshopRenderer m_renderer = null!;
    PlatformTransport? m_platforms;
    SubsystemPickables m_pickables = null!;
    SubsystemGameInfo m_info = null!;
    public UpdateOrder UpdateOrder => UpdateOrder.Default;
    public int[] DrawOrders { get; } = [11];

    public override void Load(ValuesDictionary data) {
        base.Load(data);
        m_pickables = Project.FindSubsystem<SubsystemPickables>(true);
        m_info = Project.FindSubsystem<SubsystemGameInfo>(true);
        m_line = new WorkshopLine(new WorkshopWorld(Project));
        m_renderer = new WorkshopRenderer(SubsystemTerrain);
        if (Project.FindSubsystem<SubsystemMovingBlocks>(false) is { } sets) {
            var terrain = SubsystemTerrain.Terrain;
            m_platforms = new PlatformTransport(m_line,sets,
                p => terrain.IsCellValid(p) && terrain.GetChunkAtCell(p.X,p.Z) is { State: > TerrainChunkState.InvalidContents4 }
                    ? terrain.GetCellValue(p) : null,
                (p,value) => SubsystemTerrain.ChangeCell(p.X,p.Y,p.Z,value),
                (p,value) => m_pickables.AddPickable(Make(Kind(value)),1,new Vector3(p)+new Vector3(.5f),Vector3.Zero,null));
        }
        foreach (Station station in WorkshopState.Read(data)) m_sleeping[station.Position] = station;
    }
    public override void Save(ValuesDictionary data) {
        base.Save(data);
        WorkshopState.Write(data, m_line.Stations.Concat(m_sleeping.Values));
    }
    public override void Dispose() {
        m_platforms?.Dispose();
        base.Dispose();
    }
    public void Update(float dt) {
        m_line.Advance(dt);
        m_platforms?.Update();
    }
    public void Draw(Camera camera, int order) => m_renderer.Draw(camera, m_line);

    public override void OnBlockGenerated(int value, int x, int y, int z, bool isLoaded) => Attach(value, new(x, y, z), isLoaded);
    public override void OnBlockAdded(int value, int oldValue, int x, int y, int z) => Attach(value, new(x, y, z));
    public override void OnBlockModified(int value, int oldValue, int x, int y, int z) => Attach(value, new(x, y, z));

    void Attach(int value, Point3 p, bool legacy = false) {
        Part kind = Kind(value);
        var frame = Frame(value);
        if (m_line.At(p) is { } current) {
            if (current.Kind == kind) {
                if (current.Frame != frame) {
                    m_platforms?.Detach(current);
                    m_line.Rotate(current,frame.Front,frame.Up);
                }
                return;
            }
            Eject(m_line.Remove(p));
        }
        if (m_sleeping.Remove(p, out Station? saved)) {
            if (saved.Kind == kind) {
                if (saved.Frame != frame) saved.Turn(frame.Front,frame.Up);
                m_line.Add(saved);
                return;
            }
            Eject(saved);
        }
        var station = new Station(p,kind,frame.Front,frame.Up);
        // Old worlds omitted idle couplings from the save. Preserve their original six ports.
        if (legacy && kind == Part.Shaft) station.Coupling = Coupling.Distributor;
        m_line.Add(station);
    }

    public override void OnBlockRemoved(int value, int newValue, int x, int y, int z) {
        Point3 p = new(x, y, z);
        Eject(m_line.Remove(p));
        if (m_sleeping.Remove(p, out var saved)) Eject(saved);
    }
    public override void OnChunkDiscarding(TerrainChunk chunk) {
        foreach (var s in m_line.Stations.Where(s => (uint)(s.Position.X - chunk.Origin.X) < 16 &&
            (uint)(s.Position.Z - chunk.Origin.Y) < 16).ToArray()) {
            m_line.Remove(s.Position);
            m_sleeping[s.Position] = s;
        }
    }

    void Eject(Station? s) {
        if (s != null) m_platforms?.Detach(s);
        if (s is not { Busy: true }) return;
        m_pickables.AddPickable(s.Value, s.Count, s.WorkPosition + .2f * Vector3.UnitY, Vector3.UnitY, null);
        s.Clear();
    }

    public override void OnHitByProjectile(CellFace cellFace, WorldItem item) {
        if (cellFace.Face != 4 || item is not Pickable { ToRemove: false, Count: > 0 } loose ||
            m_info.TotalElapsedGameTime - loose.CreationTime < loose.TimeWaitToAutoPick ||
            m_line.At(cellFace.Point) is not { } s || !s.TryLoad(loose.Value,s.Face,true)) return;
        if (--loose.Count == 0) loose.ToRemove = true;
    }

    public override bool OnInteract(TerrainRaycastResult ray, ComponentMiner miner) {
        var player = miner.ComponentPlayer;
        Point3 p = ray.CellFace.Point;
        if (player == null || m_line.At(p) is not { } station) return false;
        if (player.ComponentGui.ModalPanelWidget != null || DialogsManager.HasDialogsOrAnimations(player.GuiWidget)) return true;
        var controls = new WorkshopControls(m_line, station, miner.Inventory, reverse => {
            var tool = SCIENEW.BlockInterfaceResolver.ResolveAt<SCIENEW.IRotatableDevice>(SubsystemTerrain, p, out int value);
            if (tool is WorkshopBlock && Kind(value) == station.Kind)
                SubsystemTerrain.ChangeCell(p.X, p.Y, p.Z, tool.GetNextDirection(value, reverse));
        });
        Interaction intent = controls.Intent(ray.CellFace.Face);
        if (intent == Interaction.PassThrough) return false;
        if (intent == Interaction.Panel && controls.Held == 0 && station.Kind.IsPlatformDrive() &&
            m_platforms != null && (ray.CellFace.Face == 4 || ray.CellFace.Face == Layout.Opposite(station.Face))) {
            string command=m_platforms.Command(station,ray.CellFace.Face != 4);
            string message=Label("Platform"+command);
            if (command=="Range") message += $" {station.Range} {Label("PlatformUnits")}";
            player.ComponentGui.DisplaySmallMessage(message,Color.White,false,false);
            AudioManager.PlaySound("Audio/ButtonClick",1,0,0);
            return true;
        }
        if (intent == Interaction.Panel && controls.Held == 0 && ray.CellFace.Face == 4 &&
            station.Kind is Part.Timer or Part.Crank) {
            station.Quarter = (station.Quarter + 1) & 3;
            player.ComponentGui.DisplaySmallMessage($"{Label("Phase")} {90 * station.Quarter}°", Color.White, false, false);
            AudioManager.PlaySound("Audio/ButtonClick", 1, 0, 0);
            return true;
        }
        if (intent == Interaction.Panel) {
            player.ComponentGui.ModalPanelWidget = new WorkshopPanelWidget(controls, player.ComponentGui);
            return true;
        }

        int held = controls.Held;
        ActionResult result = intent switch {
            Interaction.Sample => controls.SetSample(held),
            Interaction.Feed => controls.Apply(Operation.Load, held),
            Interaction.Collect => controls.Apply(Operation.Take, station.Value),
            _ => ActionResult.Unavailable
        };
        if (result != ActionResult.Done)
            player.ComponentGui.DisplaySmallMessage(Label("Ui" + result), Color.White, false, false);
        else if (intent == Interaction.Sample) {
            string name = BlocksManager.Blocks[Terrain.ExtractContents(held)].GetDisplayName(SubsystemTerrain, held);
            player.ComponentGui.DisplaySmallMessage(Label("Route") + name, Color.White, false, false);
        }
        return true;
    }
}
