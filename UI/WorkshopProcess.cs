using Engine;
using Game;

namespace OpenWorkshop;

// The die counts actual strikes. A conveyor reports the position between its two handoffs.
internal sealed class WorkshopProcess : CanvasWidget {
    readonly Station m_station;
    readonly LabelWidget m_output;
    readonly ValueBarWidget m_steps;
    readonly CanvasWidget m_rail;
    readonly RectangleWidget m_cursor;
    public WorkshopProcess(Station station) {
        m_station = station;
        LoadContents(this, WorkshopSkin.Template("Process"));
        m_steps = Children.Find<ValueBarWidget>("Steps");
        m_rail = Children.Find<CanvasWidget>("Rail");
        m_cursor = Children.Find<RectangleWidget>("Position");
        m_output = Children.Find<LabelWidget>("To");
        bool die = station.Kind.IsDie();
        Children.Find<LabelWidget>("From").Text = WorkshopBlock.Label(die ? "UiHits" : "UiInput");
        m_output.Text = WorkshopBlock.Label("UiOutput");
        m_steps.IsVisible = die;
        m_steps.BarsCount = station.Kind == Part.Platen ? 2 : 3;
        m_rail.IsVisible = !die;
    }

    public override void MeasureOverride(Vector2 available) {
        float span = Size.X - 120;
        if (m_steps.IsVisible) {
            int total = m_steps.BarsCount;
            int count = m_station.Busy ? m_station.Hits : 0;
            m_steps.BarSize = new(MathF.Floor(span / total) - m_steps.Spacing, 9);
            m_steps.Value = (float)count / total;
            m_output.Text = $"{count} / {total}";
        } else {
            m_rail.Size = new(span, 24);
            m_cursor.IsVisible = m_station.Busy;
            float travel = m_station.Travel < 0 ? m_station.Travel : .5f * m_station.Travel / m_station.Handoff;
            float t = Math.Clamp(.5f + travel, 0, 1);
            m_rail.SetWidgetPosition(m_cursor, new(MathF.Round((span - 12) * t), 5));
        }
        base.MeasureOverride(available);
    }
}
