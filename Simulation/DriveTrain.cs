namespace OpenWorkshop;

/// <summary>A rigid line shaft. Angular momentum and every load are reflected to the input.</summary>
internal sealed class DriveTrain {
    public const float MaxSpeed = 6;
    public readonly List<Station> Members = [];
    public bool Conflicting;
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
                Part.Ram => .095f,
                Part.Shaft => .026f + .012f * s.OutputFactor * s.OutputFactor,
                _ => .035f
            };
            momentum += inertia * s.Gain * s.Speed;
            m_inertia += inertia * s.Gain * s.Gain;
            if (s.Kind is Part.Drive or Part.Shaft && Math.Min(output, s.GearExponent) < low) {
                slow = s;
                low = Math.Min(output, s.GearExponent);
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
        float torque = 0, drag = .08f;
        bool powered = false;
        foreach (Station part in Members) {
            part.ContactThisStep = false;
            if (Conflicting) {
                part.Speed = 0;
                part.Supplied = false;
                part.State = Condition.GearConflict;
                continue;
            }
            // At twice input speed a given resisting moment costs twice the input torque.
            float gain = part.Gain;
            switch (part.Kind) {
                case Part.Drive:
                    if (part.Disengaged) break;
                    bool motor = world.HasMechanicalPower(part.Position);
                    if (!motor && part.Winding <= 0) break;
                    if (!motor) part.Winding = Math.Max(0, part.Winding - dt);
                    float ratio = part.Ratio switch { Ratio.Low => .55f, Ratio.High => 1.65f, _ => 1f };
                    float limit = (motor ? 1.7f : 1.15f) * ratio;
                    torque += (motor ? 3.4f : 1.9f) / ratio * gain * Math.Max(0, 1 - m_speed * gain / limit);
                    powered = true;
                    break;
                case Part.Ram:
                    float stroke = part.Extension;
                    drag += gain * (.17f + .12f * stroke);
                    // Stock resists the closing punch, not the return stroke. The torque
                    // pulse travels back through the gear train to every driven branch.
                    if (stroke > .68f && part.Phase < .5f &&
                        line.At(part.Forward) is { Busy: true, Travel: 0, Released: false, Rejected: false } bed &&
                        bed.Kind.IsDie() && !line.Conflicted(bed.Position)) {
                        float resistance = bed.Kind == Part.Breaker ? .84f : .58f;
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
        m_speed = Math.Clamp(m_speed + (torque - drag - .22f * m_speed) * dt / m_inertia, 0, m_limit);
        if (m_speed < .00001f) m_speed = 0;
        // One double-precision angle drives all keyed hubs. Independently integrating
        // the fast and slow halves produces visible drift after a long production run.
        m_clock = (m_clock + (double)m_speed * m_clockGain * dt) % 1;
        foreach (Station part in Members) {
            part.Speed = m_speed * part.Gain;
            float delta = part.Speed * dt;
            part.ContactThisStep = part.Kind == Part.Ram && part.Phase < .5f && part.Phase + delta >= .5f;
            // A reduction takes TWO input revolutions to bring its output key back to zero.
            part.Turns = part.Kind is Part.Shaft or Part.Drive
                ? (float)(m_clock * (part.Gain / m_clockGain) % (part.Coupling == Coupling.Reduce ? 2 : 1))
                : (part.Turns + delta) % 1;
            part.Supplied = powered;
            part.State = m_speed > 0 ? powered ? Condition.Running : Condition.Coasting :
                powered ? Condition.Stalled : Condition.Idle;
        }
    }
}
