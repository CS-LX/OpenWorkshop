using Engine;

namespace OpenWorkshop;

/// <summary>Each continuous pull cable has one tension. Its ends can only operate the part they face.</summary>
internal sealed class Interlocks {
    // Longer than a normal inventory polling interval (12 steps). A passing piece never winds the delay.
    public const int Delay = 21;
    readonly List<List<Station>> m_runs = [];
    readonly Dictionary<Station, List<Station>> m_cams = [];
    readonly Dictionary<Station, List<Station>> m_targets = [];
    readonly Dictionary<Station, List<Station>> m_probes = [];

    static bool Port(Station s, int face) => s.Kind switch {
        Part.Pushrod => Layout.RodAxis(face) == s.Face,
        Part.Cable => true,
        _ => face < 4 && face != s.Face
    };

    static Station? Target(WorkshopLine line, Station s) {
        if (s.Kind is Part.Cable or Part.Pushrod || line.At(s.Forward) is not { } target) return null;
        if (Layout.RodAxis(s.Face) == Layout.RodAxis(target.Face)) return null;
        if (s.Kind == Part.Fork) {
            if (target.Kind != Part.Shaft) return null;
            var gear = target.ManualCoupling == Coupling.Neutral ? target.ResumeCoupling : target.ManualCoupling;
            return gear == Coupling.Distributor ? null : target;
        }
        // Do not reach through the tool path of a cross-transfer.
        if (target.Kind == Part.Roller && line.ToolAt(target.Position) != null) return null;
        return target.Kind is Part.Belt or Part.Roller or Part.Feeder ? target : null;
    }

    public void Connect(WorkshopLine line) {
        m_runs.Clear();
        m_cams.Clear();
        foreach (var cam in line.Stations) {
            if (cam.Kind != Part.Timer || line.At(cam.Forward) is not { } end ||
                !end.Kind.IsControl() || !Port(end,Layout.Opposite(cam.Face))) continue;
            if (!m_cams.TryGetValue(end,out var cams)) m_cams[end] = cams = [];
            cams.Add(cam);
        }
        m_targets.Clear();
        m_probes.Clear();
        var visited = new HashSet<Point3>();
        foreach (Station first in line.Stations) {
            if (!first.Kind.IsControl()) {
                first.Interlocked = false;
                continue;
            }
            if (!visited.Add(first.Position)) continue;
            List<Station> run = [first];
            m_runs.Add(run);
            for (int i = 0; i < run.Count; i++) {
                Station s = run[i];
                s.ControlTarget = Target(line, s);
                if (s.ControlTarget is { } target) {
                    var map = s.Kind == Part.Probe ? m_probes : m_targets;
                    if (!map.TryGetValue(target, out var attachments)) map.Add(target, attachments = []);
                    attachments.Add(s);
                }
                s.CablePorts = 0;
                if (m_cams.TryGetValue(s,out var cams))
                    foreach (var cam in cams) s.CablePorts |= 1 << Layout.Opposite(cam.Face);
                for (int port = 0; port < 6; port++) {
                    if (!Port(s,port) || line.At(s.Position + Layout.Steps[port]) is not { } next ||
                        !next.Kind.IsControl() || !Port(next, Layout.Opposite(port))) continue;
                    s.CablePorts |= 1 << port;
                    if (visited.Add(next.Position)) run.Add(next);
                }
            }
        }
        Apply(restoring: true);
    }

    public void Passed(Station bed) {
        // A geared web can cross the entire roller footprint on the tick an inventory accepts it.
        if (!m_probes.TryGetValue(bed, out var probes)) return;
        foreach (Station probe in probes) {
            probe.Feeler = 1;
            probe.Dwell = 0;
        }
    }

    static bool Sense(Station probe) {
        var bed = probe.ControlTarget;
        // The follower sits over the last third of the travel, not over the entire inventory slot.
        bool contact = bed is { Busy: true, Released: true, Travel: >= .20f };
        // A spring cannot snap back instantly. Even the fastest pass still moves the latch.
        probe.Feeler = contact ? 1 : Math.Max(0, probe.Feeler - .25f);
        probe.Dwell = contact && bed!.Travel >= bed.Handoff ? Math.Min(Delay, probe.Dwell + 1) : 0;
        return probe.Reversed ? probe.Dwell >= Delay : bed != null && probe.Feeler > 0;
    }

    public bool Advance() {
        foreach (var run in m_runs) {
            bool tension = false;
            float step = 10f * WorkshopLine.Step;
            foreach (Station s in run) {
                if (s.Kind == Part.Probe) tension |= Sense(s);
                if (!m_cams.TryGetValue(s, out var cams)) continue;
                foreach (var cam in cams) {
                    if (!cam.Pulse) continue;
                    tension = true;
                    // At 360 rpm the lobe may be sampled only twice per turn.
                    // Follow the cam fast enough to reach the half-travel latch.
                    step = Math.Max(step, 3f * cam.Speed * WorkshopLine.Step);
                }
            }
            foreach (Station s in run) {
                s.Pull = Math.Clamp(s.Pull + (tension ? step : -step), 0, 1);
                // Tension stops the next intake immediately. The blade follows only once
                // the outgoing stock has cleared it, even if that piece is blocked.
                if (s.Kind == Part.Stop)
                    s.BladeDrop = s.ControlTarget is { Busy: true, Released: true } ? 0 :
                        Math.Min(s.Throw, s.BladeDrop + step);
                s.State = s.Kind is not (Part.Cable or Part.Pushrod) && s.ControlTarget == null ? Condition.NoTarget :
                    s.Pull >= .5f ? Condition.Pulled : Condition.Slack;
            }
        }
        return Apply(restoring: false);
    }

    bool Apply(bool restoring) {
        bool changed = false;
        foreach (var (target, arms) in m_targets) {
            bool engaged = false;
            foreach (Station arm in arms) engaged |= arm.Throw >= .5f;
            if (target.Interlocked == engaged) continue;
            if (target.Kind == Part.Shaft) {
                if (!restoring && engaged && target.ManualCoupling != Coupling.Neutral)
                    target.FreePhase = target.OutputPhase;
                changed = true;
            }
            target.Interlocked = engaged;
        }
        return changed;
    }
}
