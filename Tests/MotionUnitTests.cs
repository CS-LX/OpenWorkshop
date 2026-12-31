using Engine;
using Game;
using TemplatesDatabase;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed class MotionUnitTests {
    [Fact] public void EveryAxisAndMountReturnsToTheSameLockedAttachmentAndOrientation() {
        foreach (var axis in Layout.Steps)
        foreach (var frame in Mounting.All(Part.Latch))
        foreach (var quarter in new[]{-2,-1,1,2,3,4}) {
            int value=WorkshopBlock.Make(Part.Latch,frame);
            value=Terrain.ReplaceData(value,Terrain.ExtractData(value)|WorkshopBlock.LockBit);
            var block=new MovingBlock { Offset=new(2,1,-2),Value=Terrain.ReplaceLight(value,13) };
            var turn=SwingLoad.Rotation(axis,quarter);
            var moved=SwingLoad.Land(block,turn);
            Assert.True(WorkshopBlock.Locked(moved.Value));
            Assert.Equal(13,Terrain.ExtractLight(moved.Value));
            var up=Vector3.Transform(new Vector3(Layout.Steps[frame.Up]),turn);
            Assert.True((up-new Vector3(Layout.Steps[WorkshopBlock.Frame(moved.Value).Up])).Length()<.001f);
            var back=SwingLoad.Land(moved,SwingLoad.Rotation(axis,-quarter));
            Assert.Equal(block.Offset,back.Offset);
            Assert.Equal(block.Value,back.Value);
        }
    }

    [Fact] public void HorizontalHingeTurnsTheFrameAsWellAsItsLogAndShoes() {
        var horizontal=SwingLoad.Rotation(Point3.UnitZ,1);
        var block=new MovingBlock { Offset=Point3.UnitY,Value=WorkshopBlock.Make(Part.Truss) };
        var moved=SwingLoad.Land(block,horizontal);
        Assert.Equal(-Point3.UnitX,moved.Offset);
        Assert.Equal(3,WorkshopBlock.Frame(moved.Value).Up);
        block.Value=Terrain.MakeBlockValue(BirchWoodBlock.Index,14,8);
        moved=SwingLoad.Land(block,horizontal);
        Assert.Equal(10,Terrain.ExtractData(moved.Value));
        Assert.Equal(14,Terrain.ExtractLight(moved.Value));
        Assert.Equal(block.Value,SwingLoad.Land(moved,SwingLoad.Rotation(Point3.UnitZ,-1)).Value);
    }

    [Fact] public void CornerOfRotatedBoundingBoxStaysEmptyButSweptEdgeBlocks() {
        var cell=new SwingCell(Vector3.Zero,SwingLoad.Rotation(Point3.UnitY,.5f));
        Assert.False(cell.Overlaps(new(new(.56f,0,.56f),new(.72f,.43f,.72f))));
        Assert.True(cell.Overlaps(new(new(.59f,0,-.1f),new(.72f,.43f,.1f))));
        Assert.False(cell.Overlaps(new(new(-.4f,.5f,-.4f),new(.4f,1.5f,.4f))));
    }

    [Fact] public void LoadingAReversedSwingKeepsTheOriginalDatumAndTheChosenLimit() {
        var drive=new Station(new(7,12,6),Part.Turntable,3) {
            Range=3,Dock=3,Displacement=1.36f,Swing=new SwingLoad([
                new() { Value=WorkshopBlock.Make(Part.Truss) },
                new() { Offset=new(0,0,1),Value=WorkshopBlock.Make(Part.Truss) }
            ],false)
        };
        var data=new ValuesDictionary();
        WorkshopState.Write(data,[drive]);
        var copy=Assert.Single(WorkshopState.Read(data));
        Assert.Equal(3,copy.Dock);
        Assert.Equal(3,copy.Range);
        Assert.True(copy.PlatformAttached);
        Assert.Equal(4,copy.StructureMass);
        Assert.False(copy.Swing!.Returning);
        Assert.Equal(SwingLoad.Transform(drive),SwingLoad.Transform(copy));
        Assert.Equal(drive.Swing.Cells[1].Offset,copy.Swing.Cells[1].Offset);
    }

    [Fact] public void LongStrokeAndRotaryStopsAreClampedIndependentlyOnLoad() {
        foreach (var (kind,max) in new[] { (Part.Turntable,4),(Part.Hinge,2),(Part.RackDrive,24),
            (Part.Winch,12),(Part.Piston,6),(Part.Traverse,4),(Part.Hoist,4) }) {
            var data=new ValuesDictionary();
            var drive=new Station(default,kind,0) { Range=777,Dock=800 };
            WorkshopState.Write(data,[drive]);
            var saved=Assert.Single(WorkshopState.Read(data));
            Assert.Equal(max,saved.Range);
            Assert.Equal(max,saved.Dock);
            Assert.Equal(max,saved.Displacement);
        }
    }

    [Fact] public void TelescopingSectionsStayEngagedAndThePadTracksTheFrame() {
        var piston=new Station(default,Part.Piston,0);
        List<Pose> poses=[];
        for (int i=0;i<=360;i++) {
            piston.Displacement=i/60f;
            Motion.PoseParts(piston,null,poses);
            Assert.Equal(8,poses.Count);
            Assert.Equal(.5f+piston.Displacement,poses[^1].Matrix.Translation.Z,4);
            float end=.43f;
            foreach (var tube in poses.Take(7)) {
                float nose=tube.Matrix.Translation.Z;
                Assert.True(nose-.946f>=-.5f && end-(nose-.946f)>.068f);
                end=nose;
            }
            Assert.InRange(poses[^1].Matrix.Translation.Z-end,.049f,.051f);
        }
    }

    [Fact] public void RopeJoinsTheClevisAndStopsAtTheActualSheave() {
        var line=new WorkshopLine(new PonderAssembly());
        var drum=new Station(new(0,15,0),Part.Winch,0);
        var wheel=new Station(drum.Forward,Part.Pulley,0);
        line.Add(drum);
        line.Add(wheel);
        List<Pose> poses=[];
        for (int n=0;n<=48;n++) {
            drum.Displacement=n*.25f;
            Motion.PoseParts(wheel,line,poses);
            var wire=poses.Single(p=>p.Name=="WireRope").Matrix;
            var eye=poses.Single(p=>p.Name=="Clevis").Matrix;
            Assert.True((Vector3.Transform(Vector3.UnitZ,wire)-eye.Translation).Length()<.0001f);
            Assert.Equal(-drum.Displacement,eye.Translation.Y,5);
        }
        line.Rotate(wheel,2);
        Motion.PoseParts(drum,line,poses);
        Assert.DoesNotContain(poses,p=>p.Name=="WireRope");
        Motion.PoseParts(wheel,line,poses);
        Assert.DoesNotContain(poses,p=>p.Name=="Clevis");
    }
}
