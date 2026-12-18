using Engine;
using Game;
using static OpenWorkshop.WorkshopButton;
using static OpenWorkshop.WorkshopSymbol;

namespace OpenWorkshop;

// A material and a filter share the same layout, but only the material well is an inventory.
internal sealed class WorkshopStockRow : CanvasWidget {
    readonly CanvasWidget m_socket;
    readonly StackPanelWidget m_line;
    readonly LabelWidget m_role;
    readonly LabelWidget m_description;
    readonly WorkshopControls m_controls;
    readonly WorkshopSample? m_sample;
    readonly SubsystemTerrain m_terrain;
    public readonly WorkshopButton Action;
    int m_lastValue;
    string m_item = "";
    static string L(string key) => WorkshopBlock.Label(key);

    public WorkshopStockRow(WorkshopControls controls, WorkshopInventory bag, bool filter) {
        m_controls = controls;
        m_terrain = bag.Workpiece.Slot.m_subsystemTerrain;
        LoadContents(this, WorkshopSkin.Template("StockRow"));
        m_line = Children.Find<StackPanelWidget>("Line");
        m_role = Children.Find<LabelWidget>("Role");
        m_description = Children.Find<LabelWidget>("Description");
        m_sample = filter ? bag.Sample : null;
        m_socket = filter ? m_sample! : bag.Workpiece;
        Children.Add(m_socket);
        Action = new WorkshopButton(this, StyleKind.Link, "", Mark.Load);
    }

    public void Refresh() {
        var s = m_controls.Station;
        int value = m_sample == null ? s.Value : s.Sample;
        int held = m_controls.Held;
        if (value != m_lastValue) {
            m_lastValue = value;
            m_item = value == 0 ? "" : BlocksManager.Blocks[Terrain.ExtractContents(value)].GetDisplayName(m_terrain, value);
        }
        if (m_sample != null) {
            bool clear = s.Sample != 0;
            m_role.Text = L("UiFilter");
            m_description.Text = m_sample.Previewing ? L("BtnCopyOnly") : clear ? m_item : L("UiDragSample");
            m_description.Color = m_sample.Previewing ? WorkshopSkin.Green : WorkshopSkin.Blue;
            Action.Bind(clear ? Operation.ClearFilter : Operation.SetFilter, clear ? Mark.Clear : Mark.Filter,
                L(clear ? "BtnClearFilter" : "BtnSetFilter"), clear ? s.Sample : m_controls.SampleSource,
                iconOnly: true, version: clear || held != 0 ? 0 : s.StockRevision);
        } else {
            bool canLoad = held != 0 && !WorkshopControls.IsScrewdriver(held);
            m_role.Text = L("UiWorkpiece");
            m_description.Text = s.Busy ? m_item : L("UiDragStock");
            Action.Bind(s.Busy ? Operation.Take : Operation.Load, s.Busy ? Mark.Take : Mark.Load,
                L(s.Busy ? "BtnCollect" : "BtnFeed"), s.Busy ? s.Value : held,
                enabled: s.Busy || canLoad, iconOnly: !s.Busy && !canLoad, version: s.StockRevision);
        }
    }

    public override void MeasureOverride(Vector2 available) {
        float side = Math.Clamp(Size.Y - 6, 48, 62);
        float button = m_sample != null ? 48 : Size.X >= 272 ? 98 : Size.X >= 230 ? 82 : 66;
        this.Place(m_socket, 0, MathF.Floor((Size.Y - side) / 2), side, side);
        this.Place(Action, Size.X - button, MathF.Floor((Size.Y - 48) / 2), button, 48);
        m_line.MarginLeft = side + 10;
        m_line.MarginRight = button;
        float width = Size.X - m_line.MarginLeft - m_line.MarginRight;
        m_role.Size = new(width, 26);
        m_description.Size = new(width, 23);
        base.MeasureOverride(available);
    }
}
