using Engine;
using static OpenWorkshop.WorkshopButton;
using Game;
using static OpenWorkshop.WorkshopSymbol;

namespace OpenWorkshop;

// One local host keeps drag previews above the panel, including split-screen and VR player GUIs.
internal sealed class WorkshopDragHost(WorkshopControls controls, WorkshopDeck deck, ComponentGui gui, Action checkSplit) : DragHostWidget {
    InventoryDragData? m_source;
    LabelWidget? m_caption;
    int m_item;
    uint m_revision;

    public override void UpdateDragPosition() {
        base.UpdateDragPosition();
        // The native quickbar is a sibling of the modal panel. Allow drops there too.
        if (Input.Drag is { } p) {
            var view = gui.m_componentPlayer.GuiWidget.GlobalBounds;
            m_dragPosition = Vector2.Max(view.Min, Vector2.Min(p, view.Max - Vector2.One));
        }
        if (m_dragData is not InventoryDragData source || source == m_source) return;
        m_source = source;
        m_item = source.Inventory.GetSlotValue(source.SlotIndex);
        m_revision = controls.Station.StockRevision;

        // Keep the host drag data, icon and stack count. A 160-unit drag preview would
        // hide both sockets and cut off its quantity against the left edge of a phone.
        m_caption = null;
        if (m_dragWidget is not CanvasWidget ghost ||
            ghost.Children.Find<BlockIconWidget>("InventoryDragWidget.Icon", false) is not { } icon ||
            ghost.Children.Find<LabelWidget>("InventoryDragWidget.Name", false) is not { } name ||
            ghost.Children.Find<LabelWidget>("InventoryDragWidget.Count", false) is not { } count) return;
        ghost.Size = new(300, 144);
        icon.Size = new(78);
        icon.HorizontalAlignment = icon.VerticalAlignment = WidgetAlignment.Center;
        name.Text = count.IsVisible ? $" {name.Text} ×{count.Text} " : $" {name.Text} ";
        name.BackgroundColor = WorkshopSkin.Ink;
        name.Color = WorkshopSkin.Paper;
        name.DropShadow = false;
        name.MaxLines = 1;
        name.Ellipsis = true;
        count.IsVisible = false;
        m_caption = name;
    }

    public override void ArrangeOverride() {
        base.ArrangeOverride();
        if (m_dragWidget == null || m_caption == null) return;
        var pointer = ScreenToWidget(m_dragPosition);
        var size = m_caption.ParentDesiredSize;
        var bounds = gui.m_componentPlayer.GuiWidget.GlobalBounds;
        var min = ScreenToWidget(bounds.Min);
        var max = ScreenToWidget(bounds.Max);
        float x = Math.Clamp(pointer.X - size.X / 2, min.X + 4, Math.Max(min.X + 4, max.X - size.X - 4));
        float y = pointer.Y >= min.Y + 44 + size.Y ? pointer.Y - 40 - size.Y : pointer.Y + 40;
        m_caption.Arrange(new Vector2(x, y) - pointer + m_dragWidget.ActualSize / 2, size);
    }

    public override void Update() {
        // This overlay updates before both sets of slots. Cancel stale long-press splits
        // before a tap on a bag slot can take a newly arrived piece.
        checkSplit();
        if (!IsDragInProgress) return;
        if (!controls.IsLive || gui.m_modalPanelAnimationData?.OldWidget == ParentWidget ||
            Input.Cancel || Input.Back || gui.m_componentPlayer.ComponentInput.PlayerInput.ToggleInventory ||
            m_source == null ||
            m_source.Inventory.GetSlotValue(m_source.SlotIndex) != m_item ||
            m_source.Inventory == deck && controls.Station.StockRevision != m_revision) {
            EndDrag();
            return;
        }
        if (!Input.Drag.HasValue && HitTestGlobal(m_dragPosition, w => w is IDragTargetWidget)
            is not (InventorySlotWidget or WorkshopSample)) {
            EndDrag();
            return;
        }
        base.Update();
    }
}

// The native widget owns transfers and overlays. Only this instance gets a flat enamel well.
internal sealed class WorkshopSlot : CanvasWidget {
    public readonly InventorySlotWidget Slot;
    readonly RectangleWidget m_selection;
    readonly RectangleWidget m_empty;
    readonly bool m_table;

    public WorkshopSlot(IInventory inventory, int index, WorkshopDragHost drag, bool table = false) {
        LoadContents(this, WorkshopSkin.Template("Slot"));
        Slot = Children.Find<InventorySlotWidget>("Slot");
        Slot.Name = table ? "Workshop.Workpiece" : "Workshop.Bag." + index;
        Slot.m_dragHostWidget = drag;
        Slot.AssignInventorySlot(inventory, index);
        Slot.m_countWidget.DropShadow = true;
        Slot.m_countWidget.MarginRight = 4;
        Slot.m_rectangleWidget.BevelSize = 0;
        m_selection = Children.Find<RectangleWidget>("Selection");
        m_empty = Children.Find<RectangleWidget>("EmptySign");
        m_table = table;
        if (table) {
            Margin = Vector2.Zero;
            Children.Find<RectangleWidget>("Well").FillColor = new Color(73, 95, 84);
            Set(m_empty, Mark.Deck);
        }
    }

    public override void MeasureOverride(Vector2 available) {
        Slot.Size = Size;
        bool split = Slot.IsSplitMode();
        m_selection.IsVisible = split || Slot.m_inventory.ActiveSlotIndex == Slot.m_slotIndex;
        m_selection.OutlineColor = split ? new Color(255, 127, 66) : new Color(255, 195, 86);
        m_empty.IsVisible = m_table && Slot.m_inventory.GetSlotCount(0) == 0;
        base.MeasureOverride(available);
    }
}

// A sample copies a type. It can never be pulled out of the filter as a real stack.
internal sealed class WorkshopSample : CanvasWidget, IDragTargetWidget {
    readonly WorkshopControls m_controls;
    readonly WorkshopDeck m_deck;
    readonly RectangleWidget m_plate;
    readonly BlockIconWidget m_item;
    readonly RectangleWidget m_funnel;
    bool m_hover;
    public bool Previewing { get; private set; }

    public WorkshopSample(WorkshopControls controls, WorkshopDeck deck) {
        m_controls = controls;
        m_deck = deck;
        LoadContents(this, WorkshopSkin.Template("Sample"));
        m_plate = Children.Find<RectangleWidget>("SampleWell");
        m_item = Children.Find<BlockIconWidget>("Example");
        m_funnel = Children.Find<RectangleWidget>("Funnel");
        Set(m_funnel, Mark.Filter);
    }

    public override void MeasureOverride(Vector2 available) {
        int value = m_controls.Station.Sample;
        m_funnel.IsVisible = value == 0;
        m_item.IsVisible = value != 0;
        if (value != 0) m_item.Value = Terrain.ReplaceLight(value, 15);
        base.MeasureOverride(available);
    }

    bool Accepts(InventoryDragData source) =>
        (source.Inventory == m_controls.Inventory || source.Inventory == m_deck) &&
        source.Inventory.GetSlotCount(source.SlotIndex) > 0;

    public void DragOver(Widget dragWidget, object data) => m_hover = data is InventoryDragData source && Accepts(source);

    public override void Update() {
        Previewing = m_hover;
        m_hover = false;
        m_plate.OutlineColor = Previewing ? WorkshopSkin.Warning : WorkshopSkin.Blue;
        m_plate.OutlineThickness = Previewing ? 3 : 1;
    }

    public void DragDrop(Widget dragWidget, object data) {
        if (data is InventoryDragData source && Accepts(source) &&
            m_controls.SetSample(source.Inventory.GetSlotValue(source.SlotIndex)) == ActionResult.Done)
            AudioManager.PlaySound("Audio/UI/ItemMoved", 1f, 0f, 0f);
    }
}

internal sealed class WorkshopInventory : CanvasWidget {
    readonly WorkshopControls m_controls;
    readonly WorkshopDeck m_deck;
    readonly List<WorkshopSlot> m_slots = [];
    readonly GridPanelWidget m_grid;
    readonly CanvasWidget m_pages;
    readonly LabelWidget m_number;
    readonly RectangleWidget m_bagIcon;
    readonly WorkshopButton m_prev;
    readonly WorkshopButton m_next;
    readonly ComponentGui m_gui;
    int m_index;
    int m_pageCount;
    uint m_revision;
    int m_item;
    public readonly WorkshopSlot Workpiece;
    public readonly WorkshopSample? Sample;
    public readonly WorkshopDragHost Drag;

    public WorkshopInventory(WorkshopControls controls, ComponentGui gui) {
        m_controls = controls;
        m_gui = gui;
        m_deck = new(controls);
        Drag = new(controls, m_deck, gui, CheckSplit);
        LoadContents(this, WorkshopSkin.Template("Bag"));
        m_grid = Children.Find<GridPanelWidget>("InventoryGrid");
        m_pages = Children.Find<CanvasWidget>("Pages");
        m_number = Children.Find<LabelWidget>("Page");
        m_bagIcon = Children.Find<RectangleWidget>("BagSign");
        Set(m_bagIcon, Mark.Bag);
        Children.Find<LabelWidget>("BagLabel").Text = WorkshopBlock.Label("UiBag");
        m_prev = new WorkshopButton(m_pages, StyleKind.Link, "PreviousPage", Mark.Back);
        m_next = new WorkshopButton(m_pages, StyleKind.Link, "NextPage", Mark.Next);
        m_pages.SetWidgetPosition(m_next, new(94, 0));
        var bag = controls.Inventory;
        int count = bag is ComponentCreativeInventory creative
            ? Math.Min(creative.SlotsCount, Math.Max(creative.OpenSlotsCount, creative.VisibleSlotsCount))
            : bag.SlotsCount;
        // The host already shows its live quickbar beneath ModalPanelWidget. Never duplicate it
        // or expose the creative catalogue as if it were a player's belongings.
        int first = gui.ShortInventoryWidget != null && count > ComponentInventory.ShortInventorySlotsCount
            ? ComponentInventory.ShortInventorySlotsCount : 0;
        for (int i = first; i < count; i++) {
            if (i >= bag.VisibleSlotsCount && i < ComponentInventory.ShortInventorySlotsCount) continue;
            var slot = new WorkshopSlot(bag, i, Drag);
            m_slots.Add(slot);
            m_grid.Children.Add(slot);
        }
        Workpiece = new WorkshopSlot(m_deck, 0, Drag, true);
        if (controls.Station.Kind == Part.Junction) Sample = new WorkshopSample(controls, m_deck);
    }

    public void FinishDrag() {
        Drag.EndDrag();
        ClearSplit();
    }

    void ClearSplit() {
        var input = m_gui.m_componentPlayer.ComponentInput;
        if (input.SplitSourceInventory == m_deck) input.SetSplitSourceInventoryAndSlot(null, -1);
    }

    void CheckSplit() {
        var station = m_controls.Station;
        if (m_revision == station.StockRevision && m_item == station.Value && m_controls.IsLive) return;
        ClearSplit();
        m_revision = station.StockRevision;
        m_item = station.Value;
    }

    public override void Update() {
        if (m_pageCount <= 1 || Drag.IsDragInProgress) return;
        if (m_prev.Hit.IsClicked) m_index = Math.Max(0, m_index - 1);
        if (m_next.Hit.IsClicked) m_index = Math.Min(m_pageCount - 1, m_index + 1);
    }

    public float Fit(float width, float maxHeight, float minHeight) {
        int columns = Math.Clamp((int)((width - 12) / 52), 1, m_slots.Count <= 16 ? 4 : 6);
        int rows = Math.Max(1, Math.Min((int)((maxHeight - 64) / 52), (m_slots.Count + columns - 1) / columns));
        float pitch = Math.Clamp(MathF.Floor(Math.Min((width - 12) / columns, (maxHeight - 64) / rows)), 52, 64);
        int capacity = columns * rows;
        m_pageCount = Math.Max(1, (m_slots.Count + capacity - 1) / capacity);
        m_index = Math.Clamp(m_index, 0, m_pageCount - 1);
        Size = new(width, Math.Max(minHeight, 64 + rows * pitch));
        m_grid.ColumnsCount = columns;
        m_grid.RowsCount = rows;
        // Anchor the cells below the heading, even if the last page has one occupied row.
        SetWidgetPosition(m_grid, new(MathF.Floor((width - columns * pitch) / 2),
            52 + MathF.Floor((Size.Y - 52 - rows * pitch) / 2)));
        for (int i = 0; i < m_slots.Count; i++) {
            int cell = i - m_index * capacity;
            var slot = m_slots[i];
            slot.IsVisible = cell >= 0 && cell < capacity;
            slot.Size = new(pitch - 4);
            m_grid.SetWidgetCell(slot, slot.IsVisible ? new Point2(cell % columns, cell / columns) : new Point2(-1, -1));
        }
        m_pages.IsVisible = m_pageCount > 1;
        m_bagIcon.IsVisible = !m_pages.IsVisible || width >= 246;
        m_number.Text = $"{m_index + 1}/{m_pageCount}";
        m_prev.Hit.IsEnabled = m_index > 0;
        m_next.Hit.IsEnabled = m_index + 1 < m_pageCount;
        return Size.Y;
    }
}
