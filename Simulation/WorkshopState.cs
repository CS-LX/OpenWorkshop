using Engine;
using TemplatesDatabase;

namespace OpenWorkshop;

/// <summary>Store only non-default stations. Terrain owns the part and its orientation.</summary>
internal static class WorkshopState {
    public static void Write(ValuesDictionary root, IEnumerable<Station> stations) {
        ValuesDictionary records = new();
        int count = 0;
        foreach (Station s in stations) {
            if (s.DockCycle==0 && !s.Kind.IsPlatformDrive() && s.Kind != Part.Shaft && s.Quarter == 0 && s.Lift == 0 && s is { Reversed: false, Pull: 0, Dwell: 0, Feeler: 0, Busy: false, Sample: 0, Mirrored: false, Alternate: false, Disengaged: false, Ratio: Ratio.Direct, Winding: 0, Speed: 0, Turns: 0 }) continue;
            ValuesDictionary data = new();
            data.SetValue("Point", s.Position);
            data.SetValue("Type", (int)s.Kind);
            data.SetValue("Face", s.Face);
            if (s.Kind.HasBase() && s.Frame.Up != 4) data.SetValue("MountNormal", s.Frame.Up);
            data.SetValue("Turns", s.Turns);
            if (s.DockCycle!=0) data.SetValue("DockCycle",s.DockCycle);
            if (s.Kind.IsPlatformDrive()) {
                if (s.WorkedAt>=0) data.SetValue("WorkedAt",s.WorkedAt);
                data.SetValue("Dock",s.Dock);
                data.SetValue("Range",s.Range);
                if (s.Swing!=null) s.Swing.Save(data,s.Displacement);
            }
            if (s.Lift != 0) data.SetValue("Lift", s.Lift);
            if (s.Quarter != 0) data.SetValue("Quarter", s.Quarter);
            data.SetValue("Speed", s.Speed);
            if (s.Kind == Part.Shaft) {
                data.SetValue("Coupling", (int)s.ManualCoupling);
                if (s.Coupling == Coupling.Neutral) {
                    data.SetValue("FreePhase", s.FreePhase);
                    data.SetValue("Resume", (int)s.ResumeCoupling);
                }
            }
            if (s.Kind.IsControl()) {
                data.SetValue("Reverse", s.Reversed);
                data.SetValue("Pull", s.Pull);
                if (s.Kind == Part.Stop) data.SetValue("BladeDrop", s.BladeDrop);
                data.SetValue("Dwell", s.Dwell);
                data.SetValue("Follower", s.Feeler);
            }
            if (s.Kind == Part.Drive) {
                data.SetValue("Wind", s.Winding);
                data.SetValue("Open", s.Disengaged);
                data.SetValue("Gear", (int)s.Ratio);
            }
            if (s.Kind == Part.Junction) {
                data.SetValue("Filter", s.Sample);
                data.SetValue("Flip", s.Mirrored);
                data.SetValue("Next", s.Alternate);
                data.SetValue("Angle", s.GateAngle);
            }
            if (s.Busy) {
                data.SetValue("Item", s.Value);
                data.SetValue("Count", s.Count);
                data.SetValue("Strikes", s.Hits);
                if (s.Kind == Part.Fixture) data.SetValue("Toothed",s.Die == Part.Breaker);
                data.SetValue("In", s.Entry);
                data.SetValue("Out", s.Exit);
                data.SetValue("Travel", s.Travel);
                data.SetValue("Released", s.Released);
            }
            records.SetValue((count++).ToString(), data);
        }
        root.SetValue("Stations", records);
    }

    public static IEnumerable<Station> Read(ValuesDictionary root) {
        foreach (var pair in root.GetValue("Stations", new ValuesDictionary())) {
            if (pair.Value is not ValuesDictionary data) continue;
            int type = data.GetValue("Type", -1);
            if (!Enum.IsDefined((Part)type)) continue;
            var s = new Station(data.GetValue<Point3>("Point"), (Part)type, data.GetValue("Face", 0),
                data.GetValue("MountNormal", 4)) {
                Turns = data.GetValue("Turns", 0f),
                DockCycle = Math.Clamp(data.GetValue("DockCycle",0f),0,1),
                WorkedAt = data.GetValue("WorkedAt",-1),
                Quarter = data.GetValue("Quarter", 0) & 3,
                Speed = Math.Clamp(data.GetValue("Speed", 0f), 0, DriveTrain.MaxSpeed),
                Coupling = (Part)type == Part.Shaft
                    ? (Coupling)Math.Clamp(data.GetValue("Coupling", (int)Coupling.Distributor), 0, (int)Coupling.Neutral)
                    : Coupling.Straight,
                Reversed = data.GetValue("Reverse", false),
                Pull = Math.Clamp(data.GetValue("Pull", 0f), 0, 1),
                BladeDrop = Math.Clamp(data.GetValue("BladeDrop", 0f), 0, 1),
                Feeler = Math.Clamp(data.GetValue("Follower", 0f), 0, 1),
                Dwell = Math.Clamp(data.GetValue("Dwell", 0), 0, Interlocks.Delay),
                FreePhase = data.GetValue("FreePhase", 0f),
                ResumeCoupling = (Coupling)Math.Clamp(data.GetValue("Resume", 0), 0, (int)Coupling.Distributor),
                Winding = Math.Clamp(data.GetValue("Wind", 0f), 0, 18),
                Disengaged = data.GetValue("Open", false),
                Ratio = (Ratio)Math.Clamp(data.GetValue("Gear", 0), 0, 2),
                Sample = data.GetValue("Filter", 0),
                Mirrored = data.GetValue("Flip", false),
                GateAngle = data.GetValue("Angle", 0f),
                Alternate = data.GetValue("Next", false)
            };
            if (s.TryLoad(data.GetValue("Item", 0), data.GetValue("In", 0))) {
                s.Count = Math.Max(1, data.GetValue("Count", 1));
                s.Hits = Math.Max(0, data.GetValue("Strikes", 0));
                if (s.Kind == Part.Fixture && data.GetValue("Toothed",false)) s.Die = Part.Breaker;
                s.Exit = data.GetValue("Out", s.Face) & 3;
                s.Travel = Math.Clamp(data.GetValue("Travel", 0f), -0.5f, 0.5f);
                s.Released = data.GetValue("Released", false);
            }
            if (s.Kind.IsPlatformDrive()) {
                s.Range = Math.Clamp(data.GetValue("Range",s.Range),1,s.Kind.MaxRange());
                s.Dock = Math.Clamp(data.GetValue("Dock",0),0,s.Range);
                s.Displacement = s.Dock;
                if (s.Kind.IsPivot()) SwingLoad.Restore(data,s);
            }
            if (s.Kind == Part.Elevator) s.Lift = Math.Clamp(data.GetValue("Lift", 0f),0,1);
            yield return s;
        }
    }
}
