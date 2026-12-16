namespace OpenWorkshop;

internal sealed class DriveTrain {
    public readonly List<Station> Members = [];
    public float Speed;

    public void Synchronize() {
        // Joining two runs couples the flywheels. Keep existing angles to avoid phantom tool strikes.
        Speed = Members.Average(m => m.Speed);
    }

    public void Advance(ILineWorld world, float dt) {
        float torque = 0, drag = 0, inertia = 0.24f;
        bool powered = false;
        foreach (Station part in Members) {
            part.ContactThisStep = false;
            switch (part.Kind) {
                case Part.Drive:
                    inertia += 0.18f;
                    if (part.Disengaged) break;
                    bool motor = world.HasMechanicalPower(part.Position);
                    if (!motor && part.Winding <= 0) break;
                    if (!motor) part.Winding = Math.Max(0, part.Winding - dt);
                    float ratio = part.Ratio switch { Ratio.Low => 0.55f, Ratio.High => 1.65f, _ => 1f };
                    // A low gear trades angular speed for stall torque at the same input power.
                    float limit = (motor ? 1.7f : 1.15f) * ratio;
                    torque += (motor ? 3.4f : 1.9f) / ratio * Math.Max(0, 1 - Speed / limit);
                    powered = true;
                    break;
                case Part.Ram:
                    drag += 0.17f + 0.12f * part.Extension;
                    inertia += 0.06f;
                    break;
                case Part.Shaft:
                    drag += 0.018f;
                    break;
                default:
                    drag += part.Busy ? 0.145f : 0.055f;
                    if (part.Kind is Part.Feeder or Part.Belt) drag += .035f;
                    inertia += 0.025f;
                    break;
            }
        }
        Speed = Math.Max(0, Speed + (torque - drag - 0.22f * Speed - 0.08f) * dt / inertia);
        if (Speed < 0.0001f) Speed = 0;
        foreach (Station part in Members) {
            float phase = part.Phase;
            float next = phase + Speed * dt;
            part.ContactThisStep = part.Kind == Part.Ram && phase < 0.5f && next >= 0.5f;
            part.Turns = next - MathF.Floor(next);
            part.Speed = Speed;
            part.Supplied = powered;
            part.State = Speed > 0 ? powered ? Condition.Running : Condition.Coasting :
                powered ? Condition.Stalled : Condition.Idle;
        }
    }
}
