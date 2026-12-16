using Engine;

namespace OpenWorkshop;

/// <summary>Local +Y points away from the supporting face. Local +Z is the output arrow.</summary>
internal readonly record struct Mounting(int Index) {
    // Keep the four original floor values first. A quarter turn sends +Z to +X.
    static readonly int[] Normals = [4,5,0,1,2,3];
    static readonly int[] Fronts = [
        0,1,2,3, 0,3,2,1,    // floor and ceiling
        4,3,5,1, 4,0,5,2,    // normals +Z and +X
        4,1,5,3, 4,2,5,0     // normals -Z and -X
    ];
    public const int Count = 24;
    static readonly Matrix[] Frames = Enumerable.Range(0,Count).Select(i => new Mounting(i).Build()).ToArray();
    public int Up => Normals[Index >> 2];
    public int Front => Fronts[Index];
    public Matrix Basis => Frames[Index];
    public Mounting Next => new((Index & ~3) | ((Index+1) & 3));

    public static IEnumerable<Mounting> All(Part kind) {
        if (kind == Part.Rod) return [For(kind,0),For(kind,1),For(kind,4)];
        return Enumerable.Range(0,kind.HasBase() ? Count : 4).Select(i => new Mounting(i));
    }

    public static Mounting For(Part kind, int face, int up = 4) {
        if (kind == Part.Rod) return new(Layout.RodAxis(face) == 4 ? 16 : face & 1);
        if (!kind.HasBase()) return new(face & 3);
        if ((uint)face >= 6) face &= 3;
        if ((uint)up >= 6 || face == up || face == Layout.Opposite(up))
            up = face >= 4 ? 2 : 4;
        int row = ((up+2)%6)*4;
        return new(Array.IndexOf(Fronts,face,row,4));
    }

    public static Mounting OnSurface(int normal, Vector3 view) {
        int row = ((normal+2)%6)*4;
        // The component into the wall should not affect the direction along the wall.
        float x = Vector3.Dot(view,new Vector3(Layout.Steps[Fronts[row+1]]));
        float z = Vector3.Dot(view,new Vector3(Layout.Steps[Fronts[row]]));
        if (normal < 4 && x*x+z*z < .01f) return new(row+1);
        return new(row+(MathF.Abs(x)>MathF.Abs(z) ? (x>0 ? 1 : 3) : (z>=0 ? 0 : 2)));
    }

    public int LocalPort(int port) {
        if (port == Up) return 4;
        if (port == Layout.Opposite(Up)) return 5;
        return (Array.IndexOf(Fronts,port,Index & ~3,4)-Index) & 3;
    }

    Matrix Build() {
        Vector3 up = new(Layout.Steps[Up]), forward = new(Layout.Steps[Front]);
        Vector3 right = Vector3.Cross(up,forward);
        var m = Matrix.Identity;
        m.M11=right.X; m.M12=right.Y; m.M13=right.Z;
        m.M21=up.X; m.M22=up.Y; m.M23=up.Z;
        m.M31=forward.X; m.M32=forward.Y; m.M33=forward.Z;
        // Models have their origin on the foot, while every connection pivots at mid-cell.
        m.Translation = (Vector3.UnitY-up)*Layout.AxisHeight;
        return m;
    }
}
