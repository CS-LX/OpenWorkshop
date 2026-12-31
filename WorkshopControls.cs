using Game;
using SCIENEW;

namespace OpenWorkshop;

internal enum Operation {
    Wind, Cut, Connect, Direct, Low, High, Straight, Reduce, Multiply, Distributor, Disengage, Engage,
    Pass, Jam, Pull, Slack, Flip, SetFilter, ClearFilter, Load, Take, Turn
}
internal enum Interaction { PassThrough, Panel, Feed, Collect, Sample }
internal enum ActionResult { Done, Unavailable, Full, NeedTool, NeedSample }

/// <summary>One player's live connection to a specific station. Never retain a slot or a replacement block.</summary>
internal sealed class WorkshopControls(WorkshopLine line, Station station, IInventory inventory, Action<bool> turn) {
    public Station Station => station;
    public IInventory Inventory => inventory;
    public bool IsLive => ReferenceEquals(line.At(station.Position), station);
    public int Held {
        get {
            int slot = inventory.ActiveSlotIndex;
            return (uint)slot < inventory.SlotsCount && inventory.GetSlotCount(slot) > 0 ? inventory.GetSlotValue(slot) : 0;
        }
    }

    public static bool IsScrewdriver(int value) =>
        Terrain.ExtractContents(value) == BaseItemBlock.Index && ItemsBlockManager.GetItem(value) is ScrewDriversItem;

    // The entire top is a touch target. Sides stay available for construction and settings.
    public Interaction Intent(int face) {
        int held = Held;
        int contents = Terrain.ExtractContents(held);
        if (contents == WorkshopBlock.Index || IsScrewdriver(held)) return Interaction.PassThrough;
        if (face == 4 && station.Kind.IsTable()) {
            if (held == 0) return station.Busy ? Interaction.Collect : Interaction.Panel;
            if (station.Kind == Part.Junction) return Interaction.Sample;
            return station.Busy ? Interaction.Panel : Interaction.Feed;
        }
        return held != 0 && BlocksManager.Blocks[contents].IsPlaceable_(held)
            ? Interaction.PassThrough : Interaction.Panel;
    }

    public ActionResult SetSample(int value) {
        if (!IsLive || station.Kind != Part.Junction) return ActionResult.Unavailable;
        if (value == 0) return ActionResult.NeedSample;
        station.Sample = value;
        return ActionResult.Done;
    }

    public int Tool {
        get {
            if (station.Kind == Part.Cable) return 0;
            if (IsScrewdriver(Held)) return Held;
            // Creative catalog entries outside the hotbar are not carried tools.
            int count = inventory is ComponentCreativeInventory ? inventory.VisibleSlotsCount : inventory.SlotsCount;
            for (int i = 0; i < count; i++) {
                int value = inventory.GetSlotValue(i);
                if (IsScrewdriver(value) && inventory.GetSlotCount(i) > 0) return value;
            }
            return 0;
        }
    }

    public Coupling SelectedGear => station.ManualCoupling == Coupling.Neutral ? station.ResumeCoupling : station.ManualCoupling;
    public int SampleSource => Held != 0 ? Held : station.Value;
    public bool Selected(Operation op) => op switch {
        Operation.Direct => station.Ratio == Ratio.Direct,
        Operation.Low => station.Ratio == Ratio.Low,
        Operation.High => station.Ratio == Ratio.High,
        Operation.Straight => SelectedGear == Coupling.Straight,
        Operation.Reduce => SelectedGear == Coupling.Reduce,
        Operation.Multiply => SelectedGear == Coupling.Multiply,
        Operation.Distributor => SelectedGear == Coupling.Distributor,
        Operation.Jam or Operation.Slack => station.Reversed,
        Operation.Pass or Operation.Pull => !station.Reversed,
        _ => false
    };

    // A moving line can change between pointer down and pointer up. Reject stale item actions.
    public ActionResult Apply(Operation op, int expectedItem = 0) {
        if (!IsLive) return ActionResult.Unavailable;
        Part kind = station.Kind;
        switch (op) {
            case Operation.Turn when kind != Part.Cable:
                int tool = Tool;
                if (tool == 0) return ActionResult.NeedTool;
                turn(((ScrewDriversItem)ItemsBlockManager.GetItem(tool)).m_reverse);
                break;
            case Operation.Wind when kind == Part.Drive:
                if (station.Disengaged || station.Winding >= 18) return ActionResult.Unavailable;
                station.Wind();
                break;
            case Operation.Cut or Operation.Connect when kind == Part.Drive:
                station.Disengaged = op == Operation.Cut;
                break;
            case Operation.Direct or Operation.Low or Operation.High when kind == Part.Drive:
                station.Ratio = op switch { Operation.Low => Ratio.Low, Operation.High => Ratio.High, _ => Ratio.Direct };
                break;
            case Operation.Disengage or Operation.Engage when kind == Part.Shaft:
                // Another player may already have applied this command in their own panel.
                if ((station.ManualCoupling == Coupling.Neutral) != (op == Operation.Disengage))
                    line.ToggleClutch(station);
                break;
            case Operation.Straight or Operation.Reduce or Operation.Multiply or Operation.Distributor when kind == Part.Shaft:
                Coupling gear = op switch {
                    Operation.Reduce => Coupling.Reduce, Operation.Multiply => Coupling.Multiply,
                    Operation.Distributor => Coupling.Distributor, _ => Coupling.Straight
                };
                // Selecting a gear must never silently re-engage a manually opened clutch.
                if (station.ManualCoupling == Coupling.Neutral) {
                    station.ResumeCoupling = gear;
                    line.Refresh();
                } else line.SetCoupling(station, gear);
                break;
            case Operation.Pass or Operation.Jam when kind == Part.Probe:
                if (station.Reversed != (op == Operation.Jam)) station.Dwell = 0;
                station.Reversed = op == Operation.Jam;
                break;
            case Operation.Pull or Operation.Slack when kind is Part.Fork or Part.Stop:
                station.Reversed = op == Operation.Slack;
                break;
            case Operation.Flip when kind == Part.Junction:
                station.Mirrored = !station.Mirrored;
                line.Refresh();
                break;
            case Operation.SetFilter when kind == Part.Junction:
                if (station.Sample != 0) return ActionResult.Unavailable;
                if (expectedItem == 0 || SampleSource != expectedItem) return ActionResult.NeedSample;
                return SetSample(expectedItem);
            case Operation.ClearFilter when kind == Part.Junction:
                if (station.Sample != expectedItem) return ActionResult.Unavailable;
                station.Sample = 0;
                break;
            case Operation.Load when kind.IsTable():
                if (!station.CanLoad || expectedItem == 0 || expectedItem != Held || IsScrewdriver(expectedItem))
                    return ActionResult.Unavailable;
                // The host also handles creative items that cannot be duplicated.
                if (inventory.RemoveSlotItems(inventory.ActiveSlotIndex, 1) != 1)
                    return ActionResult.Unavailable;
                station.TryLoad(expectedItem, station.Face, true);
                break;
            case Operation.Take when kind.IsTable():
                if (!station.Busy || expectedItem != station.Value) return ActionResult.Unavailable;
                station.Count = ComponentInventoryBase.AcquireItems(inventory, station.Value, station.Count);
                if (station.Count != 0) return ActionResult.Full;
                station.Clear();
                break;
            default:
                return ActionResult.Unavailable;
        }
        return ActionResult.Done;
    }
}
