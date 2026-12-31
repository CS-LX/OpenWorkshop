using Engine;

namespace OpenWorkshop;

/// <summary>A rigid line shaft. Angular momentum and every load are reflected to the input.</summary>
internal sealed class DriveTrain {
    public const float MaxSpeed = 6;
    public readonly List<Station> Members = [];
    public bool Conflicting;
    // A motor with multiple exposed faces contributes its rated torque only once per train.
    readonly HashSet<Point3> m_sources = [];
    float m_speed;
    float m_limit;
    float m_inertia;
    double m_clock;
    float m_clockGain = 1;

    public void Synchronize() {
        // Project each free rotor onto its new kinematic constraint. A light, stationary
        // extension slows the running shaft less than connecting another heavy flywheel.
        float momentum = 0;
        m_limit = MaxSpeed;
        m_inertia = 0;
        Station? slow = null;
        int low = int.MaxValue;
        foreach (Station s in Members) {
            int output = s.GearExponent + s.Shift(s.Face);
            if (Math.Abs(s.GearExponent) > 16 || Math.Abs(output) > 16) Conflicting = true;
            s.Gain = MathF.ScaleB(1, Math.Clamp(s.GearExponent, -16, 16));
            m_limit = Math.Min(m_limit, MaxSpeed / (s.Gain * Math.Max(1, s.OutputFactor)));
            float inertia = s.Kind switch {
                Part.Drive => .42f,
                Part.Rod => .012f,
                Part.Flywheel => .88f,
                Part.Outlet => .05f,
                Part.Ram => .095f,
                Part.Shaft => .026f + .012f * s.OutputFactor * s.OutputFactor,
                _ => .035f
            };
            momentum += inertia * s.Gain * s.Speed;
            m_inertia += inertia * s.Gain * s.Gain;
            int slowestPort = Math.Min(output, s.GearExponent);
            if (s.Kind.IsRotor() && (slow == null || slowestPort < low || (slowestPort == low && s.Speed > slow.Speed))) {
                slow = s;
                low = slowestPort;
            }
        }
        m_speed = Conflicting ? 0 : Math.Clamp(momentum / m_inertia, 0, m_limit);
        // Align witness marks at the slowest keyed rotor. Do not retime a cam (phantom
        // strikes) or a moving web (its texture must stay under the same workpiece).
        if (!Conflicting && slow != null) {
            m_clock = slow.GearExponent == low ? slow.Phase : slow.OutputPhase;
            m_clockGain = MathF.ScaleB(1, low);
        }
    }

    public void Advance(ILineWorld world, WorkshopLine line, float dt) {
        float torque = 0, drag = .08f, capacity = 0, damping = .22f;
        m_sources.Clear();
        foreach (Station part in Members) {
            part.ContactThisStep = false;
            part.MotorPorts = 0;
            if (Conflicting) {
                part.Speed = 0;
                part.Supplied = part.EngineDriven = false;
                part.LoadFraction = 0;
                part.State = Condition.GearConflict;
                continue;
            }
            // At twice input speed a given resisting moment costs twice the input torque.
            float gain = part.Gain;
            switch (part.Kind) {
                case Part.Rod:
                case Part.Drive:
                    bool rod = part.Kind == Part.Rod;
                    if (rod) drag += .008f * gain;
                    int inputs = 0;
                    // A plain shaft can pick up power only at its two free ends. The hand
                    // drive retains its original multi-face engine mount and selectable gear.
                    for (int i = 0; i < (rod ? 2 : 6); i++) {
                        int port = rod ? i == 0 ? part.Face : Layout.Opposite(part.Face) : i;
                        if (part.HasPort(port) || !world.HasMechanicalPower(part.Position, port)) continue;
                        part.MotorPorts |= 1 << port;
                        // Opening the hand drive disconnects torque, not its fitted motor shaft.
                        if (!part.Disengaged && m_sources.Add(part.Position + Layout.Steps[port])) inputs++;
                        if (!rod) break;
                    }
                    if (part.Disengaged) break;
                    bool motor = inputs > 0;
                    if (!motor) {
                        if (rod || part.MotorPorts != 0 || part.Winding <= 0) break;
                        part.Winding = Math.Max(0, part.Winding - dt);
                    }
                    float ratio = part.Ratio switch { Ratio.Low => .55f, Ratio.High => 1.65f, _ => 1f };
                    float limit = (motor ? 1.7f : 1.15f) * ratio;
                    float stall = (motor ? inputs * 3.4f : 1.9f) / ratio * gain;
                    capacity += stall;
                    if (m_speed * gain < limit) {
                        torque += stall * (1 - m_speed * gain / limit);
                        damping += stall * gain / limit;
                    }
                    break;
                case var driveKind when driveKind.IsPlatformDrive():
                    drag += gain * part.PlatformDrag;
                    break;
                case Part.Flywheel:
                    drag += .022f * gain;
                    break;
                case Part.PowerDock:
                    drag += gain * (.035f + .105f * part.StructureMass);
                    break;
                case Part.Outlet:
                    // IE2 has no per-consumer torque query. Reserve a fixed mechanical
                    // load for each installed output instead of offering free branches.
                    drag += .32f * gain;
                    break;
                case Part.Crank:
                case Part.Ram:
                    float stroke = part.Extension;
                    drag += gain * (.17f + .12f * stroke);
                    // Stock resists the closing punch, not the return stroke. The torque
                    // pulse travels back through the gear train to every driven branch.
                    if (stroke > .68f && part.Cycle < .5f &&
                        part.DrivenBed is { Busy: true, Travel: 0, Released: false, Rejected: false } bed &&
                        bed.NeedsTool && !line.Conflicted(bed.Position)) {
                        float resistance = bed.Die == Part.Breaker ? .84f : .58f;
                        drag += gain * resistance * ((stroke - .68f) / .32f);
                    }
                    break;
                case Part.Shaft:
                    drag += gain * (part.Coupling is Coupling.Reduce or Coupling.Multiply ? .055f : .018f);
                    break;
                default:
                    drag += gain * ((part.Busy ? .145f : .055f) + (part.Kind is Part.Feeder or Part.Belt ? .035f : 0));
                    break;
            }
        }
        if (Conflicting) return;
        bool powered = capacity > 0;
        float demand = drag + .22f * m_speed;
        float load = powered ? demand / capacity : 0;
        // Implicit damping keeps a light bare rod below its motor's free-running speed
        // even when a gearbox or second motor reflects a steep torque curve.
        m_speed = Math.Clamp(m_speed + (torque - demand) * dt / (m_inertia + damping * dt), 0, m_limit);
        if (m_speed < .00001f) m_speed = 0;
        // One double-precision angle drives all keyed hubs. Independently integrating
        // the fast and slow halves produces visible drift after a long production run.
        m_clock = (m_clock + (double)m_speed * m_clockGain * dt) % 1;
        foreach (Station part in Members) {
            part.Speed = m_speed * part.Gain;
            float delta = part.Speed * dt;
            part.ContactThisStep = part.Kind is Part.Ram or Part.Crank && part.Cycle < .5f && part.Cycle + delta >= .5f;
            // A reduction takes TWO input revolutions to bring its output key back to zero.
            part.Turns = part.Kind.IsRotor()
                ? (float)(m_clock * (part.Gain / m_clockGain) % (part.Coupling == Coupling.Reduce ? 2 : 1))
                // The nip rollers turn 7:2 and the drums 13:5. Wrap only on a complete turn.
                : (part.Turns + delta) % (part.Kind == Part.Feeder ? 2 : part.Kind is Part.Belt or Part.Ram ? 1 : 5);
            part.Supplied = powered;
            part.EngineDriven = m_sources.Count != 0;
            part.LoadFraction = load;
            part.State = m_speed > 0 ? powered ? Condition.Running : Condition.Coasting :
                powered ? Condition.Stalled : Condition.Idle;
            if (part is { Kind: Part.Outlet, State: Condition.Running }) {
                if (!part.EngineDriven) part.State = Condition.NeedEngine;
                else if (part.Speed < Station.DeliverySpeed) part.State = Condition.UnderSpeed;
            }
        }
    }
}
