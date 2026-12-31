using Engine;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed partial class WorkshopTests {
    sealed class Yard : ILineWorld {
        public readonly WorkshopLine Line;
        public readonly Dictionary<Point3, Queue<int>> Bins = [];
        public bool Motor = true;
        public int Impacts;
        public Yard() => Line = new WorkshopLine(this);
        public Station Add(Part kind, int x, int z, int face = 0) {
            Station item = new(new Point3(x, 5, z), kind, face);
            Line.Add(item);
            return item;
        }
        public Queue<int> Bin(int x, int z, params int[] stock) => Bins[new Point3(x, 5, z)] = new Queue<int>(stock);
        public readonly HashSet<(Point3 Position, int Port)> PoweredFaces = [];
        public readonly Dictionary<(Point3 Position, int Port),Station> Outlets = [];
        public bool HasMechanicalPower(Point3 pos, int port) =>
            Motor && port == 5 && Line.At(pos)?.Kind == Part.Drive || PoweredFaces.Contains((pos,port));
        public void SetOutlet(Station s, bool connected) {
            if (connected) Outlets.Add((s.Position,s.Face),s);
            else Outlets.Remove((s.Position,s.Face));
        }
        public FormingJob? Match(Part die, int value) => (die, value) switch {
            (Part.Platen, 11) => new(12, 1, 2),
            (Part.Breaker, 11) => new(13, 2, 3),
            _ => null
        };
        public void Contact(Station bed, bool finished) => Impacts++;
        public int TakeOne(Point3 inventory) => Bins.TryGetValue(inventory, out var q) && q.TryDequeue(out int v) ? v : 0;
        public bool PutOne(Point3 inventory, int value) {
            if (!Bins.TryGetValue(inventory, out var q)) return false;
            q.Enqueue(value);
            return true;
        }
        public void Run(int frames) {
            for (int i = 0; i < frames; i++) Line.Advance(WorkshopLine.Step);
        }
    }

    [Fact] public void OneManualChargeFormsPlateAndCoastsToRest() {
        var yard = new Yard { Motor = false };
        var drive = yard.Add(Part.Drive, -2, 0);
        yard.Add(Part.Ram, -1, 0, 1);
        var bed = yard.Add(Part.Platen, 0, 0);
        Assert.True(bed.TryLoad(11, 0, true));
        yard.Run(120);
        Assert.Equal(0, yard.Impacts);
        drive.Wind();
        yard.Run(300);
        Assert.Equal(12, bed.Value);
        Assert.Equal(2, yard.Impacts);
        Assert.Equal(Condition.Blocked, bed.State);
        yard.Run(80);
        Assert.True(drive.Speed > 0);
        Assert.Equal(Condition.Coasting, drive.State);
        yard.Run(200);
        Assert.Equal(0, drive.Speed);
        Assert.Equal(12, bed.Value);
    }

    [Fact] public void FullOutputStopsFeedThenDrainsAllProductsOnce() {
        var yard = new Yard();
        yard.Add(Part.Drive, -2, 0);
        yard.Add(Part.Ram, -1, 0, 1);
        var die = yard.Add(Part.Breaker, 0, 0);
        var feed = yard.Add(Part.Feeder, 0, -1);
        var stock = yard.Bin(0, -2, 11, 11, 11, 11);
        yard.Run(600);
        Assert.Equal(2, stock.Count);
        Assert.Equal(11, feed.Value);
        Assert.Equal(2, die.Count);
        Assert.Equal(3, yard.Impacts);
        var output = yard.Bin(0, 1);
        yard.Run(1200);
        Assert.Equal(Enumerable.Repeat(13, 8), output);
        Assert.Equal(12, yard.Impacts);
        Assert.False(die.Busy);
        Assert.Empty(stock);
    }

    [Fact] public void SameRamCrossFeedsRollerAndPowersItsSideDeck() {
        var yard = new Yard();
        var deck = yard.Add(Part.Roller, 0, 0);
        yard.Add(Part.Roller, 1, 0, 1);
        yard.Add(Part.Ram, -1, 0, 1);
        yard.Add(Part.Drive, -2, 0);
        var side = yard.Bin(2, 0);
        var straight = yard.Bin(0, 1);
        deck.TryLoad(19, 0);
        yard.Run(260);
        Assert.Equal(new[] { 19 }, side);
        Assert.Empty(straight);
        Assert.Equal(1, yard.Impacts);
    }

    [Fact] public void JunctionCanAlternateFilterAndMirror() {
        var yard = new Yard();
        yard.Add(Part.Drive, -1, -1);
        yard.Add(Part.Feeder, 0, -1);
        var gate = yard.Add(Part.Junction, 0, 0);
        var input = yard.Bin(0, -2, 5, 6, 7, 8);
        var forward = yard.Bin(0, 1);
        var side = yard.Bin(1, 0);
        yard.Run(500);
        Assert.Equal(new[] { 5, 7 }, forward);
        Assert.Equal(new[] { 6, 8 }, side);
        gate.Mirrored = true;
        gate.Sample = 7;
        yard.Line.Refresh();
        var left = yard.Bin(-1, 0);
        foreach (int v in new[] { 7, 7, 9 }) input.Enqueue(v);
        yard.Run(400);
        Assert.Equal(new[] { 7, 7 }, left);
        Assert.Equal(new[] { 5, 7, 9 }, forward);
    }

    [Fact] public void RecirculatingWorkpieceLeavesOnlyWhenFilterIsChanged() {
        var yard = new Yard();
        yard.Add(Part.Drive, -1, 0);
        var gate = yard.Add(Part.Junction, 0, 0);
        gate.Sample = 88;
        yard.Add(Part.Roller, 0, 1, 3);
        yard.Add(Part.Roller, -1, 1, 3);
        yard.Add(Part.Roller, -2, 1, 2);
        yard.Add(Part.Roller, -2, 0, 2);
        yard.Add(Part.Roller, -2, -1, 1);
        yard.Add(Part.Roller, -1, -1, 1);
        yard.Add(Part.Roller, 0, -1);
        var bin = yard.Bin(1, 0);
        gate.TryLoad(44, 0, true);
        yard.Run(1000);
        Assert.Empty(bin);
        Assert.Equal(44, Assert.Single(yard.Line.Stations, s => s.Busy).Value);
        gate.Sample = 44;
        yard.Run(600);
        Assert.Equal(new[] { 44 }, bin);
    }

    [Fact] public void MissingOrCompetingHeadsAndUnknownStockDoNotDestroyAnything() {
        var yard = new Yard();
        yard.Add(Part.Drive, 0, -1);
        var die = yard.Add(Part.Platen, 0, 0);
        die.TryLoad(77, 0);
        yard.Run(120);
        Assert.Equal(Condition.NoRam, die.State);
        yard.Add(Part.Ram, 1, 0, 3);
        var other = yard.Add(Part.Ram, -1, 0, 1);
        yard.Run(90);
        Assert.Equal(Condition.Conflict, die.State);
        yard.Line.Remove(other.Position);
        yard.Run(150);
        Assert.Equal(Condition.NoRecipe, die.State);
        Assert.Equal(77, die.Value);
        Assert.Equal(0, yard.Impacts);
    }

    [Fact] public void HeavyTrainNeedsReductionGearAndDisconnectStopsIt() {
        var yard = new Yard { Motor = false };
        var drive = yard.Add(Part.Drive, 0, -2);
        var link = yard.Add(Part.Shaft, 0, -1);
        for (int i = 0; i < 22; i++) yard.Add(Part.Roller, 0, i);
        drive.Ratio = Ratio.High;
        drive.Wind();
        yard.Run(60);
        Assert.Equal(Condition.Stalled, drive.State);
        drive.Ratio = Ratio.Low;
        yard.Run(100);
        Assert.True(drive.Speed > .1f);
        yard.Line.Remove(link.Position);
        yard.Run(100);
        Assert.Equal(0, yard.Line.At(new Point3(0, 5, 0))!.Speed);
        Assert.True(drive.Speed > .1f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void SaveReloadResumesPartialAndBlockedBatches(int strikes) {
        var a = new Yard();
        var drive = a.Add(Part.Drive, -2, 0);
        drive.Ratio = Ratio.Low;
        drive.Wind();
        a.Add(Part.Ram, -1, 0, 1);
        a.Add(Part.Breaker, 0, 0).TryLoad(11, 0);
        for (int i = 0; i < 500 && a.Impacts < strikes; i++) a.Run(1);
        Assert.Equal(strikes, a.Impacts);
        var root = new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(root, a.Line.Stations);
        var b = new Yard();
        foreach (var s in WorkshopState.Read(root)) b.Line.Add(s);
        Assert.Equal(Ratio.Low, b.Line.At(drive.Position)!.Ratio);
        var results = b.Bin(0, 1);
        b.Run(600);
        Assert.Equal(3 - strikes, b.Impacts);
        Assert.Equal(new[] { 13, 13 }, results);
    }

    [Fact] public void CrankSliderAndFixedStepAgreeAcrossFrameRates() {
        Assert.Equal(0, Layout.Stroke(0), 5);
        Assert.Equal(1, Layout.Stroke(.5f), 5);
        Assert.Equal(Layout.Stroke(.25f), Layout.Stroke(.75f), 5);
        var a = new Yard();
        var b = new Yard();
        var p = a.Add(Part.Drive, 0, 0);
        var q = b.Add(Part.Drive, 0, 0);
        a.Run(240);
        for (int i = 0; i < 120; i++) b.Line.Advance(1 / 30f);
        Assert.Equal(p.Phase, q.Phase, 6);
        Assert.Equal(p.Speed, q.Speed, 6);
    }

    [Fact] public void ContinuousBeltTracksItsSurfaceWithoutAcceptingSidePushes() {
        var yard = new Yard();
        var drive = yard.Add(Part.Drive, -2, 0);
        yard.Add(Part.Ram, -1, 0, 1);
        var belt = yard.Add(Part.Belt, 0, 0);
        belt.TryLoad(31, 0);
        var straight = yard.Bin(0,1);
        var side = yard.Bin(1,0);
        yard.Run(8);
        Assert.Equal(drive.Turns * Layout.BeltLength, belt.Travel + .5f, 5);
        Assert.True(Part.Belt.Pitch() > Part.Roller.Pitch());
        yard.Run(160);
        Assert.Equal(new[]{31}, straight);
        Assert.Empty(side);
        Assert.Equal(0, yard.Impacts);
    }

    [Fact] public void InMotionCrossTransferFollowsTheShoeBeforeReleasing() {
        var yard = new Yard();
        yard.Add(Part.Drive,-2,0);
        var head = yard.Add(Part.Ram,-1,0,1);
        var deck = yard.Add(Part.Roller,0,0);
        deck.TryLoad(31,0,true);
        bool seen = false;
        for (int i=0;i<100 && !deck.Released;i++) {
            yard.Run(1);
            if (deck.Released || deck.Travel<=0) continue;
            seen = true;
            Assert.Equal(1,deck.Exit);
            Assert.Equal(.82f*head.Extension-.41f,deck.Travel,5);
        }
        Assert.True(seen);
        Assert.Equal(1,yard.Impacts);
    }

    [Fact] public void RefusedOutputDoesNotAdvanceAlternator() {
        var yard = new Yard();
        yard.Add(Part.Drive,-1,0);
        var gate=yard.Add(Part.Junction,0,0);
        var side=yard.Bin(1,0);
        gate.TryLoad(8,0);
        yard.Run(300);
        Assert.Empty(side);
        Assert.False(gate.Alternate);
        var front=yard.Bin(0,1);
        yard.Run(30);
        Assert.Equal(new[]{8},front);
        Assert.True(gate.Alternate);
        gate.TryLoad(9,0);
        yard.Run(100);
        Assert.Equal(new[]{9},side);
    }

    [Fact] public void DisconnectingAFullDeckPreservesPayloadAndStopsDownstream() {
        var yard = new Yard();
        yard.Add(Part.Drive, 0, -1);
        var upstream = yard.Add(Part.Roller, 0, 0);
        var next = yard.Add(Part.Belt, 0, 1);
        next.TryLoad(8, 0);
        upstream.TryLoad(7, 0);
        yard.Run(150);
        Assert.Equal(Condition.Blocked, upstream.State);
        var detached = yard.Line.Remove(next.Position);
        Assert.Same(next, detached);
        Assert.Equal(8, detached!.Value);
        yard.Run(100);
        Assert.Equal(7, upstream.Value);
        Assert.Equal(1, upstream.Count);
    }

    [Fact] public void SavedFilterAndMirrorKeepTheirSelectedExit() {
        var a=new Yard();
        a.Add(Part.Drive,0,-1);
        var gate=a.Add(Part.Junction,0,0);
        gate.Sample=77;
        gate.Mirrored=true;
        gate.TryLoad(77,0,true);
        a.Run(100);
        var root=new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(root,a.Line.Stations);
        var b=new Yard();
        foreach (var s in WorkshopState.Read(root)) b.Line.Add(s);
        var restored=b.Line.At(gate.Position)!;
        Assert.Equal(77,restored.Sample);
        Assert.Equal(3,restored.Side);
        var output=b.Bin(-1,0);
        b.Run(100);
        Assert.Equal(new[]{77},output);
        Assert.False(restored.Busy);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void FourBeltsShareTwoBendsAndCarryStockWithoutSlippingAcrossSeams(int face) {
        var y = new Yard();
        Point3 step = Layout.Steps[face];
        Station Place(Part kind, int n) => y.Add(kind, step.X*n, step.Z*n, face);
        Place(Part.Drive, -1);
        var run = Enumerable.Range(0,4).Select(n => Place(Part.Belt,n)).ToArray();
        y.Run(40);
        Assert.True(run[0].TryLoad(42,face));
        List<Pose> poses = [];
        int bends = 0, pulleys = 0;
        foreach (var belt in run) {
            Motion.PoseParts(belt,y.Line,poses);
            bends += poses.Count(p => p.Name == "GreenNose");
            pulleys += poses.Count(p => p.Name == "Tensioner");
            Assert.Equal(belt == run[0], !belt.JoinedRear);
            Assert.Equal(belt == run[3], !belt.JoinedFront);
        }
        Assert.Equal(2,bends);
        Assert.Equal(2,pulleys);
        float distance = 0;
        int crossed = 0;
        for (int i=0; i<240 && distance<3.66f; i++) {
            y.Run(1);
            distance += run[0].Speed * WorkshopLine.Step * Layout.BeltLength;
            Station carrying = Assert.Single(run, s => s.Busy);
            int index = Array.IndexOf(run,carrying);
            if (index > crossed) crossed++;
            Assert.Equal(distance, index + carrying.Travel + .5f, 4);
            Assert.Equal(42,carrying.Value);
            Assert.Equal(run[0].Phase,carrying.Phase,6);
        }
        Assert.Equal(3,crossed);
        y.Line.Remove(run[1].Position);
        y.Run(1);
        Assert.False(run[0].JoinedFront);
        Assert.False(run[2].JoinedRear);
        Assert.True(run[2].JoinedFront);
        y.Line.Rotate(run[2],(face+1)&3);
        y.Run(1);
        Assert.False(run[2].JoinedFront);
        Assert.False(run[3].JoinedRear);
    }

    [Fact] public void ExtendingARunningWebAtTheBackDoesNotRewindIt() {
        var y = new Yard();
        y.Add(Part.Drive,-1,0);
        var web = y.Add(Part.Belt,0,0);
        y.Run(22);
        float phase = web.Phase;
        var extra = y.Add(Part.Belt,0,-1);
        y.Line.Advance(0);
        Assert.Equal(phase, web.Phase,6);
        Assert.Equal(phase, extra.Phase,6);
        Assert.NotEqual(web.BeltParity,extra.BeltParity);
        var side = y.Add(Part.Belt,1,0,0);
        var opposite = y.Add(Part.Belt,0,1,2);
        y.Run(1);
        Assert.False(web.JoinedFront);
        Assert.False(side.JoinedRear);
        Assert.False(opposite.JoinedFront);
        Assert.Equal(0,opposite.Speed);
        Assert.Equal(0,side.Speed);
    }

    [Fact] public void ShaftAxisControlsWhichPortsDeliverTorqueAndWhichStubsAppear() {
        var y = new Yard();
        y.Add(Part.Drive,0,-1);
        var shaft = y.Add(Part.Shaft,0,0,0);
        var front = y.Add(Part.Roller,0,1);
        var side = y.Add(Part.Roller,1,0,1);
        var top = new Station(shaft.Position + Point3.UnitY,Part.Shaft,0);
        y.Line.Add(top);
        y.Line.SetCoupling(top,Coupling.Distributor);
        y.Run(90);
        Assert.True(front.Speed>0);
        Assert.Equal(0,side.Speed);
        Assert.Equal(0,top.Speed);
        List<Pose> poses = [];
        Motion.PoseParts(shaft,y.Line,poses);
        Assert.Equal(2,poses.Count(p => p.Name=="Axle"));
        y.Line.SetCoupling(shaft,Coupling.Distributor);
        y.Run(90);
        Motion.PoseParts(shaft,y.Line,poses);
        Assert.Equal(4,poses.Count(p => p.Name=="Axle"));
        Assert.Equal(6,poses.Count(p => p.Name=="Socket"));
        Assert.Equal(2,poses.Count(p => p.Name=="Blank"));
        Assert.Equal(front.Speed,side.Speed);
        Assert.Equal(front.Speed,top.Speed);
        Assert.True(top.Speed>0);
        y.Line.SetCoupling(shaft,Coupling.Straight);
        y.Line.Rotate(shaft,1);
        y.Run(180);
        Assert.Equal(0,front.Speed);
        Assert.Equal(0,side.Speed);
        Assert.False(shaft.HasPort(2));
    }

    [Theory]
    [InlineData(0,false,.5f)]
    [InlineData(2,false,2f)]
    [InlineData(0,true,2f)]
    [InlineData(2,true,.5f)]
    public void GearingWorksInBothDirectionsAndRetainsTheOutputKeyAcrossSave(int face,bool high,float factor) {
        var y = new Yard();
        var drive = y.Add(Part.Drive,0,-1);
        var shaft = y.Add(Part.Shaft,0,0,face);
        y.Line.SetCoupling(shaft,high ? Coupling.Multiply : Coupling.Reduce);
        var end = y.Add(Part.Shaft,0,1);
        var belt = y.Add(Part.Belt,0,2);
        y.Run(110);
        Assert.True(drive.Speed>0);
        Assert.Equal(drive.Speed*factor,belt.Speed,5);
        for (int tick=0; tick<135; tick++) {
            y.Run(1);
            float key = face == 0 ? shaft.OutputPhase : shaft.Phase;
            Assert.Equal(key,end.Phase,4);
        }
        var root = new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(root,y.Line.Stations);
        var resumed = new Yard();
        foreach (var s in WorkshopState.Read(root)) resumed.Line.Add(s);
        resumed.Run(1);
        y.Run(1);
        Assert.Equal(shaft.Coupling,resumed.Line.At(shaft.Position)!.Coupling);
        Assert.Equal(shaft.OutputPhase,resumed.Line.At(shaft.Position)!.OutputPhase,5);
        Assert.Equal(belt.Speed,resumed.Line.At(belt.Position)!.Speed,5);
    }

    [Fact] public void DisengagedJawLeavesInputLiveAndReconnectsWithoutLosingStock() {
        var y = new Yard();
        var drive = y.Add(Part.Drive,0,-1);
        var shaft = y.Add(Part.Shaft,0,0);
        var belt = y.Add(Part.Belt,0,1);
        var bin = y.Bin(0,2);
        y.Run(90);
        y.Line.SetCoupling(shaft,Coupling.Neutral);
        y.Run(120);
        Assert.True(shaft.Speed>0);
        Assert.Equal(drive.Speed,shaft.Speed);
        Assert.False(shaft.HasPort(0));
        Assert.Equal(0,belt.Speed);
        belt.TryLoad(43,0,true);
        y.Run(100);
        Assert.Equal(0,belt.Travel);
        Assert.Empty(bin);
        y.Line.SetCoupling(shaft,Coupling.Straight);
        y.Run(120);
        Assert.Equal(new[]{43},bin);
    }

    [Fact] public void AReductionCanStartTheSameLoadedLineThatStallsTheOverdrive() {
        var y = new Yard { Motor=false };
        var drive = y.Add(Part.Drive,0,-2);
        var shaft = y.Add(Part.Shaft,0,-1);
        for (int i=0; i<14; i++) y.Add(Part.Belt,0,i);
        y.Line.SetCoupling(shaft,Coupling.Multiply);
        drive.Wind();
        y.Run(50);
        Assert.Equal(Condition.Stalled,drive.State);
        y.Line.SetCoupling(shaft,Coupling.Reduce);
        y.Run(100);
        Assert.True(drive.Speed>.1f);
        Assert.Equal(drive.Speed*.5f,y.Line.At(new Point3(0,5,13))!.Speed,5);
    }

    [Fact] public void InconsistentBypassLocksWithoutStrikesAndRecoversWhenRemoved() {
        var y = new Yard();
        var drive = y.Add(Part.Drive,0,-1);
        var shaft = y.Add(Part.Shaft,0,0);
        y.Line.SetCoupling(shaft,Coupling.Reduce);
        var fork = y.Add(Part.Shaft,0,1);
        y.Line.SetCoupling(fork,Coupling.Distributor);
        var bypass = y.Add(Part.Shaft,1,1);
        y.Line.SetCoupling(bypass,Coupling.Distributor);
        y.Add(Part.Shaft,1,0);
        var corner = y.Add(Part.Shaft,1,-1);
        y.Line.SetCoupling(corner,Coupling.Distributor);
        y.Add(Part.Ram,0,2);
        var die = y.Add(Part.Platen,0,3);
        die.TryLoad(11,0,true);
        y.Run(120);
        Assert.Equal(Condition.GearConflict,drive.State);
        Assert.Equal(0,drive.Speed);
        Assert.Equal(0,y.Impacts);
        y.Line.Remove(bypass.Position);
        y.Run(360);
        Assert.True(drive.Speed>0);
        Assert.Equal(12,die.Value);
        Assert.Equal(2,y.Impacts);
    }

    [Fact] public void TwoIndependentDrivesCanTurnTheJawsOfOneOpenClutchAtDifferentSpeeds() {
        var y = new Yard();
        var input = y.Add(Part.Drive,0,-1);
        input.Ratio = Ratio.Low;
        var shaft = y.Add(Part.Shaft,0,0);
        y.Line.SetCoupling(shaft,Coupling.Reduce);
        y.Line.ToggleClutch(shaft);
        var output = y.Add(Part.Drive,0,1);
        y.Run(180);
        Assert.Equal(input.Speed,shaft.Speed);
        Assert.Equal(output.Speed,shaft.OutputSpeed);
        Assert.True(output.Speed > input.Speed * 1.5f);
        var root = new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(root,y.Line.Stations);
        var restored = new Yard();
        foreach (var part in WorkshopState.Read(root)) restored.Line.Add(part);
        var split = restored.Line.At(shaft.Position)!;
        Assert.Equal(Coupling.Neutral,split.Coupling);
        Assert.Equal(shaft.OutputPhase,split.OutputPhase,6);
        restored.Line.ToggleClutch(split);
        restored.Run(60);
        Assert.Equal(Coupling.Reduce,split.Coupling);
        Assert.Equal(split.Speed*.5f,restored.Line.At(output.Position)!.Speed,5);
    }

    [Fact] public void HeadOnBeltsDoNotPowerEachOtherOrBounceStockBetweenCells() {
        var y = new Yard();
        y.Add(Part.Drive,0,-1);
        var start = y.Add(Part.Belt,0,0);
        var reverse = y.Add(Part.Belt,0,1,2);
        start.TryLoad(42,0);
        y.Run(120);
        Assert.Equal(Condition.Blocked,start.State);
        Assert.Equal(42,start.Value);
        Assert.Equal(0,reverse.Speed);
        Assert.False(reverse.Busy);
        y.Line.Rotate(reverse,0);
        var bin = y.Bin(0,2);
        y.Run(120);
        Assert.Equal(new[]{42},bin);
    }

    [Fact] public void LoadedDownstrokeSlowsTheOtherBranchOfTheSameDrive() {
        var loaded = new Yard();
        var idle = new Yard();
        foreach (Yard y in new[]{loaded,idle}) {
            y.Add(Part.Drive,0,-1);
            var split = y.Add(Part.Shaft,0,0);
            y.Line.SetCoupling(split,Coupling.Distributor);
            y.Add(Part.Belt,1,0,1);
            y.Add(Part.Ram,0,1);
            var die = y.Add(Part.Breaker,0,2);
            die.TryLoad(11,0,true);
            // The other bed has the same stock mass but no forming resistance.
            if (y == idle) die.Rejected = true;
        }
        var head = loaded.Line.At(new(0,5,1))!;
        var branch = loaded.Line.At(new(1,5,0))!;
        var free = idle.Line.At(branch.Position)!;
        for (int i=0; i<120 && loaded.Impacts==0; i++) {
            if (head.Extension < .65f) Assert.Equal(free.Speed,branch.Speed,6);
            loaded.Run(1);
            idle.Run(1);
        }
        Assert.Equal(1,loaded.Impacts);
        Assert.True(free.Speed - branch.Speed > .02f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void RodPicksUpFromEitherEndAndNeverFromItsSide(int port) {
        var y = new Yard { Motor=false };
        var delta = Layout.Steps[port];
        var rod = y.Add(Part.Rod,0,0,port);
        var tail = new Station(rod.Position-delta,Part.Rod,Layout.Opposite(port));
        y.Line.Add(tail);
        int side = port < 4 ? 4 : 0;
        y.PoweredFaces.Add((rod.Position,side));
        y.Run(60);
        Assert.Equal(0,rod.Speed);
        y.PoweredFaces.Add((rod.Position,port));
        for (int i=0;i<80;i++) {
            y.Run(1);
            Assert.InRange(rod.Speed,.001f,1.7f);
            Assert.Equal(rod.Speed,tail.Speed);
            Assert.Equal(rod.Phase,tail.Phase);
        }
        Assert.Equal(1<<port,rod.MotorPorts);
        Assert.Equal(Layout.RodAxis(port),rod.Face);
        Assert.True(rod.EngineDriven);
        var poses = new List<Pose>();
        int ferrules = 0;
        foreach (var part in y.Line.Stations) {
            Motion.PoseParts(part,y.Line,poses);
            ferrules += poses.Count(p => p.Name == "Ferrule");
        }
        Assert.Equal(1,ferrules);
        var root = new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(root,y.Line.Stations);
        var restored = new Yard { Motor=false };
        foreach (var station in WorkshopState.Read(root)) restored.Line.Add(station);
        Assert.Equal(rod.Face,restored.Line.At(rod.Position)!.Face);
        Assert.Equal(rod.Speed,restored.Line.At(rod.Position)!.Speed);
        y.Line.Rotate(tail,side);
        y.Run(60);
        Assert.Equal(0,tail.Speed);
        Assert.True(rod.Speed>0);
        Assert.False(rod.HasPort(Layout.Opposite(port)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void DistributorHasSixPhysicalSocketsOnlyAndExactlyOneCoverPerIdlePort(int face) {
        var y = new Yard { Motor=false };
        Station transfer = y.Add(Part.Shaft,0,0,face);
        List<Pose> poses = [];
        Motion.PoseParts(transfer,y.Line,poses);
        Assert.Contains(poses,p => p.Name=="BearingPair");
        Assert.DoesNotContain(poses,p => p.Name=="Socket");
        y.Line.SetCoupling(transfer,Coupling.Distributor);
        for (int count=0;count<=6;count++) {
            if (count>0) {
                int port = count-1;
                var rod = new Station(transfer.Position+Layout.Steps[port],Part.Rod,port);
                y.Line.Add(rod);
                if (port==0) y.PoweredFaces.Add((rod.Position,port));
            }
            y.Run(30);
            Motion.PoseParts(transfer,y.Line,poses);
            Assert.DoesNotContain(poses,p => p.Name is "BearingPair" or "Jaw");
            Assert.Equal(6,poses.Count(p => p.Name=="Socket"));
            Assert.Equal(6-count,poses.Count(p => p.Name=="Blank"));
            Assert.Equal(count,poses.Count(p => p.Name=="Axle"));
            for (int port=0;port<6;port++) {
                var direction = new Vector3(Layout.Steps[port]);
                bool IsAligned(Pose p) => Vector3.Dot(Vector3.TransformNormal(Vector3.UnitZ,
                    p.Matrix * WorkshopMeshes.Basis(face)),direction) > .999f;
                Assert.Single(poses,p => p.Name=="Socket" && IsAligned(p));
                Assert.Equal(port>=count,poses.Any(p => p.Name=="Blank" && IsAligned(p)));
                if (port>=count) continue;
                var axle = Assert.Single(poses,p => p.Name=="Axle" && IsAligned(p));
                var rod = y.Line.At(transfer.Position+Layout.Steps[port])!;
                Assert.True(rod.Speed>0);
                Assert.Equal(transfer.Speed,rod.Speed);
                var end = Vector3.Transform(Vector3.UnitZ*.5f, axle.Matrix*WorkshopMeshes.Basis(face));
                var expected = Vector3.UnitY*.5f + direction*.5f;
                Assert.True(Vector3.Distance(end,expected)<.0001f);
                var rodPoses = new List<Pose>();
                Motion.PoseParts(rod,y.Line,rodPoses);
                var bar = Assert.Single(rodPoses,p => p.Name=="RodBar");
                var local = Vector3.UnitZ * (rod.Face==port ? -.5f : .5f);
                var rodEnd = direction + Vector3.Transform(local, bar.Matrix*WorkshopMeshes.Basis(rod.Face));
                Assert.True(Vector3.Distance(end,rodEnd)<.0001f);
            }
        }
        y.Line.Remove(transfer.Position-Point3.UnitY);
        y.Run(1);
        Motion.PoseParts(transfer,y.Line,poses);
        Assert.Single(poses,p => p.Name=="Blank");
        Assert.DoesNotContain(poses,p => p.Name=="Axle" &&
            Vector3.TransformNormal(Vector3.UnitZ,p.Matrix).Y < -.999f);
        y.Line.SetCoupling(transfer,Coupling.Straight);
        y.Run(1);
        Motion.PoseParts(transfer,y.Line,poses);
        Assert.DoesNotContain(poses,p => p.Name is "Socket" or "Blank" or "Manifold");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void HorizontalDriveMeetsCentreOfTableBearingWithoutEnteringTheWeb(int face) {
        var y = new Yard();
        var step = Layout.Steps[face];
        var belt = y.Add(Part.Belt,0,0,(face+1)%4);
        var rod = new Station(belt.Position+step,Part.Rod,face);
        y.Line.Add(rod);
        y.PoweredFaces.Add((rod.Position,face));
        y.Run(30);
        Assert.True(belt.Speed>0);
        List<Pose> poses = [];
        Motion.PoseParts(belt,y.Line,poses);
        Assert.Single(poses,p => p.Name=="TableBearing");
        Assert.DoesNotContain(poses,p => p.Name=="Axle");
        var journal = Assert.Single(poses,p => p.Name=="TableStub");
        var end = Vector3.Transform(Vector3.UnitZ*.5f,journal.Matrix*WorkshopMeshes.Basis(belt.Face));
        Assert.True(Vector3.Distance(end,Vector3.UnitY*.5f+new Vector3(step)*.5f)<.0001f);
        y.Line.Remove(rod.Position);
        y.Run(1);
        Motion.PoseParts(belt,y.Line,poses);
        Assert.DoesNotContain(poses,p => p.Name is "TableBearing" or "TableStub");
    }

    [Fact] public void FlywheelStoresWorkButDoesNotGeneratePower() {
        var light = new Yard { Motor=false };
        var heavy = new Yard { Motor=false };
        foreach (Yard y in new[]{light,heavy}) {
            y.Add(Part.Rod,0,0);
            y.Add(y == heavy ? Part.Flywheel : Part.Rod,0,1);
            y.Add(Part.Belt,0,2);
            y.PoweredFaces.Add((new(0,5,0),2));
            y.Run(10);
        }
        Station a = light.Line.At(new(0,5,0))!, b = heavy.Line.At(new(0,5,0))!;
        Assert.True(a.Speed > b.Speed);
        foreach (Yard y in new[]{light,heavy}) {
            y.Run(240);
            y.PoweredFaces.Clear();
            y.Run(48);
        }
        Assert.Equal(0,a.Speed);
        Assert.True(b.Speed>0);
        Assert.Equal(Condition.Coasting,b.State);
        Assert.False(b.EngineDriven);
        heavy.Run(500);
        Assert.Equal(0,b.Speed);
    }

    [Fact] public void OutletRequiresEngineAndMinimumSpeedAndDisconnectsWithTheInput() {
        var y = new Yard { Motor=false };
        var drive = y.Add(Part.Drive,0,-1);
        var shaft = y.Add(Part.Shaft,0,0);
        var rod = y.Add(Part.Rod,0,1);
        var outlet = y.Add(Part.Outlet,0,2);
        drive.Wind();
        y.Run(100);
        Assert.True(rod.Speed>0);
        Assert.False(outlet.Delivering);
        Assert.Equal(Condition.NeedEngine,outlet.State);
        y.Motor = true;
        y.Run(100);
        Assert.True(outlet.Delivering);
        Assert.InRange(rod.LoadFraction,.01f,1f);
        y.Line.SetCoupling(shaft,Coupling.Reduce);
        drive.Ratio = Ratio.Low;
        y.Run(150);
        Assert.Equal(Condition.UnderSpeed,outlet.State);
        Assert.False(outlet.Delivering);
        drive.Ratio = Ratio.Direct;
        y.Run(100);
        Assert.True(outlet.Delivering);
        y.Line.Remove(rod.Position);
        y.Run(1);
        Assert.False(outlet.Delivering);
        y.Line.Rotate(outlet,1);
        Assert.False(y.Outlets.ContainsKey((outlet.Position,0)));
        Assert.Same(outlet,y.Outlets[(outlet.Position,1)]);
        y.Line.Remove(outlet.Position);
        Assert.Empty(y.Outlets);
    }

    [Fact] public void PairedInputsOnOneEngineDoNotDuplicateItsTorque() {
        var y = new Yard { Motor=false };
        var one = y.Add(Part.Rod,0,1);
        y.Add(Part.Rod,1,0,1);
        foreach (Point3 p in new Point3[]{new(0,5,2),new(2,5,2),new(2,5,0)}) {
            var box = y.Add(Part.Shaft,p.X,p.Z);
            y.Line.SetCoupling(box,Coupling.Distributor);
        }
        y.Add(Part.Rod,1,2,1);
        y.Add(Part.Rod,2,1);
        y.PoweredFaces.Add((one.Position,2));
        y.Run(150);
        float speed = one.Speed;
        y.PoweredFaces.Add((new(1,5,0),3));
        y.Run(150);
        Assert.Equal(speed,one.Speed,4);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void ABaseLandsOnThePickedSurfaceAndTurnsInItsPlane(int up) {
        var normal = new Vector3(Layout.Steps[up]);
        var centre = Vector3.UnitY*.5f;
        int cases = 0;
        foreach (Part kind in new[] { Part.Drive,Part.Shaft,Part.Flywheel,Part.Outlet }) {
            foreach (var pose in Mounting.All(kind).Where(p=>p.Up==up)) {
                var front = new Vector3(Layout.Steps[pose.Front]);
                int value = WorkshopBlock.Placement(kind,up,front-normal,0,false);
                Assert.Equal(kind,WorkshopBlock.Kind(value));
                Assert.Equal(pose,WorkshopBlock.Frame(value));
                Assert.Equal(0,Vector3.Dot(front,normal));
                Assert.Equal(centre-normal*.5f,Vector3.Transform(Vector3.Zero,pose.Basis));
                Assert.Equal(centre,Vector3.Transform(centre,pose.Basis));
                Assert.Equal(front,Vector3.TransformNormal(Vector3.UnitZ,pose.Basis));
                Assert.Equal(Vector3.Cross(normal,front),Vector3.TransformNormal(Vector3.UnitX,pose.Basis));
                Assert.Equal(pose,pose.Next.Next.Next.Next);
                Assert.NotEqual(pose,pose.Next);
                Assert.Equal(up,pose.Next.Up);
                Assert.Equal(4,pose.LocalPort(up));
                Assert.Equal(0,pose.LocalPort(pose.Front));
                if (up==4) Assert.Equal(((int)kind<<2)|pose.Front,Game.Terrain.ExtractData(value));
                int forced = WorkshopBlock.Placement(kind,up,front,WorkshopBlock.Make(Part.Rod),true);
                Assert.Equal(pose,WorkshopBlock.Frame(forced));
                int extension = WorkshopBlock.Placement(kind,pose.Front,normal,value,false);
                Assert.Equal(pose,WorkshopBlock.Frame(extension));
                cases++;
            }
        }
        Assert.Equal(16,cases);
    }

    [Fact] public void OldBlockValuesAndIdleMountsRoundTripWithoutChangingKinds() {
        foreach (var kind in Enum.GetValues<Part>()) {
            int original=(int)kind;
            int data=original switch { <16 => original*4, <31 => 512+(original-16)*4, <47 => 448+(original-31)*4, _ => 960+(original-47)*4 };
            Assert.Equal(data,Game.Terrain.ExtractData(WorkshopBlock.Make(kind)));
            foreach (var frame in Mounting.All(kind)) {
                int value = WorkshopBlock.Make(kind,frame);
                Assert.Equal(kind,WorkshopBlock.Kind(value));
                Assert.Equal(frame,WorkshopBlock.Frame(value));
            }
        }
        int rod = WorkshopBlock.Make(Part.Rod,4);
        Assert.Equal(38,Game.Terrain.ExtractData(rod));
        var up = WorkshopBlock.Frame(WorkshopBlock.Placement(Part.Shaft,4,Vector3.UnitX,rod,false,1));
        Assert.Equal(1,up.Up);
        Assert.Equal(4,up.Front);
    }

    [Theory]
    [InlineData(0,4)]
    [InlineData(1,5)]
    [InlineData(2,4)]
    [InlineData(3,5)]
    [InlineData(5,1)]
    [InlineData(4,2)]
    public void WallGearboxTransfersRealLoadAndRestoresItsMountAndOutput(int normal,int face) {
        var y = new Yard { Motor=false };
        var delta = Layout.Steps[face];
        var origin = new Point3(5,5,5);
        Station Put(Part kind,int at) {
            var s=new Station(origin+delta*at,kind,face,normal);
            y.Line.Add(s);
            return s;
        }
        var input=Put(Part.Rod,-1);
        var gear=Put(Part.Shaft,0);
        var flywheel=Put(Part.Flywheel,1);
        var output=Put(Part.Outlet,2);
        y.PoweredFaces.Add((input.Position,Layout.Opposite(face)));
        y.Line.SetCoupling(gear,Coupling.Reduce);
        y.Run(480);
        Assert.True(input.Speed>1);
        Assert.Equal(input.Speed*.5f,flywheel.Speed,4);
        Assert.Equal(flywheel.Speed,output.Speed);
        Assert.True(output.Delivering);
        Assert.True(y.Outlets.ContainsKey((output.Position,face)));
        var root = new TemplatesDatabase.ValuesDictionary();
        WorkshopState.Write(root,y.Line.Stations);
        var loaded = new Yard { Motor=false };
        foreach (var s in WorkshopState.Read(root)) {
            Assert.Equal(y.Line.At(s.Position)!.Frame,s.Frame);
            loaded.Line.Add(s);
        }
        loaded.PoweredFaces.UnionWith(y.PoweredFaces);
        loaded.Run(1);
        Assert.True(loaded.Line.At(output.Position)!.Delivering);
        y.Line.ToggleClutch(gear);
        y.Run(1);
        Assert.True(gear.Speed>0);
        Assert.False(output.Delivering);
        Assert.Equal(flywheel.Speed,gear.FreeSpeed);
        Assert.False(gear.HasPort(face));
        Assert.True(gear.HasFitting(face));
        Assert.True(flywheel.HasFitting(Layout.Opposite(face)));
        List<Pose> disconnected = [];
        Motion.PoseParts(gear,y.Line,disconnected);
        Assert.Equal(2,disconnected.Count(p=>p.Name=="Axle"));
        y.Line.ToggleClutch(gear);
        y.Run(250);
        Assert.True(output.Delivering);
        var turned = output.Frame.Next;
        y.Line.Rotate(output,turned.Front,turned.Up);
        y.Run(1);
        Assert.False(output.Delivering);
        Assert.False(y.Outlets.ContainsKey((output.Position,face)));
        Assert.True(y.Outlets.ContainsKey((output.Position,turned.Front)));
    }

    [Fact] public void SixWaySocketsStayOnWorldAxesWithEveryMountAndRoll() {
        foreach (var frame in Mounting.All(Part.Shaft)) {
            var y = new Yard { Motor=false };
            var box = new Station(default,Part.Shaft,frame.Front,frame.Up);
            y.Line.Add(box);
            y.Line.SetCoupling(box,Coupling.Distributor);
            for (int port=0;port<6;port++) y.Line.Add(new Station(Layout.Steps[port],Part.Rod,port));
            y.Run(1);
            List<Pose> poses = [];
            Motion.PoseParts(box,y.Line,poses);
            Assert.DoesNotContain(poses,p=>p.Name=="Blank");
            foreach (var delta in Layout.Steps) {
                var target = (Vector3.UnitY+new Vector3(delta))*.5f;
                foreach (string name in new[]{"Socket","Axle"})
                    Assert.Single(poses,p=>p.Name==name &&
                        Vector3.Distance(Vector3.Transform(Vector3.UnitZ*.5f,p.Matrix*frame.Basis),target)<.0001f);
            }
        }
    }

    [Fact] public void OpenCouplingKeepsTheOppositeSocketUncappedUntilRemoved() {
        var y = new Yard();
        var box = y.Add(Part.Shaft,0,0);
        var clutch = y.Add(Part.Shaft,1,0,3);
        y.Line.SetCoupling(box,Coupling.Distributor);
        y.Line.ToggleClutch(clutch);
        y.Run(1);
        List<Pose> parts = [];
        Motion.PoseParts(box,y.Line,parts);
        Assert.False(box.HasPort(1));
        Assert.Equal(5,parts.Count(p=>p.Name=="Blank"));
        y.Line.Remove(clutch.Position);
        y.Run(1);
        Motion.PoseParts(box,y.Line,parts);
        Assert.Equal(6,parts.Count(p=>p.Name=="Blank"));
    }
}
