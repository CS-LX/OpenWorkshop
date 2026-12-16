using Engine;
using TemplatesDatabase;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed partial class WorkshopTests {
    static (Yard yard, Station belt, Station probe, Station shaft, Station wheel) Branch(bool jam = false) {
        var y = new Yard();
        y.Add(Part.Drive,-1,0);
        var belt = y.Add(Part.Belt,0,0);
        var probe = y.Add(Part.Probe,1,0,3);
        probe.Reversed = jam;
        y.Add(Part.Cable,2,0);
        y.Add(Part.Fork,3,0,1);
        y.Add(Part.Drive,4,-1);
        var shaft = y.Add(Part.Shaft,4,0);
        y.Line.SetCoupling(shaft,Coupling.Reduce);
        var wheel = y.Add(Part.Flywheel,4,1);
        return (y,belt,probe,shaft,wheel);
    }

    [Fact] public void BackupOnlyOpensSelectedBranchAndRestoresItsRatio() {
        var (y,belt,probe,shaft,wheel) = Branch(true);
        var through = y.Bin(0,1);
        y.Run(120);
        Assert.True(belt.TryLoad(11,0));
        for (int i=0; i<100; i++) {
            y.Run(1);
            Assert.Equal(Coupling.Reduce,shaft.Coupling);
        }
        Assert.Equal(11,through.Dequeue());
        y.Bins.Clear();
        Assert.True(belt.TryLoad(12,0));
        y.Run(150);
        Assert.Equal(Coupling.Neutral,shaft.Coupling);
        Assert.True(shaft.Speed > 0 && belt.Speed > 0 && !wheel.Supplied);
        Assert.Equal(1,probe.Feeler);
        Assert.Equal(.30f,belt.Travel,4);
        Assert.True(belt.WorkPosition.Z < belt.Destination.Z);
        Assert.True(shaft.HasFitting(0) && !shaft.HasPort(0));
        var output = y.Bin(0,1);
        y.Run(100);
        Assert.Equal(12,Assert.Single(output));
        Assert.Equal(Coupling.Reduce,shaft.Coupling);
        Assert.Equal(shaft.Speed/2,wheel.Speed,4);
        Assert.Equal(0,probe.Pull);
    }

    [Fact] public void SideStopHoldsStockWithoutFreezingTheWebOrTakingExtraItems() {
        var (y,belt,_,shaft,_) = Branch();
        y.Add(Part.Cable,2,1);
        y.Add(Part.Stop,2,2,1);
        var feed = y.Add(Part.Feeder,3,2);
        y.Add(Part.Drive,4,2);
        var supply = y.Bin(3,1,21,22,23);
        var outbox = y.Bin(3,3);
        Assert.True(belt.TryLoad(11,0,true));
        y.Run(100);
        int left = supply.Count;
        Assert.True(left>0);
        Assert.True(feed.Interlocked && feed.Speed>0 && shaft.Interlocked);
        y.Run(240);
        Assert.Equal(left,supply.Count);
        Assert.Equal(3,supply.Count+outbox.Count+feed.Count);
        belt.Clear();
        y.Run(300);
        Assert.Empty(supply);
        Assert.Equal(new[]{21,22,23},outbox.ToArray());
        Assert.False(feed.Interlocked);
    }

    [Fact] public void SpringStopWaitsAtCenterAndReleasesWithoutRewinding() {
        var y = new Yard();
        var belt = y.Add(Part.Belt,0,0);
        y.Add(Part.Drive,-1,0);
        var stop = y.Add(Part.Stop,1,0,3);
        stop.Reversed = true;
        Assert.True(belt.TryLoad(41,0));
        var box = y.Bin(0,1);
        y.Run(90);
        Assert.Equal(0,belt.Travel);
        Assert.Equal(Condition.Held,belt.State);
        Assert.True(belt.Speed>0);
        stop.Reversed = false;
        y.Run(2);
        float past = belt.Travel;
        Assert.True(past>0);
        stop.Reversed = true;
        y.Run(1);
        Assert.True(belt.Travel > past);
        y.Run(90);
        Assert.Equal(41,Assert.Single(box));
    }

    [Fact] public void BrokenVerticalCableReturnsSpringAndNeverCarriesTorque() {
        var (y,belt,probe,shaft,_) = Branch();
        y.Line.Remove(new(2,5,0));
        foreach (int x in new[]{1,3}) y.Add(Part.Cable,x,1);
        for(int x=1;x<=3;x++) y.Line.Add(new Station(new(x,6,1),Part.Cable,0));
        Assert.True(belt.TryLoad(11,0,true));
        y.Run(90);
        Assert.True(shaft.Interlocked);
        var turn = y.Line.At(new(1,5,1))!;
        Assert.Equal((1<<4)|(1<<2),turn.CablePorts);
        Assert.Equal(0,turn.Ports);
        Assert.False(probe.Supplied);
        var middle = y.Line.Remove(new(2,6,1))!;
        y.Run(20);
        Assert.Equal(Coupling.Reduce,shaft.Coupling);
        y.Line.Add(middle);
        y.Run(20);
        Assert.True(shaft.Interlocked);
        y.Line.Rotate(probe,0);
        y.Run(20);
        Assert.Equal(Coupling.Reduce,shaft.Coupling);
        Assert.Equal(Condition.NoTarget,probe.State);
    }

    [Fact] public void LoadedProbeSurvivesSaveAndDoesNotCancelManualNeutral() {
        var (y,belt,probe,shaft,_) = Branch(true);
        Assert.True(belt.TryLoad(12,0,true));
        y.Run(100);
        Assert.True(shaft.Interlocked);
        var data = new ValuesDictionary();
        WorkshopState.Write(data,y.Line.Stations);
        var next = new Yard();
        foreach (var station in WorkshopState.Read(data)) next.Line.Add(station);
        // Terrain recreates idle parts omitted from non-default save records.
        foreach (var s in y.Line.Stations)
            if (next.Line.At(s.Position)==null) next.Line.Add(new Station(s.Position,s.Kind,s.Face));
        var copy = next.Line.At(shaft.Position)!;
        next.Run(1);
        Assert.True(copy.Interlocked);
        Assert.Equal(Coupling.Reduce,copy.ManualCoupling);
        Assert.Equal(Interlocks.Delay,next.Line.At(probe.Position)!.Dwell);
        next.Line.ToggleClutch(copy);
        next.Line.At(belt.Position)!.Clear();
        next.Run(30);
        Assert.False(copy.Interlocked);
        Assert.Equal(Coupling.Neutral,copy.Coupling);
        next.Line.ToggleClutch(copy);
        Assert.Equal(Coupling.Reduce,copy.Coupling);
    }

    [Fact] public void EitherProbeCanPullOneLoopAndOnlyLastReleaseRestartsTheShaft() {
        var (y,belt,_,shaft,_) = Branch();
        y.Add(Part.Probe,2,1,0);
        var other = y.Add(Part.Roller,2,2,1);
        y.Add(Part.Drive,2,3);
        foreach(int x in new[]{1,2,3}) y.Add(Part.Cable,x,-1);
        Assert.True(belt.TryLoad(11,0,true) && other.TryLoad(12,1,true));
        y.Run(100);
        Assert.True(shaft.Interlocked);
        belt.Clear();
        y.Run(12);
        Assert.True(shaft.Interlocked);
        other.Clear();
        y.Run(16);
        Assert.False(shaft.Interlocked);
    }

    [Fact] public void ShortContactAtTheInventoryBoundaryStillTripsTheForkOnce() {
        var (y,belt,probe,shaft,_) = Branch();
        var box=y.Bin(0,1);
        y.Run(119);
        Assert.True(belt.TryLoad(17,0,true));
        belt.Released = true;
        belt.Travel = .19f;
        // A 4:1 output crosses the remaining .11 block in one 60 Hz step.
        y.Line.At(new(-1,5,0))!.Speed=5;
        belt.Speed=5;
        y.Line.Refresh();
        y.Run(1);
        Assert.Equal(17,Assert.Single(box));
        Assert.Equal(0,probe.Dwell);
        y.Run(3);
        Assert.True(shaft.Interlocked);
        y.Run(12);
        Assert.False(shaft.Interlocked);
    }

    [Fact] public void RigidPushrodSeparatesParallelRunsAndOnlyWorksOnItsAxis() {
        var (y,belt,_,shaft,_) = Branch();
        y.Line.Remove(new(2,5,0));
        var rod = y.Add(Part.Pushrod,2,0,1);
        var adjacent = y.Add(Part.Cable,2,1);
        Assert.True(belt.TryLoad(11,0,true));
        y.Run(90);
        Assert.True(shaft.Interlocked);
        Assert.Equal(10,rod.CablePorts);
        Assert.Equal(0,adjacent.Pull);
        Assert.Equal(0,rod.Ports);
        y.Line.Rotate(rod,4);
        y.Run(12);
        Assert.False(shaft.Interlocked);
        Assert.Equal(0,rod.CablePorts);
        y.Line.Rotate(rod,1);
        y.Run(12);
        Assert.True(shaft.Interlocked);
    }

    [Fact] public void ForkCannotOperateThroughAnAxialPortOrOnASixWayBox() {
        var (y,belt,_,shaft,_) = Branch();
        Assert.True(belt.TryLoad(11,0,true));
        y.Line.SetCoupling(shaft,Coupling.Distributor);
        y.Run(80);
        Assert.Equal(Condition.NoTarget,y.Line.At(new(3,5,0))!.State);
        Assert.False(shaft.Interlocked);
        y.Line.SetCoupling(shaft,Coupling.Straight);
        y.Line.Rotate(shaft,1);
        y.Run(8);
        Assert.False(shaft.Interlocked);
        Assert.False(shaft.HasFitting(3));
        Assert.Equal(3,WorkshopBlock.Face(WorkshopBlock.Placement(Part.Fork,1,Vector3.UnitZ,
            WorkshopBlock.Make(Part.Shaft),false)));
    }
}
