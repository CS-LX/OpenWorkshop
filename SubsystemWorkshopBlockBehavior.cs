using Engine;
using Game;
using TemplatesDatabase;
using static OpenWorkshop.WorkshopBlock;

namespace OpenWorkshop;

public sealed class SubsystemWorkshopBlockBehavior : SubsystemBlockBehavior, IUpdateable, IDrawable {
    internal const string InteractionSound = "Audio/UI/ButtonClick";
    readonly Dictionary<Point3, Station> m_sleeping = [];
    WorkshopLine m_line = null!;
    WorkshopRenderer m_renderer = null!;
    PlatformTransport? m_platforms;
    SubsystemPickables m_pickables = null!;
    SubsystemGameInfo m_info = null!;
    // Check clearances before the host advances its moving sets at Default.
    public UpdateOrder UpdateOrder => (UpdateOrder)(-1);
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
                (p,value) => m_pickables.AddPickable(Terrain.ExtractContents(value)==WorkshopBlock.Index
                    ? Make(Kind(value)) : Terrain.ReplaceLight(value,0),1,new Vector3(p)+new Vector3(.5f),Vector3.Zero,null));
            m_platforms.LoadVehicles(data);
        }
        foreach (Station station in WorkshopState.Read(data)) m_sleeping[station.Position] = station;
    }
    public override void Save(ValuesDictionary data) {
        base.Save(data);
        m_platforms?.SaveVehicles(data);
        WorkshopState.Write(data, m_line.Stations.Concat(m_sleeping.Values));
    }
    public override void Dispose() {
        m_platforms?.Dispose();
        base.Dispose();
    }
    public void Update(float dt) {
        m_line.Advance(dt);
        m_platforms?.Update(dt);
    }
    internal void QuerySwing(BoundingBox bounds,DynamicArray<ComponentBody.CollisionBox> result) =>
        m_platforms?.QuerySwing(bounds,result);

    public void Draw(Camera camera, int order) {
        m_platforms?.SyncPoses();
        m_renderer.Draw(camera, m_line, m_platforms);
    }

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
        if (StructureAssembly.Is(controls.Held,Part.Spanner) && m_platforms!=null &&
            (station.Kind.IsPlatformDrive() || station.Kind is Part.Truss or Part.Latch or Part.Platform)) {
            var report=m_platforms.UseSpanner(station,out int count,out int mass,out int capacity);
            string text=Label("Platform"+report);
            if (report==PlatformCommand.Ready) text=string.Format(text,count,mass,capacity);
            player.ComponentGui.DisplaySmallMessage(text,Color.White,false,false);
            AudioManager.PlaySound(InteractionSound,1,0,0);
            return true;
        }
        if (station.Kind==Part.Helm && m_platforms!=null && (controls.Held==0 || StructureAssembly.Is(controls.Held,Part.Spanner))) {
            var status=m_platforms.Assemble(station,out _,player);
            player.ComponentGui.DisplaySmallMessage(Label("Platform"+status),Color.White,false,false);
            AudioManager.PlaySound(InteractionSound,1,0,0);
            return true;
        }
        Interaction intent = controls.Intent(ray.CellFace.Face);
        if (intent == Interaction.PassThrough) return false;
        if (intent == Interaction.Panel && controls.Held == 0 && station.Kind.IsPlatformDrive() &&
            m_platforms != null && (station.Kind.UsesDirectDriveControl() ||
                ray.CellFace.Face == 4 || ray.CellFace.Face == Layout.Opposite(station.Face))) {
            // A top-mounted frame can completely cover the top of a turntable or trolley.
            var command=m_platforms.Command(station,ray.CellFace.Face == Layout.Opposite(station.Face));
            string message=Label("Platform"+command);
            if (command==PlatformCommand.Range) message += $" {station.Range} {Label("PlatformUnits")}";
            if (command==PlatformCommand.Angle) message += $" {90*station.Range}°";
            player.ComponentGui.DisplaySmallMessage(message,Color.White,false,false);
            AudioManager.PlaySound(InteractionSound,1,0,0);
            return true;
        }
        if (!station.Kind.HasPanel()) {
            if (controls.Held!=0) return false;
            string hint=Label("Hint"+station.Kind);
            if (station.Kind>=Part.Carrier) {
                var driven=station.Kind==Part.PowerDock ? m_line.At(station.Forward) : station;
                if (driven?.State==Condition.Conflict) hint=Label("DockConflict");
                else if (driven is { Speed:>0 } && (station.Kind!=Part.PowerDock || driven.Kind==Part.Carrier))
                    hint=$"{Label("UiRunning")}  {driven.Speed*60:0} rpm";
            }
            player.ComponentGui.DisplaySmallMessage(hint,Color.White,false,false);
            return true;
        }
        if (intent == Interaction.Panel && controls.Held == 0 && ray.CellFace.Face == 4 &&
            station.Kind is Part.Timer or Part.Crank) {
            station.Quarter = (station.Quarter + 1) & 3;
            player.ComponentGui.DisplaySmallMessage($"{Label("Phase")} {90 * station.Quarter}°", Color.White, false, false);
            AudioManager.PlaySound(InteractionSound, 1, 0, 0);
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
