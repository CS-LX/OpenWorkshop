using Engine;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed partial class WorkshopTests {
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CrankAndSlideStayPinnedThroughBothDeadCentres(int face) {
        var yard = new Yard();
        var ram = yard.Add(Part.Ram,0,0,face);
        var die = new Station(ram.Forward,Part.Platen,0);
        yard.Line.Add(die);
        yard.Line.Advance(0);
        List<Pose> parts = [];
        Vector3 World(string name, Vector3 point) => Vector3.Transform(point,
            parts.Single(p => p.Name == name).Matrix * ram.Frame.Basis);
        for (int i = 0; i <= 360; i++) {
            ram.Turns = i/360f;
            Motion.PoseParts(ram,yard.Line,parts);
            Assert.True(Vector3.Distance(World("Cam",new(0,.135f,0)),World("Link",Vector3.Zero)) < .0001f);
            Assert.True(Vector3.Distance(World("Link",new(0,-.54f,0)),World("Slide",new(0,.385f,0))) < .0001f);
            var contact = World("Press",new(0,.747f,1));
            Assert.InRange(contact.Y,.4769f,.7471f);
            var axis = new Vector3(Layout.Steps[face]);
            Assert.True(Vector3.Distance(contact - contact.Y*Vector3.UnitY,axis) < .0001f);
        }
    }

    [Fact] public void MissedCrossFeedWaitsForTheNextStrokeAndNeverPullsStockBack() {
        var yard = new Yard();
        yard.Add(Part.Drive,-2,0);
        var ram = yard.Add(Part.Ram,-1,0,1);
        var bed = yard.Add(Part.Roller,0,0);
        var bin = yard.Bin(1,0);
        ram.Turns=.46f;
        bed.TryLoad(11,0,true);
        bool returned = false;
        float previous = 0;
        for (int i=0; i<300 && bed.Busy; i++) {
            yard.Run(1);
            if (ram.Phase < .1f) returned = true;
            if (!returned) Assert.Equal(0,bed.Travel);
            if (!bed.Busy) break;
            Assert.True(bed.Travel >= previous);
            previous = bed.Travel;
        }
        Assert.True(returned);
        Assert.Equal(11,Assert.Single(bin));
        Assert.Equal(1,yard.Impacts);
    }

    [Theory]
    [InlineData((int)Part.Roller)]
    [InlineData((int)Part.Platen)]
    [InlineData((int)Part.Breaker)]
    public void LateArrivalWaitsOutsideTheMovingToolAndStillDelivers(int kind) {
        var yard = new Yard();
        yard.Add(Part.Drive,-2,0);
        var ram = yard.Add(Part.Ram,-1,0,1);
        var bed = yard.Add((Part)kind,0,0);
        var bin = bed.Kind == Part.Roller ? yard.Bin(1,0) : yard.Bin(0,1);
        ram.Turns=.39f;
        bed.TryLoad(11,0);
        yard.Run(4);
        Assert.Equal(-.5f,bed.Travel);
        Assert.Equal(0,yard.Impacts);
        yard.Run(480);
        Assert.Equal(bed.Kind == Part.Breaker ? 2 : 1,bin.Count);
        Assert.False(bed.Busy);
    }

    [Fact] public void StopBlocksIntakeButLetsTheDispatchedPieceClearBeforeDropping() {
        var (yard,belt,_,shaft,_) = Branch();
        yard.Add(Part.Cable,2,1);
        var stop = yard.Add(Part.Stop,2,2,1);
        var feed = yard.Add(Part.Feeder,3,2);
        yard.Add(Part.Drive,4,2);
        var source = yard.Bin(3,1,22);
        Assert.True(feed.TryLoad(21,0,true));
        yard.Run(100);
        Assert.True(feed.Released);
        Assert.True(belt.TryLoad(11,0,true));
        for (int i=0;i<100 && !shaft.Interlocked;i++) yard.Run(1);
        Assert.True(shaft.Interlocked && feed.Interlocked);
        Assert.Equal(0,stop.BladeDrop);
        var box = yard.Bin(3,3);
        for (int i=0;i<20 && feed.Busy;i++) yard.Run(1);
        Assert.Equal(21,Assert.Single(box));
        yard.Run(1);
        Assert.InRange(stop.BladeDrop,.01f,.2f);
        var saved = new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(saved,yard.Line.Stations);
        Assert.Equal(stop.BladeDrop,WorkshopState.Read(saved).Single(s=>s.Kind==Part.Stop).BladeDrop);
        yard.Run(40);
        Assert.Equal(1,stop.BladeDrop);
        Assert.Equal(22,Assert.Single(source));
        Assert.False(feed.Busy);
    }

    [Fact] public void TurntableFinishesIndexingAndDoesNotReverseAnInFlightExit() {
        var yard = new Yard();
        yard.Add(Part.Drive,-1,0);
        var gate = yard.Add(Part.Junction,0,0);
        gate.Sample=11;
        gate.TryLoad(11,0,true);
        yard.Run(1);
        Assert.False(gate.Released);
        Assert.Equal(0,gate.Travel);
        yard.Run(100);
        Assert.True(gate.Released);
        Assert.Equal(1,gate.Exit);
        Assert.Equal(MathF.PI/2,gate.GateAngle,5);
        gate.Mirrored=true;
        yard.Line.Refresh();
        yard.Run(60);
        Assert.Equal(MathF.PI/2,gate.GateAngle,5);
        var bin = yard.Bin(1,0);
        yard.Run(60);
        Assert.Equal(11,Assert.Single(bin));
        Assert.False(gate.Busy);
    }

    [Fact] public void OpenJawStaysKeyedToTheOppositeGearedRotorThroughSaveAndCutoff() {
        var yard = new Yard();
        var open = yard.Add(Part.Shaft,0,0);
        var gear = yard.Add(Part.Shaft,0,1,2);
        yard.Add(Part.Drive,0,2);
        yard.Line.SetCoupling(gear,Coupling.Reduce);
        yard.Line.ToggleClutch(open);
        gear.Turns=1.37f;
        for (int i=0; i<900; i++) {
            if (i==480) yard.Motor=false;
            yard.Run(1);
            Assert.Equal(gear.OutputPhase,open.OutputPhase,6);
            Assert.Equal(gear.OutputSpeed,open.OutputSpeed,6);
            Assert.False(open.HasPort(0));
        }
        var saved = new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(saved,yard.Line.Stations);
        var rebuilt = new Yard { Motor=false };
        foreach (var s in WorkshopState.Read(saved)) rebuilt.Line.Add(s);
        rebuilt.Run(1);
        Assert.Equal(open.OutputPhase,rebuilt.Line.At(open.Position)!.OutputPhase,5);
    }

    [Fact] public void FollowingBlankKeepsClearOfThePressInfeedWhileWaitingForAnUpstroke() {
        var yard = new Yard();
        yard.Add(Part.Drive,-2,0);
        var ram = yard.Add(Part.Ram,-1,0,1);
        var press = yard.Add(Part.Platen,0,0);
        var belt = yard.Add(Part.Belt,0,-1);
        var bin = yard.Bin(0,1);
        ram.Turns = .1f;
        press.TryLoad(11,0);
        belt.TryLoad(11,0,true);
        bool queued = false;
        for (int i=0; i<600 && bin.Count<2; i++) {
            yard.Run(1);
            if (!belt.Busy || !press.Busy) continue;
            queued |= belt.State == Condition.Blocked && press.Travel == -.5f;
            Assert.True(Vector3.Distance(press.WorkPosition,belt.WorkPosition) >= .4999f);
        }
        Assert.True(queued);
        Assert.Equal(new[] {12,12},bin.ToArray());
    }

    [Fact] public void DirectMotorHasAVisibleStubAndVerticalTableDriveClearsTheStockLane() {
        var yard = new Yard();
        var drive = yard.Add(Part.Drive,0,0);
        var belt = yard.Add(Part.Belt,2,0);
        var rod = new Station(belt.Position+Point3.UnitY,Part.Rod,4);
        yard.Line.Add(rod);
        yard.Run(1);
        List<Pose> poses = [];
        Motion.PoseParts(drive,yard.Line,poses);
        var motor = Assert.Single(poses,p => p.Name=="Axle");
        var end = Vector3.Transform(.5f*Vector3.UnitZ,motor.Matrix);
        Assert.True(end.Length()<.0001f);
        drive.Disengaged = true;
        yard.Run(1);
        Assert.False(drive.EngineDriven || drive.Supplied);
        Motion.PoseParts(drive,yard.Line,poses);
        Assert.Single(poses,p=>p.Name=="Axle");
        yard.Motor = false;
        yard.Run(1);
        Motion.PoseParts(drive,yard.Line,poses);
        Assert.DoesNotContain(poses,p=>p.Name=="Axle");
        Motion.PoseParts(belt,yard.Line,poses);
        Assert.Single(poses,p=>p.Name=="OverheadBearing");
        Assert.Single(poses,p=>p.Name=="TableStub");
        Assert.DoesNotContain(poses,p=>p.Name=="Axle");
        yard.Line.Remove(rod.Position);
        yard.Run(1);
        Motion.PoseParts(belt,yard.Line,poses);
        Assert.DoesNotContain(poses,p=>p.Name is "OverheadBearing" or "TableStub");
    }
}
