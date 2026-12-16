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
    bool m_dirty = true;
    double m_time;
    int m_cursor;
    int m_poll;

    public IEnumerable<Station> Stations => m_cells.Values;
    public Station? At(Point3 point) => m_cells.GetValueOrDefault(point);
    public Station? ToolAt(Point3 bed) => m_heads.GetValueOrDefault(bed);
    public bool Conflicted(Point3 bed) => m_conflicts.Contains(bed);
    public void Add(Station station) {
        m_cells.Add(station.Position, station);
        m_dirty = true;
    }

    public Station? Remove(Point3 point) {
        if (!m_cells.Remove(point, out Station? removed)) return null;
        m_dirty = true;
        return removed;
    }

    public void Rotate(Station station, int face) {
        station.Turn(face);
        m_dirty = true;
    }

    // Shafts have six keyed ports. Tables pass rotation along their route. A ram engages its bed.
    bool Coupled(Station a, Station b) {
        if (a.Kind is Part.Shaft or Part.Drive || b.Kind is Part.Shaft or Part.Drive) return true;
        return Faces(a, b) || Faces(b, a);

        bool Faces(Station a, Station b) => b.Kind.IsTable() &&
            (a.Forward == b.Position ||
             a.Kind == Part.Junction && a.Position + Layout.Steps[a.Side] == b.Position ||
             a.Kind == Part.Roller && ToolAt(a.Position) is { } head && a.Position + Layout.Steps[head.Face] == b.Position);
    }

    public void Refresh() => m_dirty = true;

    void Rebuild() {
        m_dirty = false;
        m_heads.Clear();
        m_conflicts.Clear();
        m_trains.Clear();
        m_beds.Clear();
        var seen = new HashSet<Point3>();
        var queue = new Queue<Station>();
        foreach (Station node in m_cells.Values) {
            if (node.Kind == Part.Ram && !m_heads.TryAdd(node.Forward, node)) m_conflicts.Add(node.Forward);
            if (node.Kind.IsTable()) m_beds.Add(node);
        }
        foreach (Station node in m_cells.Values) {
            if (!seen.Add(node.Position)) continue;
            var train = new DriveTrain();
            m_trains.Add(train);
            queue.Enqueue(node);
            while (queue.TryDequeue(out Station? current)) {
                train.Members.Add(current);
                foreach (Point3 step in Layout.Steps) {
                    Point3 pos = current.Position + step;
                    if (seen.Contains(pos) || !m_cells.TryGetValue(pos, out Station? neighbor) ||
                        !Coupled(current, neighbor)) continue;
                    queue.Enqueue(neighbor);
                    seen.Add(pos);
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
        foreach (DriveTrain train in m_trains) train.Advance(world, Step);
        m_ready.Clear();
        m_poll = (m_poll + 1) % 12;
        foreach (Station bed in m_beds) {
            if (bed.Speed <= 0) continue;
            if (bed.Kind == Part.Junction) {
                bool diverted = bed.Busy && bed.Released ? bed.Exit != bed.Face :
                    bed.Sample == 0 ? bed.Alternate : bed.Sample == bed.Value;
                float target = diverted ? (bed.Mirrored ? -1 : 1) * MathF.PI / 2 : 0;
                float delta = Step * bed.Speed * 9;
                bed.GateAngle += Math.Clamp(target - bed.GateAngle, -delta, delta);
            }
            if (bed.Kind == Part.Feeder && !bed.Busy && m_poll == 0) {
                Point3 rear = bed.Position - Layout.Steps[bed.Face];
                if (At(rear) == null) bed.TryLoad(world.TakeOne(rear), bed.Face);
            }
            if (!bed.Busy) continue;
            float travel = Step * bed.Speed * bed.Kind.Pitch();
            if (bed.Travel < 0) {
                bed.Travel = Math.Min(0, bed.Travel + travel);
                if (bed.Travel < 0) continue;
            }
            if (!bed.Released && !AtCenter(bed)) continue;
            if (bed.Kind.IsDie() && bed.Travel == 0 && bed.Hits > 0 && ToolAt(bed.Position) is { Extension: > 0.42f }) {
                bed.State = Condition.Working;
                continue;
            }
            bed.Travel = Math.Min(0.5f, bed.Travel + travel);
            if (bed.Travel >= 0.5f) m_ready.Add(bed);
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
        if (bed.Kind == Part.Junction) {
            bool turn = bed.Sample != 0 ? bed.Sample == bed.Value : bed.Alternate;
            if (turn) bed.Exit = bed.Side;
        }
        Station? head = ToolAt(bed.Position);
        if (bed.Kind.IsDie() || bed.Kind == Part.Roller && head != null) {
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
            if (bed.Kind == Part.Roller && head.Phase < .5f) {
                bed.Exit = head.Face;
                bed.Travel = Math.Max(0, .82f * head.Extension - .41f);
            }
            if (!head.ContactThisStep) return false;
            if (bed.Kind == Part.Roller) {
                // The same cam becomes a cross-transfer on a roller deck.
                bed.Exit = head.Face;
                bed.Hits = 1;
                world.Contact(bed, true);
            }
            else {
                FormingJob? match = world.Match(bed.Kind, bed.Value);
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
        bool placed = next != null
            ? next.TryLoad(bed.Value, bed.Exit)
            : m_poll == 0 && world.PutOne(bed.Destination, bed.Value);
        if (!placed) return false;
        if (bed.Kind == Part.Junction && bed.Sample == 0) bed.Alternate = !bed.Alternate;
        if (--bed.Count == 0) bed.Clear();
        return true;
    }
}
