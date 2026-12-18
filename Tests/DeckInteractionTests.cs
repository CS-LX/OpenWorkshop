using Xunit;

namespace OpenWorkshop.Tests;

public sealed partial class WorkshopTests {
    [Fact]
    public void EachTableAcceptsOneItemWithoutSwappingExistingStock() {
        foreach (var kind in Enum.GetValues<Part>()) {
            Yard yard = new();
            var s = yard.Add(kind, 0, 0);
            var bag = new TestBag(15, 2);
            var controls = new WorkshopControls(yard.Line, s, bag, _ => { });
            var deck = new WorkshopDeck(controls);
            Assert.Equal(0, deck.GetSlotCapacity(1, 15));
            Assert.Equal(0, deck.GetSlotCapacity(0, 0));
            if (!kind.IsTable()) {
                Assert.Equal(0, deck.GetSlotCapacity(0, 15));
                continue;
            }
            Assert.Equal(kind == Part.Junction ? Interaction.Sample : Interaction.Feed, controls.Intent(4));
            Assert.Equal(1, deck.GetSlotCapacity(0, 15));
            deck.AddSlotItems(0, 15, bag.RemoveSlotItems(0, 1));
            Assert.Equal(1, bag.GetSlotCount(0));
            Assert.Equal(15, s.Value);
            Assert.Equal(0, deck.GetSlotCapacity(0, 15));
            Assert.Equal(0, deck.GetSlotCapacity(0, 21));
            Assert.Equal(kind == Part.Junction ? Interaction.Sample : Interaction.Panel, controls.Intent(4));
            Assert.Equal(1, deck.RemoveSlotItems(0, 99));
            Assert.Equal(0, deck.RemoveSlotItems(0, 1));
            Assert.False(s.Busy);
        }
    }

    [Fact]
    public void EmptyHandCollectsFromTopAndOpensFromSide() {
        Yard yard = new();
        var s = yard.Add(Part.Breaker, 0, 0);
        var bag = new TestBag();
        var controls = new WorkshopControls(yard.Line, s, bag, _ => { });
        var deck = new WorkshopDeck(controls);
        Assert.Equal(Interaction.Panel, controls.Intent(4));
        s.TryLoad(15, 0);
        s.Count = 2;
        Assert.Equal(Interaction.Panel, controls.Intent(0));
        Assert.Equal(Interaction.Collect, controls.Intent(4));
        Assert.Equal(1, deck.RemoveSlotItems(0, 1));
        Assert.Equal(1, s.Count);
        Assert.Equal(15, deck.GetSlotValue(0));
        Assert.Equal(ActionResult.Done, controls.Apply(Operation.Take, 15));
        Assert.Equal(1, bag.GetSlotCount(0));
        Assert.Equal(0, deck.GetSlotCount(0));
        // This bag has a single slot. Collecting into the active slot puts the item in hand.
        Assert.Equal(15, controls.Held);
        Assert.Equal(Interaction.Feed, controls.Intent(4));
        Assert.Equal(ActionResult.Done, controls.Apply(Operation.Load, controls.Held));
        Assert.Equal(0, bag.GetSlotCount(0));
        Assert.Equal(1, s.Count);
    }

    [Fact]
    public void ChangingSampleDoesNotMoveStockOrChangeDirection() {
        Yard yard = new();
        var s = yard.Add(Part.Junction, 0, 0);
        var bag = new TestBag(15, 2);
        var controls = new WorkshopControls(yard.Line, s, bag, _ => { });
        s.TryLoad(21, 1);
        s.Mirrored = true;
        Assert.Equal(ActionResult.Done, controls.SetSample(s.Value));
        Assert.Equal(ActionResult.Done, controls.SetSample(controls.Held));
        Assert.Equal(ActionResult.NeedSample, controls.SetSample(0));
        Assert.Equal(ActionResult.Unavailable, controls.Apply(Operation.ClearFilter, 21));
        Assert.Equal(15, s.Sample);
        Assert.True(s.Mirrored);
        Assert.Equal(21, s.Value);
        Assert.Equal(1, s.Count);
        Assert.Equal(2, bag.GetSlotCount(0));
    }

    [Fact]
    public void ReplacingWorkpieceOrStationInvalidatesOldSelection() {
        Yard yard = new();
        var s = yard.Add(Part.Junction, 0, 0);
        var controls = new WorkshopControls(yard.Line, s, new TestBag(), _ => { });
        var deck = new WorkshopDeck(controls);
        s.TryLoad(15, 1);
        uint revision = s.StockRevision;
        Assert.False(s.TryLoad(21, 0));
        Assert.Equal(revision, s.StockRevision);
        s.Clear();
        s.TryLoad(15, 1);
        Assert.NotEqual(revision, s.StockRevision);
        yard.Line.Remove(s.Position);
        var next = yard.Add(Part.Junction, 0, 0);
        next.TryLoad(15, 1);
        Assert.Equal(0, deck.GetSlotValue(0));
        Assert.Equal(0, deck.GetSlotCount(0));
        Assert.Equal(0, deck.RemoveSlotItems(0, 1));
        Assert.Equal(0, deck.GetSlotCapacity(0, 15));
        Assert.Equal(ActionResult.Unavailable, controls.SetSample(21));
        Assert.Equal(0, next.Sample);
        Assert.Equal(1, next.Count);
    }
}
