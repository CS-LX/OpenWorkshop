using Engine;

namespace OpenWorkshop;

// These numeric values are saved in block data. Append future parts at the end.
internal enum Part { Drive, Shaft, Roller, Ram, Platen, Breaker, Junction, Feeder, Belt }
internal enum Condition { Idle, Coasting, Running, Stalled, NoRam, Conflict, Waiting, Working, Blocked, NoRecipe }
internal enum Ratio { Direct, Low, High }
internal readonly record struct FormingJob(int Product, int Count, int Hits);

internal interface ILineWorld {
    bool HasMechanicalPower(Point3 position);
    FormingJob? Match(Part die, int value);
    int TakeOne(Point3 inventory);
    bool PutOne(Point3 inventory, int value);
    void Contact(Station bed, bool finished);
}

internal static class Layout {
    // Clockwise from +Z in the horizontal XZ plane.
    public static readonly Point3[] Steps = [Point3.UnitZ, Point3.UnitX, -Point3.UnitZ, -Point3.UnitX, Point3.UnitY, -Point3.UnitY];
    public const float BeltLength = 136f / 64;
    public static bool IsTable(this Part kind) => kind is Part.Roller or Part.Platen or Part.Breaker or Part.Junction or Part.Feeder or Part.Belt;
    public static float Pitch(this Part kind) => kind is Part.Feeder or Part.Belt ? BeltLength : 1.25f;
    public static bool IsDie(this Part kind) => kind is Part.Platen or Part.Breaker;
    public static float Stroke(float phase) {
        // Crank-slider with a connecting rod four times the crank radius.
        float cos = MathF.Cos(phase * MathF.Tau);
        return (5f - cos - MathF.Sqrt(15f + cos * cos)) * 0.5f;
    }
}

internal sealed class Station(Point3 position, Part kind, int face) {
    public readonly Point3 Position = position;
    public readonly Part Kind = kind;
    public int Face = face & 3;
    public Point3 Forward => Position + Layout.Steps[Face];
    public float Turns;
    public float Speed;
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
    public bool Released;
    public bool Rejected;
    public Condition State;
    public bool Supplied;
    public bool ContactThisStep;
    public bool Busy => Value != 0;
    public float Phase => Turns - MathF.Floor(Turns);
    public float Extension => Layout.Stroke(Phase);
    public Point3 Destination => Position + Layout.Steps[Exit];
    public int Side => (Face + (Mirrored ? 3 : 1)) & 3;

    public void Wind() {
        Disengaged = false;
        Winding = Math.Min(18f, Winding + 6f);
    }

    public bool TryLoad(int value, int entry, bool atCenter = false) {
        if (!Kind.IsTable() || Busy || value == 0) return false;
        Value = value;
        Count = 1;
        Entry = entry & 3;
        Exit = Face;
        Travel = atCenter ? 0 : -0.5f;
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

    public void Turn(int face) {
        Face = face & 3;
        if (Released) {
            Exit = Face;
            Travel = 0;
        }
    }

    public Vector3 WorkPosition {
        get {
            Point3 axis = Layout.Steps[Travel < 0 ? Entry : Exit];
            return new Vector3(Position) + new Vector3(0.5f, 0.588f, 0.5f) + new Vector3(axis) * Travel;
        }
    }
}
