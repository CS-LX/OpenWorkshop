using Engine;
using TemplatesDatabase;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed partial class WorkshopTests {
    [Fact] public void QuarterTurnCamControlsAnExistingStopAndRetainsItsOffset() {
        var y = new Yard();
        y.Add(Part.Drive,0,0);
        var a = y.Add(Part.Timer,1,0);
        var b = y.Add(Part.Timer,2,0);
        b.Quarter = 1;
        y.Add(Part.Cable,1,1);
        var stop = y.Add(Part.Stop,1,2,1);
        var belt = y.Add(Part.Belt,2,2);
        bool held=false, released=false, second=false;
        for (int i=0;i<260;i++) {
            y.Run(1);
            Assert.Equal(a.Phase,b.Phase,5);
            Assert.False(a.Pulse && b.Pulse);
            second |= b.Pulse;
            held |= belt.Interlocked;
            released |= held && !belt.Interlocked;
        }
        Assert.True(held && released && second && stop.ControlTarget == belt);
        ValuesDictionary save = new();
        WorkshopState.Write(save,y.Line.Stations);
        Assert.Equal(1,WorkshopState.Read(save).Single(t=>t.Position==b.Position).Quarter);
    }

    [Fact] public void FastCamStillLatchesOncePerRevolutionAtAnyStartingAngle() {
        // At 6 rps a quarter-turn spans only 2.5 fixed updates. Both possible
        // samples (two or three) must operate the cable before it falls slack.
        for (int i = 0; i < 10; i++) {
            var y = new Yard();
            var timer = y.Add(Part.Timer, 0, 0);
            y.Add(Part.Cable, 0, 1);
            y.Add(Part.Stop, 0, 2, 1);
            var belt = y.Add(Part.Belt, 1, 2);
            var controls = new Interlocks();
            controls.Connect(y.Line);
            timer.Speed = DriveTrain.MaxSpeed;
            int pulses = 0;
            for (int frame = 0; frame < 50; frame++) {
                timer.Turns = i * .01f + frame * WorkshopLine.Step * timer.Speed;
                bool prior = belt.Interlocked;
                controls.Advance();
                if (!prior && belt.Interlocked) pulses++;
            }
            Assert.Equal(5, pulses);
        }
    }

    [Fact] public void CrankStopsAtARotatedLinkAndPushesOnceAfterReconnection() {
        var y = new Yard();
        y.Add(Part.Drive,0,-1);
        var crank = y.Add(Part.Crank,0,0,1);
        var link = y.Add(Part.StrokeRod,1,0,1);
        var last = y.Add(Part.StrokeRod,2,0,1);
        var bed = y.Add(Part.Roller,3,0);
        var box = y.Bin(4,0);
        y.Run(3);
        Assert.Same(crank,y.Line.ToolAt(bed.Position));
        y.Line.Rotate(link,0);
        y.Run(3);
        Assert.Null(last.Actuator);
        Assert.Null(y.Line.ToolAt(bed.Position));
        Assert.Equal(0,last.Speed);
        y.Line.Rotate(link,1);
        bed.TryLoad(11,0,true);
        y.Run(220);
        Assert.Equal(11,Assert.Single(box));
        Assert.Equal(1,y.Impacts);
    }

    [Fact] public void LiftParksWithItsLoadAndChuteDeliversDownhillWithoutDrive() {
        var y = new Yard();
        var drive = y.Add(Part.Drive,-1,0);
        var lift = y.Add(Part.Elevator,0,0);
        var slope = new Station(lift.Forward + Point3.UnitY,Part.Chute,0);
        y.Line.Add(slope);
        lift.TryLoad(11,0,true);
        for (int i=0; i<120 && lift.Lift<.24f; i++) y.Run(1);
        Assert.InRange(lift.Lift,.24f,.29f);
        y.Line.Remove(drive.Position);
        lift.Speed=0;
        var saved=new ValuesDictionary();
        WorkshopState.Write(saved,y.Line.Stations);
        var restored=WorkshopState.Read(saved).Single(s=>s.Kind==Part.Elevator);
        Assert.Equal(lift.WorkPosition,restored.WorkPosition);
        y.Run(90);
        Assert.Equal(restored.Lift,lift.Lift);
        Assert.Equal(11,lift.Value);
        y.Line.Add(drive);
        for (int i=0;i<300 && !slope.Busy;i++) y.Run(1);
        Assert.True(slope.Busy && !lift.CanLoad);
        Assert.False(lift.TryLoad(14,0,true));
        Assert.Equal(0,slope.Speed);
        y.Run(180);
        Assert.True(lift.CanLoad);
        Assert.Equal(Condition.Blocked,slope.State);
        Assert.Equal(11,slope.Value);
        var box=y.Bin(0,2);
        y.Run(30);
        Assert.Equal(11,Assert.Single(box));
        Assert.False(slope.Busy);
    }

    [Fact] public void RotatingTheChuteKeepsStockOnTheRampAtItsCurrentHeight() {
        var y = new Yard();
        var chute = y.Add(Part.Chute, 0, 0);
        Assert.True(chute.TryLoad(11, 0));
        foreach (int face in new[] { 1, 2 }) {
            y.Run(face == 1 ? 5 : 22);
            var before = chute.WorkPosition;
            y.Line.Rotate(chute, face);
            var after = chute.WorkPosition;
            Assert.Equal(before.Y, after.Y, 5);
            Assert.Equal(face, chute.Entry);
            Assert.Equal(face, chute.Exit);
            Assert.Equal(.5f + (face == 1 ? chute.Travel : 0), after.X, 5);
            Assert.Equal(.5f - (face == 2 ? chute.Travel : 0), after.Z, 5);
        }
        y.Bins[chute.Destination] = new();
        y.Run(60);
        Assert.Equal(11, Assert.Single(y.Bins[chute.Destination]));
    }

    [Fact] public void LiftWillNotPushThroughAnOccupiedShaft() {
        var y = new Yard();
        y.Add(Part.Drive,-1,0);
        var lift = y.Add(Part.Elevator,0,0);
        var obstacle = new Station(lift.Position+Point3.UnitY,Part.Rod,0);
        y.Line.Add(obstacle);
        lift.TryLoad(11,0,true);
        y.Run(120);
        Assert.Equal(0,lift.Lift);
        Assert.Equal(Condition.Blocked,lift.State);
        y.Line.Remove(obstacle.Position);
        y.Run(120);
        Assert.Equal(1,lift.Lift);
        Assert.Equal(11,lift.Value);
    }

    [Fact] public void SameViseCanChangeToolsWithoutInheritingOldStrikes() {
        var y=new Yard();
        y.Add(Part.Drive,0,-1);
        var crank=y.Add(Part.Crank,0,0,1);
        y.Add(Part.StrokeRod,1,0,1);
        var stamp=y.Add(Part.StampHead,2,0,1);
        var vise=y.Add(Part.Fixture,3,0);
        var box=y.Bin(3,1);
        vise.TryLoad(11,0,true);
        y.Run(220);
        Assert.Same(crank,y.Line.ToolAt(vise.Position));
        Assert.Equal(12,box.Dequeue());
        Assert.Equal(2,y.Impacts);
        vise.TryLoad(11,0,true);
        for (int i=0;i<160 && vise.Hits==0;i++) y.Run(1);
        Assert.Equal(1,vise.Hits);
        y.Line.Remove(stamp.Position);
        var crusher=y.Add(Part.CrushHead,2,0,1);
        y.Line.Advance(0);
        Assert.Equal(0,vise.Hits);
        Assert.Equal(Part.Breaker,vise.Die);
        y.Run(280);
        Assert.Equal(new[]{13,13},box.ToArray());
        Assert.Equal(6,y.Impacts);
        y.Line.Rotate(crusher,3);
        vise.TryLoad(11,0,true);
        y.Run(220);
        Assert.Equal(0,vise.Hits);
        Assert.Equal(11,vise.Value);
    }

    [Fact] public void OpposingToolsDoNotStrikeTheSameVise() {
        var y=new Yard();
        var vise=y.Add(Part.Fixture,0,0);
        foreach (var sign in new[]{-1,1}) {
            y.Add(Part.Drive,2*sign,-1);
            y.Add(Part.Crank,2*sign,0,sign<0 ? 1 : 3);
            y.Add(Part.StampHead,sign,0,sign<0 ? 1 : 3);
        }
        vise.TryLoad(11,0,true);
        y.Run(180);
        Assert.True(y.Line.Conflicted(vise.Position));
        Assert.Equal(0,y.Impacts);
        Assert.Equal(11,vise.Value);
    }

    [Fact] public void CrankPinAndSliderAgreeThroughoutTheCycle() {
        var crank = new Station(default,Part.Crank,0);
        List<Pose> poses=[];
        for (int i=0;i<=360;i++) {
            crank.Turns=i/360f;
            Motion.PoseParts(crank,null,poses);
            Vector3 Point(string name,float z) => Vector3.Transform(Vector3.UnitZ*z,poses.Single(p=>p.Name==name).Matrix);
            Assert.True(Vector3.Distance(Point("CrankWeb",-.18f),Point("BigEnd",0))<.0001f);
            Assert.True(Vector3.Distance(Point("CrankSlide",0),Point("BigEnd",.46f))<.0001f);
        }
    }
}
