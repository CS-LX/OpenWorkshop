using Engine;
using Game;
using TemplatesDatabase;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed partial class WorkshopTests {
    sealed class TestBag : ComponentInventory {
        public TestBag(int value = 0, int count = 0) => m_slots.Add(new Slot { Value = value, Count = count });
        public override int GetSlotCapacity(int slotIndex, int value) => 2;
    }

    [Fact]
    public void ToolTurnsInMountingPlaneAndPreservesPartAndLight() {
        var block = new WorkshopBlock();
        foreach (Part kind in Enum.GetValues<Part>()) {
            int period = kind == Part.Cable ? 1 : kind.IsBar() ? 3 : 4;
            for (int i = 0; i < (kind.HasBase() ? Mounting.Count : 1); i++) {
                int start = Terrain.ReplaceLight(WorkshopBlock.Make(kind, new Mounting(i)), 11);
                int current = start;
                HashSet<int> values = [];
                for (int step = 0; step < period; step++) {
                    Assert.True(values.Add(current));
                    int next = block.GetNextDirection(current);
                    Assert.Equal(current, block.GetNextDirection(next, reverse: true));
                    Assert.Equal(kind, WorkshopBlock.Kind(next));
                    Assert.Equal(11, Terrain.ExtractLight(next));
                    if (kind.HasBase()) Assert.Equal(WorkshopBlock.Frame(start).Up, WorkshopBlock.Frame(next).Up);
                    current = next;
                }
                Assert.Equal(start, current);
            }
        }
    }

    [Fact]
    public void HandDriveSeparatesWindingSpeedAndPower() {
        Yard yard = new() { Motor = false };
        var s = yard.Add(Part.Drive, 0, 0);
        var controls = new WorkshopControls(yard.Line, s, new TestBag(), _ => Assert.Fail("No tool"));
        Assert.Equal(ActionResult.NeedTool, controls.Apply(Operation.Turn));
        Assert.Equal(0, s.Winding);
        Assert.Equal(ActionResult.Done, controls.Apply(Operation.Wind));
        Assert.Equal(6, s.Winding);
        controls.Apply(Operation.Low);
        controls.Apply(Operation.Cut);
        Assert.Equal(ActionResult.Unavailable, controls.Apply(Operation.Wind));
        Assert.True(s.Disengaged);
        Assert.Equal(Ratio.Low, s.Ratio);
        Assert.Equal(6, s.Winding);
        controls.Apply(Operation.Connect);
        for (int i = 0; i < 4; i++) controls.Apply(Operation.Wind);
        Assert.Equal(18, s.Winding);
    }

    [Fact]
    public void SelectingGearWhileOpenIsAPresetAcrossSave() {
        Yard yard = new();
        var s = yard.Add(Part.Shaft, 0, 0);
        var controls = new WorkshopControls(yard.Line, s, new TestBag(), _ => { });
        controls.Apply(Operation.Disengage);
        var secondPlayer = new WorkshopControls(yard.Line, s, new TestBag(), _ => { });
        secondPlayer.Apply(Operation.Disengage);
        controls.Apply(Operation.Multiply);
        Assert.True(controls.Selected(Operation.Multiply));
        Assert.Equal(Coupling.Neutral, s.ManualCoupling);
        var data = new ValuesDictionary();
        WorkshopState.Write(data, yard.Line.Stations);
        var saved = WorkshopState.Read(data).Single();
        Yard restored = new();
        restored.Line.Add(saved);
        Assert.Equal(Coupling.Neutral, saved.ManualCoupling);
        new WorkshopControls(restored.Line, saved, new TestBag(), _ => { }).Apply(Operation.Engage);
        Assert.Equal(Coupling.Multiply, saved.Coupling);
    }

    [Fact]
    public void SamplingAndFlipAreIndependentAndLeaveStockAlone() {
        Yard yard = new();
        var s = yard.Add(Part.Junction, 0, 0);
        var bag = new TestBag(15, 2);
        var controls = new WorkshopControls(yard.Line, s, bag, _ => { });
        Assert.Equal(ActionResult.NeedSample, controls.Apply(Operation.SetFilter, 21));
        Assert.Equal(ActionResult.Done, controls.Apply(Operation.SetFilter, 15));
        controls.Apply(Operation.Flip);
        Assert.True(s.Mirrored);
        Assert.Equal(15, s.Sample);
        Assert.Equal(2, bag.GetSlotCount(0));
        Assert.False(s.Busy);
        controls.Apply(Operation.ClearFilter, 15);
        Assert.Equal(0, s.Sample);
        bag.RemoveSlotItems(0, 2);
        s.TryLoad(21, 1);
        controls.Apply(Operation.SetFilter, 21);
        Assert.Equal(21, s.Sample);
        Assert.Equal(1, s.Count);
    }

    [Fact]
    public void FullOrPartiallyFullBagLeavesRemainderOnTable() {
        Yard yard = new();
        var s = yard.Add(Part.Breaker, 0, 0);
        var bag = new TestBag(15, 1);
        var controls = new WorkshopControls(yard.Line, s, bag, _ => { });
        Assert.Equal(ActionResult.Unavailable, controls.Apply(Operation.Load, 21));
        Assert.Equal(ActionResult.Done, controls.Apply(Operation.Load, 15));
        Assert.Equal(0, bag.GetSlotCount(0));
        s.Count = 2;
        bag.AddSlotItems(0, 15, 1);
        Assert.Equal(ActionResult.Unavailable, controls.Apply(Operation.Take, 21));
        Assert.Equal(ActionResult.Full, controls.Apply(Operation.Take, 15));
        Assert.Equal(ActionResult.Full, controls.Apply(Operation.Take, 15));
        Assert.Equal(2, bag.GetSlotCount(0));
        Assert.Equal(1, s.Count);
        bag.RemoveSlotItems(0, 1);
        Assert.Equal(ActionResult.Done, controls.Apply(Operation.Take, 15));
        Assert.False(s.Busy);
        Assert.Equal(2, bag.GetSlotCount(0));
    }

    [Fact]
    public void OpenPanelCannotActOnAReplacementAtSamePosition() {
        Yard yard = new();
        var s = yard.Add(Part.Roller, 0, 0);
        var bag = new TestBag(15, 1);
        var controls = new WorkshopControls(yard.Line, s, bag, _ => Assert.Fail("No turn after removal"));
        yard.Line.Remove(s.Position);
        var replacement = yard.Add(Part.Roller, 0, 0);
        Assert.False(controls.IsLive);
        Assert.Equal(ActionResult.Unavailable, controls.Apply(Operation.Load, 15));
        Assert.Equal(ActionResult.Unavailable, controls.Apply(Operation.Turn));
        Assert.False(s.Busy || replacement.Busy);
        Assert.Equal(1, bag.GetSlotCount(0));
    }
}
