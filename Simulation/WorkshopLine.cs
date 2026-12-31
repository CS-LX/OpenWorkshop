using Engine;

namespace OpenWorkshop;

/// <summary>One fixed-step simulation per world. Ports connect by geometry, never by a stored machine ID.</summary>
internal sealed class WorkshopLine(ILineWorld world) {
    public const float Step = 1f / 60f;
    readonly Dictionary<Point3, Station> m_cells = [];
    readonly Dictionary<Point3, Station> m_heads = [];
    readonly HashSet<Point3> m_conflicts = [];
    readonly List<DriveTrain> m_trains = [];
    readonly List<Station> m_beds = [];
    readonly List<Station> m_ready = [];
    readonly List<Station> m_open = [];
    readonly Interlocks m_controls = new();
    bool m_dirty = true;
    double m_time;
    int m_cursor;
    int m_poll;

    public IEnumerable<Station> Stations => m_cells.Values;
    public Station? At(Point3 point) => m_cells.GetValueOrDefault(point);
    public Station? ToolAt(Point3 bed) => m_heads.GetValueOrDefault(bed);
    public bool Conflicted(Point3 bed) => m_conflicts.Contains(bed);
    public int Revision { get; private set; }
    public void Add(Station station) {
        Revision++;
        m_cells.Add(station.Position, station);
        if (station.Kind == Part.Outlet) world.SetOutlet(station, true);
        m_dirty = true;
    }

    public Station? Remove(Point3 point) {
        if (!m_cells.Remove(point, out Station? removed)) return null;
        Revision++;
        if (removed.Kind == Part.Outlet) world.SetOutlet(removed, false);
        m_dirty = true;
        return removed;
    }

    public void Rotate(Station station, int face, int? up = null) {
        if (station.Kind == Part.Outlet) world.SetOutlet(station, false);
        Revision++;
        station.Turn(face,up);
        if (station.Kind == Part.Outlet) world.SetOutlet(station, true);
        m_dirty = true;
    }

    public void SetCoupling(Station shaft, Coupling mode) {
        if (shaft.Kind != Part.Shaft) throw new ArgumentException("Expected a shaft.", nameof(shaft));
        if (shaft.ManualCoupling == mode) return;
        if (mode == Coupling.Neutral) {
            shaft.FreePhase = shaft.OutputPhase;
            shaft.ResumeCoupling = shaft.ManualCoupling;
        }
        shaft.Coupling = mode;
        m_dirty = true;
    }

    public void ToggleClutch(Station shaft) =>
        SetCoupling(shaft, shaft.ManualCoupling == Coupling.Neutral ? shaft.ResumeCoupling : Coupling.Neutral);

    // A keyed port must mate at BOTH ends. A deck can also transfer motion along its material path.
    bool Coupled(Station a, Station b, int port) {
        if (a.Kind == Part.Crank && a.Face == port || b.Kind == Part.Crank && b.Face == Layout.Opposite(port) ||
            a.TakesStroke || b.TakesStroke)
            return JoinsStroke(a,b) || JoinsStroke(b,a);
        if (!a.Accepts(port) || !b.Accepts(Layout.Opposite(port))) return false;
        if (a.Kind.IsRotor() || b.Kind.IsRotor()) return true;
        if (a.Kind == Part.Belt && b.Kind == Part.Belt)
            return a.Face == b.Face && (a.Forward == b.Position || b.Forward == a.Position);
        return Faces(a, b) || Faces(b, a);

        bool JoinsStroke(Station source, Station dest) {
            var crank = source.Kind == Part.Crank ? source : source.Actuator;
            return crank != null && source.Forward == dest.Position &&
                (dest.Actuator == crank || ToolAt(dest.Position) == crank && !Conflicted(dest.Position));
        }

        bool Faces(Station source, Station dest) => dest.Kind.IsTable() &&
            (source.Forward == dest.Position ||
             (source.Kind == Part.Junction && source.Position + Layout.Steps[source.Side] == dest.Position) ||
             (source.Kind == Part.Roller && ToolAt(source.Position) is { } head &&
                 source.Position + Layout.Steps[head.Face] == dest.Position));
    }

    // There is one moving surface per straight run. A new end inherits the running web's
    // texture registration, including when a section was added at the infeed.
    void JoinBelts() {
        foreach (Station first in m_beds) {
            if (first.Kind != Part.Belt) continue;
            Point3 step = Layout.Steps[first.Face];
            bool Matches(Station? s) => s is { Kind: Part.Belt } && s.Face == first.Face;
            if (Matches(At(first.Position - step))) continue;
            Station reference = first;
            int index = 0;
            for (Station? s = first; s != null && Matches(s); s = At(s.Forward), index++) {
                if (s.Speed > reference.Speed) reference = s;
                s.JoinedRear = index != 0;
                s.JoinedFront = Matches(At(s.Forward));
            }
            // Every two cells the same 128 texels recur. Use a world-space parity so
            // removing the first cell cannot move the painted splice on the rest.
            for (Station? s = first; s != null && Matches(s); s = At(s.Forward)) {
                s.BeltParity = (s.Position.X + s.Position.Z) & 1;
                s.Turns = reference.Phase;
            }
        }
    }

    public void Refresh() => m_dirty = true;

    void Rebuild() {
        m_dirty = false;
        m_heads.Clear();
        m_conflicts.Clear();
        foreach (Station s in m_cells.Values) s.Actuator = s.DrivenBed = null;
        foreach (Station s in m_cells.Values) {
            if (s.Kind is not (Part.Ram or Part.Crank)) continue;
            var target = s.Forward;
            if (s.Kind == Part.Crank) {
                while (At(target) is { Kind: Part.StrokeRod } link && link.Face == s.Face) {
                    link.Actuator = s;
                    target = link.Forward;
                }
                if (At(target) is { Kind: Part.StampHead or Part.CrushHead } tool && tool.Face == s.Face) {
                    tool.Actuator = s;
                    target = tool.Forward;
                    if (At(target) is not { Kind: Part.Fixture } vise || (vise.Face & 1) == (s.Face & 1)) continue;
                    tool.DrivenBed = vise;
                }
                else if (At(target)?.Kind != Part.Roller) continue;
            }
            else if (At(target)?.Kind == Part.Fixture) continue;
            s.DrivenBed = At(target);
            if (!m_heads.TryAdd(target,s)) m_conflicts.Add(target);
        }
        foreach (var tool in m_cells.Values) {
            if (tool.Kind is not (Part.StampHead or Part.CrushHead) || tool.DrivenBed is not { } vise ||
                Conflicted(vise.Position)) continue;
            var die = tool.Kind == Part.StampHead ? Part.Platen : Part.Breaker;
            if (vise.Die == die) continue;
            vise.Die = die;
            // Do not count blows from the old tool towards a new recipe.
            if (!vise.Released) { vise.Hits = 0; vise.Rejected = false; }
        }
        // A loose guided link has no rotating mass once its driving pin is gone.
        foreach (var link in m_cells.Values)
            if (link.TakesStroke && link.Actuator == null) link.Speed = 0;
        m_controls.Connect(this);
        RebuildPower();
    }

    void RebuildPower() {
        m_trains.Clear();
        m_open.Clear();
        m_beds.Clear();
        var seen = new HashSet<Point3>();
        var queue = new Queue<Station>();
        foreach (Station node in m_cells.Values) {
            node.Ports = node.FreePorts = 0;
            if (node.Coupling == Coupling.Neutral) m_open.Add(node);
            if (node.Kind.IsTable()) {
                bool stopShort = node.Kind is Part.Belt or Part.Feeder or Part.Junction or Part.Roller
                    && ToolAt(node.Position) == null;
                node.Handoff = stopShort && At(node.Released ? node.Destination : node.Forward)?.Kind.IsTable() != true
                    ? Layout.EndStop : .5f;
                m_beds.Add(node);
            }
        }
        // The clutch separates its jaws inside the bearing. Leave the external
        // shafts seated on both machines, even though the trains are independent.
        foreach (var open in m_open) {
            int rear = Layout.Opposite(open.Face);
            if (At(open.Forward) is not { } far ||
                !(far.Accepts(rear) || (far.Coupling == Coupling.Neutral && far.Face == rear))) continue;
            open.FreePorts |= 1 << open.Face;
            far.FreePorts |= 1 << rear;
        }
        JoinBelts();
        // A common speed coordinate is measured at the drive. Each port contributes a
        // power-of-two ratio. Comparing integer exponents also catches contradictory loops.
        foreach (Station node in m_cells.Values.OrderBy(s => s.Kind != Part.Drive)
            .ThenBy(s => s.Position.X).ThenBy(s => s.Position.Z).ThenBy(s => s.Position.Y)) {
            if (node.Kind.IsControl() || node.Kind.IsPassive() || !seen.Add(node.Position)) continue;
            var train = new DriveTrain();
            m_trains.Add(train);
            node.GearExponent = 0;
            queue.Enqueue(node);
            while (queue.TryDequeue(out Station? current)) {
                train.Members.Add(current);
                for (int port = 0; port < Layout.Steps.Length; port++) {
                    Station? neighbor = At(current.Position + Layout.Steps[port]);
                    if (neighbor == null || !Coupled(current, neighbor, port)) continue;
                    current.Ports |= 1 << port;
                    int exponent = current.GearExponent + current.Shift(port) - neighbor.Shift(Layout.Opposite(port));
                    if (seen.Add(neighbor.Position)) {
                        neighbor.GearExponent = exponent;
                        queue.Enqueue(neighbor);
                    }
                    else if (neighbor.GearExponent != exponent) train.Conflicting = true;
                }
            }
            train.Synchronize();
        }
        // Tie breaks for two feeders at a merge must not depend on chunk loading order.
        m_beds.Sort((a, b) => {
            int cmp = a.Position.X.CompareTo(b.Position.X);
            if (cmp == 0) cmp = a.Position.Z.CompareTo(b.Position.Z);
            return cmp == 0 ? a.Position.Y.CompareTo(b.Position.Y) : cmp;
        });
    }

    public void Advance(float elapsed) {
        if (m_dirty) Rebuild();
        m_time += Math.Clamp(elapsed, 0, 0.25f);
        while (m_time >= Step) {
            Tick();
            m_time -= Step;
        }
    }

    void Tick() {
        if (m_controls.Advance()) RebuildPower();
        foreach (DriveTrain train in m_trains) train.Advance(world, this, Step);
        // The far jaw of an open clutch remains keyed to its own load, which may
        // coast or be driven by a second motor. No torque crosses the air gap.
        foreach (Station s in m_open) {
            Station? far = At(s.Forward);
            int port = Layout.Opposite(s.Face);
            s.FreeSpeed = far == null || !far.Accepts(port) ? 0 :
                far.Kind == Part.Shaft && far.Face == port ? far.OutputSpeed : far.Speed;
            // An open jaw is still keyed to its neighbour. Sample that rotor rather than
            // integrating a second float clock which drifts on long coasting runs.
            if (far != null && far.Accepts(port) && far.Kind.IsRotor())
                s.FreePhase = far.Kind == Part.Shaft && far.Face == port ? far.OutputPhase : far.Phase;
            else s.FreePhase = (s.FreePhase + s.FreeSpeed * Step) % 1;
        }
        m_ready.Clear();
        m_poll = (m_poll + 1) % 12;
        foreach (Station bed in m_beds) {
            if (bed.Interlocked && (!bed.Busy || bed.Travel == 0)) bed.State = Condition.Held;
            bool gravity = bed.Kind == Part.Chute;
            if (bed.Rise != 0) {
                var space = bed.Position + Point3.UnitY * bed.Rise;
                if (At(space) != null || !world.IsClear(space)) {
                    bed.State = Condition.Blocked;
                    continue;
                }
                if (gravity) bed.State = bed.Busy ? Condition.Running : Condition.Idle;
                else if (!bed.Busy) {
                    bed.Lift = Math.Max(0, bed.Lift - Step * bed.Speed);
                    continue;
                }
            }
            if (bed.Speed <= 0 && !gravity) continue;
            if (bed.Kind == Part.Junction) {
                // Once dispatched, keep the real exit even if the player flips the branch.
                float target = bed.GateTarget;
                float delta = Step * bed.Speed * 9;
                bed.GateAngle += Math.Clamp(target - bed.GateAngle, -delta, delta);
            }
            if (bed is { Kind: Part.Feeder, Interlocked: false, Busy: false } && m_poll == 0) {
                Point3 rear = bed.Position - Layout.Steps[bed.Face];
                if (At(rear) == null) bed.TryLoad(world.TakeOne(rear), bed.Face);
            }
            if (!bed.Busy) continue;
            float travel = gravity ? Step * (1 + (bed.Travel + .5f) * 2) : Step * bed.Speed * bed.Kind.Pitch();
            if (bed.Travel < 0) {
                // A blank takes .4 turns to reach the centre. Admit it on the upstroke
                // so the returning shoe or punch cannot sweep through a late arrival.
                if (bed.Travel <= -.5f && (bed.NeedsTool || bed.Kind == Part.Roller) &&
                    ToolAt(bed.Position) is { } tool && !Conflicted(bed.Position) &&
                    (tool.Cycle is < .73f or > .84f)) {
                    bed.State = Condition.Waiting;
                    continue;
                }
                bed.Travel += travel;
                if (bed.Travel < 0) continue;
                travel = bed.Travel;
                bed.Travel = 0;
            }
            // The stop holds the workpiece. The web and the rest of the line can keep moving.
            if (bed is { Interlocked: true, Released: false }) {
                bed.State = Condition.Held;
                continue;
            }
            if (!bed.Released && !AtCenter(bed)) continue;
            if (bed.NeedsTool && bed is { Travel: 0, Hits: > 0 } && ToolAt(bed.Position) is { Extension: > 0.42f }) {
                bed.State = Condition.Working;
                continue;
            }
            // A blank waiting for an upstroke can sit right on the seam. Keep half a
            // block between centres so a faster infeed cannot pile a second blank on it.
            if (At(bed.Destination) is { Busy: true, Travel: < 0 } ahead && ahead.Entry == bed.Exit &&
                bed.Travel + travel > .5f + ahead.Travel) {
                bed.Travel = Math.Max(bed.Travel, .5f + ahead.Travel);
                bed.Overrun = 0;
                bed.State = Condition.Blocked;
                continue;
            }
            // Preserve only this crossing's residual distance, never accumulate it while blocked.
            bed.Overrun = bed is { Kind: Part.Belt, JoinedFront: true, Travel: < .5f }
                ? Math.Max(0, bed.Travel + travel - .5f) : 0;
            bed.Travel = Math.Min(bed.Handoff, bed.Travel + travel);
            if (bed.Travel >= bed.Handoff) m_ready.Add(bed);
        }
        // Transfer after motion so a workpiece can never travel twice in a tick.
        if (m_ready.Count == 0) return;
        int start = m_cursor % m_ready.Count;
        for (int i = 0; i < m_ready.Count; i++) {
            Station bed = m_ready[(i + start) % m_ready.Count];
            if (!Transfer(bed)) bed.State = Condition.Blocked;
        }
        m_cursor = (start + 1) % m_ready.Count;
    }

    bool AtCenter(Station bed) {
        bed.Exit = bed.Face;
        if (bed.Kind == Part.Elevator) {
            bed.Lift = Math.Min(1, bed.Lift + Step * bed.Speed);
            if (bed.Lift < 1) {
                bed.State = Condition.Working;
                return false;
            }
        }
        if (bed.Kind == Part.Junction) {
            if (bed.GateAngle != bed.GateTarget) {
                bed.State = Condition.Working;
                return false;
            }
            if (bed.GateTarget != 0) bed.Exit = bed.Side;
            bed.Handoff = At(bed.Destination)?.Kind.IsTable() == true ? .5f : Layout.EndStop;
        }
        Station? head = ToolAt(bed.Position);
        if (bed.NeedsTool || (bed.Kind == Part.Roller && head != null)) {
            if (m_conflicts.Contains(bed.Position)) {
                bed.State = Condition.Conflict;
                return false;
            }
            if (head == null) {
                bed.State = Condition.NoRam;
                return false;
            }
            if (bed.Rejected) {
                bed.State = Condition.NoRecipe;
                return false;
            }
            bed.State = Condition.Waiting;
            if (bed.Kind == Part.Roller) {
                bed.Exit = head.Face;
                // A hand-loaded piece that missed the pushing face waits for the next stroke.
                float previous = head.Cycle - head.Speed * Step;
                if (bed.Travel == 0 && previous > 0 && head.StrokeAt(previous) > .5f) return false;
                if (head.Cycle < .5f || head.ContactThisStep) {
                    float stroke = head.Kind == Part.Crank ? .36f : Layout.ShuttleTravel;
                    bed.Travel = Math.Max(0, stroke * (head.ContactThisStep ? 1 : head.Extension) - stroke / 2);
                }
            }
            if (!head.ContactThisStep) return false;
            if (bed.Kind == Part.Roller) {
                // The same cam becomes a cross-transfer on a roller deck.
                bed.Exit = head.Face;
                bed.Hits = 1;
                world.Contact(bed, true);
            }
            else {
                FormingJob? match = world.Match(bed.Die, bed.Value);
                if (match is not { Product: not 0, Count: > 0, Hits: > 0 } job) {
                    bed.Rejected = true;
                    bed.State = Condition.NoRecipe;
                    return false;
                }
                bed.Hits++;
                bool finished = bed.Hits >= job.Hits;
                world.Contact(bed, finished);
                if (!finished) return false;
                bed.Value = job.Product;
                bed.Count = job.Count;
            }
        }
        bed.Released = true;
        return true;
    }

    bool Transfer(Station bed) {
        Station? next = At(bed.Destination);
        if (next is { Rise: not 0 } && next.Face != bed.Exit) return false;
        if (next is { Kind: Part.Belt } && bed.Kind == Part.Belt && (bed.Exit ^ 2) == next.Face)
            return false;
        bool placed = next?.TryLoad(bed.Value, bed.Exit) ?? m_poll == 0 && world.PutOne(bed.Destination, bed.Value);
        if (!placed) return false;
        m_controls.Passed(bed);
        if (next != null && bed.Overrun > 0) next.Travel += bed.Overrun;
        if (bed is { Kind: Part.Junction, Sample: 0 }) bed.Alternate = !bed.Alternate;
        if (--bed.Count == 0) bed.Clear();
        return true;
    }
}
