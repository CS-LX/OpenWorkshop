using Engine;
using Game;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed partial class WorkshopTests {
    [Fact] public void AClampHasSixFacesFourTurnsAndAnIndependentLock() {
        var block=new WorkshopBlock();
        foreach (var frame in Mounting.All(Part.Latch)) {
            var axis=Layout.Steps[frame.Up];
            int open=WorkshopBlock.Placement(Part.Latch,frame.Up,new Vector3(Layout.Steps[frame.Front]),
                WorkshopBlock.Make(Part.Truss),false);
            Assert.Equal(frame,WorkshopBlock.Frame(open));
            var cells=new Dictionary<Point3,int> {
                [default]=WorkshopBlock.Make(Part.Truss),[axis]=Terrain.ReplaceLight(open,9),
                [axis*2]=Terrain.MakeBlockValue(PlanksBlock.Index,0,7),
                [axis*3]=GraniteBlock.Index
            };
            var assembly=new StructureAssembly(p=>cells.GetValueOrDefault(p));
            Assert.Equal(PlatformCommand.Locked,assembly.Toggle(axis,(p,v)=>cells[p]=v));
            int locked=cells[axis];
            Assert.False(PonderAssembly.IsSnapshot(locked));
            for (int i=0;i<4;i++) {
                Assert.True(WorkshopBlock.Locked(cells[axis]));
                Assert.Equal(9,Terrain.ExtractLight(cells[axis]));
                Assert.Equal(frame.Up,WorkshopBlock.Frame(cells[axis]).Up);
                Assert.Equal(PlatformCommand.Ready,assembly.Trace(default,out var parts));
                Assert.Equal(3,parts.Count);
                Assert.Contains(parts,p=>p.Offset==axis*2 && p.Value==cells[axis*2]);
                cells[axis]=block.GetNextDirection(cells[axis]);
            }
            Assert.Equal(locked,cells[axis]);
            Assert.Equal(PlatformCommand.Released,assembly.Toggle(axis,(p,v)=>cells[p]=v));
            Assert.Equal(PlatformCommand.Ready,assembly.Trace(default,out var empty));
            Assert.Equal(2,empty.Count);
        }
        int tool=WorkshopBlock.Make(Part.Spanner);
        Assert.False(block.IsPlaceable_(tool));
        Assert.Equal(1,block.GetMaxStacking(tool));
    }

    [Fact] public void ClampsNeverRecruitMachinesContainersOrUnloadedNeighbours() {
        var axis=Point3.UnitY;
        var cells=new Dictionary<Point3,int> { [axis]=WorkshopBlock.Make(Part.Latch) };
        Point3? hidden=null;
        var rig=new StructureAssembly(p=>p==hidden ? null : cells.GetValueOrDefault(p));
        PlatformCommand Lock()=>rig.Toggle(axis,(p,v)=>cells[p]=v);
        Assert.Equal(PlatformCommand.NoFrame,Lock());
        cells[default]=WorkshopBlock.Make(Part.Truss);
        foreach (int v in new[]{0,ChestBlock.Index,WorkshopBlock.Make(Part.Ram),WorkshopBlock.Make(Part.Truss)}) {
            cells[axis*2]=v;
            Assert.Equal(PlatformCommand.Unsupported,Lock());
            Assert.False(WorkshopBlock.Locked(cells[axis]));
        }
        cells[axis*2]=GraniteBlock.Index;
        Assert.Equal(PlatformCommand.Protected,rig.Toggle(axis,(_,_)=>{}));
        Assert.Equal(PlatformCommand.Locked,Lock());
        hidden=axis*2;
        Assert.Equal(PlatformCommand.Unknown,rig.Trace(default,out _));
        hidden=null;
        cells[axis*2]=ChestBlock.Index;
        Assert.Equal(PlatformCommand.Unsupported,rig.Trace(default,out _));
        Assert.Equal(PlatformCommand.Released,Lock());
        Assert.Equal(ChestBlock.Index,cells[axis*2]);
    }

    [Fact] public void TwoClampsOnOneBeamReleaseIndependentlyWithoutDuplicatingTheLoad() {
        var cells=new Dictionary<Point3,int>();
        var beam=new Point3(0,2,0);
        var bottom=beam-Point3.UnitY;
        var side=beam+Point3.UnitX;
        int frame=WorkshopBlock.Make(Part.Truss);
        foreach (var p in new Point3[] { default,Point3.UnitX,new(2,0,0),new(2,1,0),new(2,2,0) })
            cells[p]=frame;
        cells[bottom]=WorkshopBlock.Make(Part.Latch);
        cells[side]=WorkshopBlock.Placement(Part.Latch,3,Vector3.UnitZ,frame,false);
        cells[beam]=Terrain.MakeBlockValue(OakWoodBlock.Index,0,1);
        var rig=new StructureAssembly(p=>cells.GetValueOrDefault(p));
        void Toggle(Point3 p,PlatformCommand expected) =>
            Assert.Equal(expected,rig.Toggle(p,(q,value)=>cells[q]=value));
        void CheckLoad(bool held) {
            Assert.Equal(PlatformCommand.Ready,rig.Trace(default,out var parts));
            Assert.Equal(held ? 8 : 7,parts.Count);
            Assert.Equal(held ? 15 : 12,parts.Sum(b=>StructureAssembly.Mass(b.Value)));
            Assert.Equal(held ? 1 : 0,parts.Count(b=>b.Offset==beam));
        }
        Toggle(bottom,PlatformCommand.Locked);
        Toggle(side,PlatformCommand.Locked);
        CheckLoad(true);
        Toggle(bottom,PlatformCommand.Released);
        CheckLoad(true);
        Toggle(side,PlatformCommand.Released);
        CheckLoad(false);
        Assert.Equal(Terrain.MakeBlockValue(OakWoodBlock.Index,0,1),cells[beam]);
    }

    [Fact] public void AClosedRingCountsEachCellOnceAndRejectsExcessWidthOrMass() {
        var cells=new Dictionary<Point3,int>();
        var rig=new StructureAssembly(p=>cells.GetValueOrDefault(p));
        int frame=WorkshopBlock.Make(Part.Truss);
        for (int x=0;x<5;x++) for (int z=0;z<5;z++)
            if (x is 0 or 4 || z is 0 or 4) cells[new(x,0,z)]=frame;
        cells[new(2,0,2)]=ChestBlock.Index;
        Assert.Equal(PlatformCommand.Ready,rig.Trace(default,out var ring));
        Assert.Equal(16,ring.Count);
        Assert.Equal(16,ring.Select(m=>m.Offset).Distinct().Count());
        cells[new(5,0,0)]=frame;
        Assert.Equal(PlatformCommand.TooLarge,rig.Trace(default,out _));
        cells.Remove(new(5,0,0));
        for (int x=1;x<4;x++) for (int z=1;z<4;z++) cells[new(x,0,z)]=frame;
        Assert.Equal(PlatformCommand.Overload,rig.Trace(default,out _));
        Assert.Equal(25,cells.Count);
    }

    [Fact] public void HeavyFrameStallsHandDriveInHighGearAndRecoversWithReduction() {
        var yard=new Yard { Motor=false };
        var motor=yard.Add(Part.Drive,0,0);
        var lift=yard.Add(Part.Hoist,1,0);
        motor.Wind(); motor.Wind();
        motor.Ratio=Ratio.High;
        lift.PlatformAttached=true;
        lift.StructureMass=30;
        yard.Run(100);
        Assert.Equal(Condition.Stalled,lift.State);
        Assert.Equal(0,lift.Speed);
        motor.Ratio=Ratio.Low;
        yard.Run(120);
        Assert.True(lift.Speed>0);
        Assert.True(PlatformTransport.Velocity(lift,30)<PlatformTransport.Velocity(lift,4));
        float heavy=lift.Speed;
        lift.StructureMass=4;
        yard.Run(120);
        Assert.True(lift.Speed>heavy);
    }
}
