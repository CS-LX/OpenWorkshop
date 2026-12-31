using Engine;

namespace OpenWorkshop;

// These numeric values are saved in block data. Append future parts at the end.
internal enum Part { Drive, Shaft, Roller, Ram, Platen, Breaker, Junction, Feeder, Belt, Rod, Flywheel, Outlet, Probe, Cable, Fork, Stop, Pushrod, Timer, Crank, StrokeRod, Elevator, Chute, Fixture, StampHead, CrushHead, Hoist, Traverse, Platform, Truss, Latch, Spanner, Turntable, Hinge, RackDrive, Rack, EndStop, Winch, Pulley, Piston,
    Carrier, PowerDock, ItemDock, Mill, Drill, Saw, Grab, Tiller,
    Helm, Motor, Wheel, Steering, Propeller, Pontoon, LiftFan }
internal enum Condition { Idle, Coasting, Running, Stalled, NoRam, Conflict, Waiting, Working, Blocked, NoRecipe, GearConflict, NeedEngine, UnderSpeed, Held, NoTarget, Slack, Pulled }
internal enum Ratio { Direct, Low, High }
// Stored by number. The front of a geared coupling is identified by the arrow on its bearing.
internal enum Coupling { Straight, Reduce, Multiply, Distributor, Neutral }
internal readonly record struct FormingJob(int Product, int Count, int Hits);

internal interface ILineWorld {
    bool HasMechanicalPower(Point3 position, int port);
    void SetOutlet(Station station, bool connected);
    FormingJob? Match(Part die, int value);
    int TakeOne(Point3 inventory);
    bool PutOne(Point3 inventory, int value);
    void Contact(Station bed, bool finished);
    bool IsClear(Point3 cell) => true;
}

internal static class Layout {
    // Clockwise from +Z in the horizontal XZ plane.
    public static readonly Point3[] Steps = [Point3.UnitZ, Point3.UnitX, -Point3.UnitZ, -Point3.UnitX, Point3.UnitY, -Point3.UnitY];
    // Common centre of every mechanical port, including the host engine's face.
    public const float AxisHeight = .5f;
    public const float DeckHeight = .464f;
    public const float CrankRadius = .135f;
    public const float LinkLength = .54f;
    public const float RamTravel = 2 * CrankRadius;
    public const float PunchBottom = .747f;
    public const float ShuttleTravel = .82f;
    public const float JawTravel = .047f;
    public const float EndStop = .30f;
    public const float BeltLength = 2f;
    public const float FeederLength = 136f / 64;
    public static int Opposite(int port) => port < 4 ? port ^ 2 : port ^ 1;
    public static int RodAxis(int face) => face is 4 or 5 ? 4 : face & 1;
    public static bool HasPanel(this Part kind) => kind < Part.Truss;
    public static bool IsPassive(this Part kind) => kind is Part.Platform or Part.Truss or Part.Latch or Part.Spanner
        or Part.Rack or Part.EndStop or Part.Pulley or Part.Carrier or Part.ItemDock || kind.IsMobileTool() || kind.IsVehicle();
    public static bool IsVehicle(this Part kind) => kind is >=Part.Helm and <=Part.LiftFan;
    public static bool IsMobileTool(this Part kind) => kind is Part.Mill or Part.Drill or Part.Saw or Part.Grab or Part.Tiller;
    public static bool UsesDirectDriveControl(this Part kind) => kind.IsPlatformDrive() && !kind.HasPanel();
    public static bool IsPivot(this Part kind) => kind is Part.Turntable or Part.Hinge;
    public static int MaxRange(this Part kind) => kind switch {
        Part.Turntable => 4, Part.Hinge => 2, Part.RackDrive => 24, Part.Winch => 12, Part.Piston => 6, _ => 4
    };
    public static bool HasBase(this Part kind) => kind is Part.Drive or Part.Shaft or Part.Flywheel or Part.Outlet or Part.Latch or Part.Truss;
    public static bool IsControl(this Part kind) => kind is Part.Probe or Part.Cable or Part.Fork or Part.Stop or Part.Pushrod;
    public static bool IsBar(this Part kind) => kind is Part.Rod or Part.Pushrod;
    public static bool IsRotor(this Part kind) => kind is Part.Rod or Part.Timer or Part.Crank || kind.HasBase() && !kind.IsPassive();
    public static bool IsTable(this Part kind) => kind is Part.Roller or Part.Platen or Part.Breaker or Part.Junction or Part.Feeder or Part.Belt or Part.Elevator or Part.Chute or Part.Fixture;
    public static float Pitch(this Part kind) => kind switch {
        Part.Belt => BeltLength, Part.Feeder => FeederLength, _ => 1.25f
    };
    public static bool IsPlatformDrive(this Part kind) => kind.IsPivot() ||
        kind is Part.Hoist or Part.Traverse or Part.Piston or Part.RackDrive or Part.Winch;
    public static bool IsDie(this Part kind) => kind is Part.Platen or Part.Breaker;
    public static float Stroke(float phase) {
        // Crank-slider with a connecting rod four times the crank radius.
        float cos = MathF.Cos(phase * MathF.Tau);
        const float ratio = LinkLength / CrankRadius;
        // The wrist is BELOW the crank. When the rod tilts its vertical projection
        // shortens, raising the wrist relative to the simple sinusoidal travel.
        return (1 - cos + MathF.Sqrt(ratio * ratio - 1 + cos * cos) - ratio) * .5f;
    }
}

internal sealed class Station(Point3 position, Part kind, int face, int up = 4) {
    public readonly Point3 Position = position;
    public readonly Part Kind = kind;
    public Mounting Frame { get; private set; } = Mounting.For(kind,face,up);
    public int Face => Frame.Front;
    public Point3 Forward => Position + Layout.Steps[Face];
    public float Turns;
    public int Quarter;
    public int Range = kind.IsPivot() ? 1 : 2;
    public SwingLoad? Swing;
    public MobileRig? Rig;
    // Last aligned pitch serviced by this drive. Save this even if it is now braking.
    public int WorkedAt = -1;
    public float DockCycle;
    public bool ToolReach;
    public float Steer;
    public Point3 Anchor => Kind switch {
        Part.Turntable or Part.RackDrive => Position+Point3.UnitY,
        Part.Winch => Forward-Point3.UnitY,
        _ => Forward
    };
    public int Dock;
    public float Displacement;
    public bool PlatformAttached;
    // Recomputed from the host moving set when a saved load wakes.
    public int StructureMass;
    public float PlatformDrag => PlatformAttached
        ? .39f + Math.Max(0,StructureMass-6)*(Kind is Part.Hoist or Part.Winch or Part.Hinge ? .055f : .034f)
        : .052f;
    public Point3 Rail => Kind switch {
        Part.Hoist or Part.Turntable => Point3.UnitY,
        Part.Winch => -Point3.UnitY,
        _ => Layout.Steps[Face]
    };
    public float Cycle => (Phase + Quarter * .25f) % 1;
    public bool Pulse => Kind == Part.Timer && Cycle is >= .25f and < .5f;
    public Station? Actuator;
    public bool TakesStroke => Kind is Part.StrokeRod or Part.StampHead or Part.CrushHead;
    public bool NeedsTool => Kind.IsDie() || Kind == Part.Fixture;
    public Part Die = kind == Part.Fixture ? Part.Platen : kind;
    public Station? DrivenBed;
    public float Grip => Kind == Part.Fixture && Busy && !Released && !Rejected && Travel == 0 ? 1 : 0;
    public float Speed;
    // The manual selector stays where the player left it while a fork holds the jaws apart.
    public Coupling ManualCoupling;
    public Coupling Coupling {
        get => Kind == Part.Shaft && Interlocked ? Coupling.Neutral : ManualCoupling;
        set => ManualCoupling = value;
    }
    public bool Interlocked;
    public int CablePorts;
    public bool Reversed; // Probe: sustained contact only. Actuators: spring applied.
    public float Pull;
    public float Feeler;
    public float BladeDrop;
    public int Dwell;
    public Station? ControlTarget;
    public float Throw => Reversed && Kind is Part.Fork or Part.Stop ? 1 - Pull : Pull;
    public Coupling ResumeCoupling;
    public int Ports;
    public int FreePorts; // Fitted to an open clutch without transmitting torque.
    public int MotorPorts;
    public float LoadFraction;
    public bool EngineDriven;
    public const float DeliverySpeed = .5f; // IE2 accepts a binary drive signal above 30 rpm.
    public bool Delivering => Kind == Part.Outlet && EngineDriven && Speed >= DeliverySpeed && State == Condition.Running;
    public int GearExponent;
    public float Gain;
    public bool JoinedRear;
    public bool JoinedFront;
    public int BeltParity;
    public float Overrun;
    public int Shift(int port) => Kind != Part.Shaft || Face != port ? 0 : Coupling switch {
        Coupling.Reduce => -1, Coupling.Multiply => 1, _ => 0
    };
    public float OutputFactor => Coupling == Coupling.Neutral ? 0 : MathF.ScaleB(1f, Shift(Face));
    public float FreePhase;
    public float FreeSpeed;
    public float OutputSpeed => Coupling == Coupling.Neutral ? FreeSpeed : Speed * OutputFactor;
    public float OutputPhase => Coupling == Coupling.Neutral ? FreePhase : Turns * OutputFactor % 1f;
    public bool HasPort(int port) => (Ports & (1 << port)) != 0;
    public bool HasFitting(int port) => ((Ports | FreePorts) & (1 << port)) != 0;
    public bool Accepts(int port) => Kind switch {
        Part.Timer or Part.Crank => port < 4 && (port & 1) != (Face & 1),
        Part.StrokeRod or Part.StampHead or Part.CrushHead or Part.Chute => false,
        Part.Elevator => port < 4 && port != Face,
        _ when Kind.IsPassive() => false,
        Part.Hoist or Part.Traverse => port < 4 && port != Face,
        _ when Kind.IsPlatformDrive() => port < 4 && (port&1)!=(Face&1),
        _ when Kind.IsControl() => false,
        Part.Shaft => Coupling == Coupling.Distributor || port == Layout.Opposite(Face) || (port == Face && Coupling != Coupling.Neutral),
        Part.Rod or Part.Flywheel => port == Face || port == Layout.Opposite(Face),
        Part.Outlet or Part.PowerDock => port == Layout.Opposite(Face),
        _ => true
    };
    public float Winding;
    public bool Disengaged;
    public Ratio Ratio;
    public int Sample;
    public bool Alternate;
    public bool Mirrored;
    public float GateAngle;
    public int Value;
    public int Count;
    public int Hits;
    public int Entry;
    public int Exit;
    public float Travel;
    public float Lift;
    public int Rise => Kind switch { Part.Elevator => 1, Part.Chute => -1, _ => 0 };
    public bool CanLoad => Kind.IsTable() && !Busy && Lift == 0;
    public float SurfaceOffset => Kind == Part.Chute ? -(.5f + Travel) : Lift;
    // Reserve the last .2 block for the front half of the stock at a chest or open end.
    public float Handoff = .5f;
    public bool Released;
    public bool Rejected;
    public Condition State;
    public bool Supplied;
    public bool ContactThisStep;
    // Same material can leave and return while a finger is dragging the preceding piece.
    // A drag is local to this live station, so its identity is never persisted.
    public uint StockRevision { get; private set; }
    public bool Busy => Value != 0;
    public float Phase => Turns - MathF.Floor(Turns);
    public float Extension => StrokeAt(Cycle);
    public float StrokeAt(float phase) {
        if (Kind != Part.Crank) return Layout.Stroke(phase);
        float c = MathF.Cos(phase * MathF.Tau);
        const float ratio = .46f / .18f;
        return (1 - c + MathF.Sqrt(ratio * ratio - 1 + c*c) - ratio) / 2;
    }
    public Point3 Destination => Position + Layout.Steps[Exit] + Point3.UnitY * Rise;
    public int Side => (Face + (Mirrored ? 3 : 1)) & 3;
    public float GateTarget {
        get {
            bool divert = Sample == 0 ? Alternate : Sample == Value;
            int exit = Busy && Released ? Exit : divert ? Side : Face;
            if (exit == Face) return 0;
            return ((exit - Face) & 3) == 1 ? MathF.PI / 2 : -MathF.PI / 2;
        }
    }

    public void Wind() {
        Disengaged = false;
        Winding = Math.Min(18f, Winding + 6f);
    }

    public bool TryLoad(int value, int entry, bool atCenter = false) {
        if (!CanLoad || value == 0) return false;
        StockRevision++;
        Value = value;
        Count = 1;
        Entry = entry & 3;
        Exit = Face;
        Overrun = 0;
        Travel = atCenter && Kind != Part.Chute ? 0 : -0.5f;
        Released = false;
        Rejected = false;
        Hits = 0;
        return true;
    }

    public void Clear() {
        Value = Count = Hits = 0;
        Released = Rejected = false;
        Travel = 0;
    }

    public void Turn(int face, int? up = null) {
        Frame = Mounting.For(Kind,face,up ?? Frame.Up);
        if (Kind == Part.Probe) { Dwell = 0; Feeler = 0; }
        if (Kind == Part.Chute) {
            // A turn swings the entire ramp with the load, without lifting it back uphill.
            Entry = Exit = Face;
            return;
        }
        if (Released) {
            Exit = Face;
            Travel = 0;
        }
    }

    public Vector3 WorkPosition {
        get {
            Point3 axis = Layout.Steps[Travel < 0 ? Entry : Exit];
            return new Vector3(Position) + new Vector3(0.5f, 0.588f + SurfaceOffset, 0.5f) + new Vector3(axis) * Travel;
        }
    }
}
