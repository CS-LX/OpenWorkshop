using Engine;
using Game;
using TemplatesDatabase;
using static OpenWorkshop.WorkshopBlock;

namespace OpenWorkshop;

public sealed class SubsystemWorkshopBlockBehavior : SubsystemBlockBehavior, IUpdateable, IDrawable {
    readonly Dictionary<Point3, Station> m_sleeping = [];
    WorkshopLine m_line = null!;
    WorkshopRenderer m_renderer = null!;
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
        foreach (Station station in WorkshopState.Read(data)) m_sleeping[station.Position] = station;
    }
    public override void Save(ValuesDictionary data) {
        base.Save(data);
        WorkshopState.Write(data, m_line.Stations.Concat(m_sleeping.Values));
    }
    public void Update(float dt) => m_line.Advance(dt);
    public void Draw(Camera camera, int order) => m_renderer.Draw(camera, m_line);

    public override void OnBlockGenerated(int value, int x, int y, int z, bool isLoaded) => Attach(value, new(x, y, z), isLoaded);
    public override void OnBlockAdded(int value, int oldValue, int x, int y, int z) => Attach(value, new(x, y, z));
    public override void OnBlockModified(int value, int oldValue, int x, int y, int z) => Attach(value, new(x, y, z));

    void Attach(int value, Point3 p, bool legacy = false) {
        Part kind = Kind(value);
        var frame = Frame(value);
        if (m_line.At(p) is { } current) {
            if (current.Kind == kind) {
                if (current.Frame != frame) m_line.Rotate(current,frame.Front,frame.Up);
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
        int held = miner.ActiveBlockValue;
        if (player == null || Terrain.ExtractContents(held) == WorkshopBlock.Index ||
            m_line.At(ray.CellFace.Point) is not { } s) return false;
        bool crouch = miner.ComponentCreature.ComponentBody.IsCrouching;
        // A chest or engine can be placed directly against a deck without feeding it.
        if (!crouch && held != 0 && BlocksManager.Blocks[Terrain.ExtractContents(held)].IsPlaceable_(held)
            && Terrain.ExtractContents(held) != SCIENEW.BaseItemBlock.Index) return false;
        void Hint(string message) => player.ComponentGui.DisplaySmallMessage(message, Color.White, false, false);
        string Status() => $"{Label(s.State.ToString())}  ·  {s.Speed * 60:0} rpm";
        string Name(int value) => BlocksManager.Blocks[Terrain.ExtractContents(value)].GetDisplayName(SubsystemTerrain, value);
        if (s.Kind.IsControl() && !(s.Kind == Part.Pushrod && !crouch && held == 0)) {
            if (held == 0 && crouch && s.Kind is not (Part.Cable or Part.Pushrod)) {
                s.Reversed = !s.Reversed;
                s.Dwell = 0;
                Hint(Label(s.Kind == Part.Probe ? s.Reversed ? "JamMode" : "TouchMode" :
                    s.Reversed ? "SpringOn" : "PullOn"));
            } else if (!crouch && held == 0 && s.Kind != Part.Cable) TurnOnBase();
            else Hint(Label(s.State.ToString()) + (s.ControlTarget is { } t ? " · " + Label(t.Kind.ToString()) : ""));
            return true;
        }
        if (s.Kind.IsRotor() && s.Kind != Part.Drive && (crouch || held != 0) && s.Kind != Part.Shaft) {
            string load = s.Supplied ? $"  ·  {Label("Load")} {s.LoadFraction * 100:0}%" : "";
            Hint(Status() + load);
            return true;
        }
        if (s.Kind.IsBar()) {
            int axis = s.Face switch { 0 => 1, 1 => 4, _ => 0 };
            Point3 pos = s.Position;
            SubsystemTerrain.ChangeCell(pos.X, pos.Y, pos.Z, Make(s.Kind, axis));
            Hint(Label(axis == 4 ? "Vertical" : axis == 1 ? "EastWest" : "NorthSouth"));
            return true;
        }
        if (s.Kind == Part.Drive) {
            if (crouch && held != 0) {
                TurnOnBase();
                return true;
            }
            if (!crouch) {
                s.Wind();
                Hint($"{Label("Wound")} {s.Winding:0} s  ·  {Label(s.Ratio.ToString())}");
            }
            else {
                if (s.Disengaged) { s.Ratio = Ratio.Direct; s.Disengaged = false; }
                else if (s.Ratio == Ratio.High) s.Disengaged = true;
                else s.Ratio++;
                Hint(Label(s.Disengaged ? "Open" : s.Ratio.ToString()) + "  ·  " + Status());
            }
            return true;
        }
        if (s.Kind == Part.Shaft && held == 0 && (crouch || s.Frame.LocalPort(ray.CellFace.Face) < 4)) {
            if (!crouch) m_line.ToggleClutch(s);
            else m_line.SetCoupling(s, s.ManualCoupling >= Coupling.Distributor ? Coupling.Straight : s.ManualCoupling + 1);
            Hint(Label(s.ManualCoupling.ToString()) + (s.Interlocked ? " · " + Label("Held") : ""));
            return true;
        }
        if (s.Kind == Part.Shaft && held != 0) {
            Hint($"{Label(s.Coupling.ToString())}  ·  {Status()} → {s.OutputSpeed * 60:0} rpm");
            return true;
        }
        if (s.Kind == Part.Junction && crouch) {
            if (held != 0 || s.Sample != 0) {
                s.Sample = held;
                Hint(held != 0 ? Label("Route") + Name(held) : Label("Alternate"));
            }
            else {
                s.Mirrored = !s.Mirrored;
                m_line.Refresh();
                Hint(Label("Mirror"));
            }
            return true;
        }
        if (crouch) {
            Hint(Status() + (s.Busy ? $"  ·  {Name(s.Value)} ×{s.Count}" : ""));
            return true;
        }
        if (s.Busy) {
            if (held != 0) { Hint(Status() + "  ·  " + Label("Take")); return true; }
            s.Count = ComponentInventoryBase.AcquireItems(miner.Inventory, s.Value, s.Count);
            if (s.Count == 0) s.Clear();
            else Eject(s);
            return true;
        }
        if (held != 0) {
            if (!s.Kind.IsTable()) { Hint(Status()); return true; }
            var bag = miner.Inventory;
            if (bag is ComponentCreativeInventory || bag.RemoveSlotItems(bag.ActiveSlotIndex, 1) == 1) {
                s.TryLoad(held, s.Face, true);
                Hint(Label("Loaded") + Name(held) + "  ·  " + Status());
            }
            return true;
        }
        TurnOnBase();
        return true;

        void TurnOnBase() {
            Point3 p = s.Position;
            SubsystemTerrain.ChangeCell(p.X,p.Y,p.Z,Make(s.Kind,s.Frame.Next));
            Hint(Label(s.Kind.ToString()) + "  ·  " + Label("Rotate"));
        }
    }
}
