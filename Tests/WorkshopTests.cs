using Engine;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed class WorkshopTests {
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
        public bool HasMechanicalPower(Point3 pos) => Motor;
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
        Assert.Equal(44, Assert.Single(yard.Line.Stations.Where(s => s.Busy)).Value);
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
}
