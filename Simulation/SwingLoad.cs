using Engine;
using Game;
using TemplatesDatabase;

namespace OpenWorkshop;

// The captured cells stay in the departure frame until a complete quarter turn.
// Terrain never receives rounded intermediate poses.
internal sealed class SwingLoad(List<MovingBlock> cells,bool returning) {
    public readonly List<MovingBlock> Cells=cells;
    public readonly MobileRig Rig=new(cells);
    public bool Returning=returning;
    public readonly int Mass=cells.Sum(c=>StructureAssembly.Mass(c.Value));
    public readonly float Radius=cells.Max(c=>new Vector3(c.Offset).Length())+.87f;

    public static Matrix Rotation(Point3 axis,float quarters) {
        float angle=quarters*MathF.PI/2;
        return axis.X!=0 ? Matrix.CreateRotationX(angle*axis.X) :
            axis.Y!=0 ? Matrix.CreateRotationY(angle*axis.Y) : Matrix.CreateRotationZ(angle*axis.Z);
    }

    public static Point3 Rotated(Point3 v,Matrix rotation) {
        Vector3 p=Vector3.Transform(new Vector3(v),rotation);
        return new((int)MathF.Round(p.X),(int)MathF.Round(p.Y),(int)MathF.Round(p.Z));
    }

    public static MovingBlock Land(MovingBlock block,Matrix rotation) {
        int Turn(int face) => Array.IndexOf(Layout.Steps,Rotated(Layout.Steps[face],rotation));
        int value=block.Value;
        if (StructureAssembly.Is(value,Part.Latch) || StructureAssembly.Is(value,Part.Truss) ||
            Terrain.ExtractContents(value)==WorkshopBlock.Index &&
            (WorkshopBlock.Kind(value).IsVehicle() || WorkshopBlock.Kind(value).IsMobileTool() || WorkshopBlock.Kind(value)==Part.Carrier)) {
            var frame=WorkshopBlock.Frame(value);
            int next=WorkshopBlock.Make(WorkshopBlock.Kind(value),Turn(frame.Front),Turn(frame.Up));
            value=Terrain.ReplaceData(value,Terrain.ExtractData(next)|(Terrain.ExtractData(value)&WorkshopBlock.LockBit));
        } else if (Terrain.ExtractContents(value)==ChestBlock.Index) {
            int data=Terrain.ExtractData(value);
            value=Terrain.ReplaceData(value,(data&~3)|Turn(data&3));
        } else if (StructureAssembly.IsLog(Terrain.ExtractContents(value))) {
            int data=Terrain.ExtractData(value);
            value=Terrain.ReplaceData(value,WoodBlock.SetCutFace(data,Turn(WoodBlock.GetCutFace(data))));
        }
        return new MovingBlock { Offset=Rotated(block.Offset,rotation),Value=value };
    }

    public static Vector3 Center(Station s) => new Vector3(s.Anchor)+new Vector3(.5f);
    public static Matrix Transform(Station s) =>
        Rotation(s.Rail,s.Displacement-s.Dock)*Matrix.CreateTranslation(Center(s));

    public void Save(ValuesDictionary data,float displacement) {
        Rig.Save(data);
        data.SetValue("SwingPosition",displacement);
        data.SetValue("SwingReturn",Returning);
        var parts=new ValuesDictionary();
        foreach (var c in Cells) {
            var item=new ValuesDictionary();
            item.SetValue("Offset",c.Offset);
            item.SetValue("Value",c.Value);
            parts.SetValue(parts.Count.ToString(),item);
        }
        data.SetValue("SwingCells",parts);
    }
    public static void Restore(ValuesDictionary data,Station s) {
        if (!data.ContainsKey("SwingCells")) return;
        List<MovingBlock> parts=[];
        foreach (var pair in data.GetValue<ValuesDictionary>("SwingCells")) {
            var item=(ValuesDictionary)pair.Value;
            parts.Add(new MovingBlock { Offset=item.GetValue<Point3>("Offset"),Value=item.GetValue<int>("Value") });
        }
        if (parts.Count==0) return;
        s.Swing=new SwingLoad(parts,data.GetValue<bool>("SwingReturn"));
        s.Displacement=Math.Clamp(data.GetValue<float>("SwingPosition"),0,s.Range);
        s.Swing.Rig.Restore(data);
        s.StructureMass=s.Swing.Mass;
        s.PlatformAttached=true;
    }
}

// World axes and the three local axes suffice for a cube rotating about a
// cardinal axis. The remaining separating axes are parallel to these six.
internal readonly struct SwingCell(Vector3 center,Matrix rotation) {
    static Vector3 Abs(Vector3 a) => new(MathF.Abs(a.X),MathF.Abs(a.Y),MathF.Abs(a.Z));
    public BoundingBox Bounds {
        get {
            var half=(Abs(rotation.Right)+Abs(rotation.Up)+Abs(rotation.Forward))*.5f;
            return new(center-half,center+half);
        }
    }
    public bool Overlaps(BoundingBox box) {
        if (!PlatformSafety.Overlaps(Bounds,box)) return false;
        var offset=(box.Max+box.Min)*.5f-center;
        var half=(box.Max-box.Min)*.5f;
        bool Inside(Vector3 axis) => MathF.Abs(Vector3.Dot(offset,axis))<.4999f+Vector3.Dot(half,Abs(axis));
        return Inside(rotation.Right) && Inside(rotation.Up) && Inside(rotation.Forward);
    }
}
