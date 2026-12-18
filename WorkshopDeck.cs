using Engine;
using Game;
using GameEntitySystem;

namespace OpenWorkshop;

// Present the one real workpiece to the host inventory API. No second stack is stored in the UI.
internal sealed class WorkshopDeck(WorkshopControls controls) : IInventory {
    Station Station => controls.Station;
    public Project Project => controls.Inventory.Project;
    public int SlotsCount => 1;
    public int VisibleSlotsCount { get => 1; set { } }
    public int ActiveSlotIndex { get => -1; set { } }

    public int GetSlotValue(int slot) => slot == 0 && controls.IsLive ? Station.Value : 0;
    public int GetSlotCount(int slot) => slot == 0 && controls.IsLive ? Station.Count : 0;

    // Zero while occupied also prevents the host's swap fallback from replacing moving stock.
    public int GetSlotCapacity(int slot, int value) =>
        slot == 0 && controls.IsLive && Station.Kind.IsTable() && !Station.Busy && value != 0 &&
        !WorkshopControls.IsScrewdriver(value) ? 1 : 0;

    public void AddSlotItems(int slot, int value, int count) {
        if (count == 0) return;
        if (count != 1 || GetSlotCapacity(slot, value) == 0 || !Station.TryLoad(value, Station.Face, true))
            throw new InvalidOperationException("The workpiece does not fit on this deck.");
    }

    public int RemoveSlotItems(int slot, int count) {
        int removed = Math.Min(count, GetSlotCount(slot));
        if (removed <= 0) return 0;
        Station.Count -= removed;
        if (Station.Count == 0) Station.Clear();
        return removed;
    }

    public int GetSlotProcessCapacity(int slot, int value) => 0;
    public void ProcessSlotItems(int slot, int value, int count, int processCount, out int processedValue, out int processedCount) {
        processedValue = value;
        processedCount = processCount;
    }
    // Block removal and chunk lifetime are owned by SubsystemWorkshopBlockBehavior.
    public void DropAllItems(Vector3 position) { }
}
