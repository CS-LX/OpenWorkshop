using Engine;
using Game;
using SCIENEW;
using static OpenWorkshop.WorkshopSkin;
using static OpenWorkshop.WorkshopButton;
using static OpenWorkshop.WorkshopSymbol;

namespace OpenWorkshop;

/// <summary>Player-owned machine panel. The host handles the inventory key, back and the quickbar.</summary>
internal sealed class WorkshopPanelWidget : CanvasWidget, IDragTargetWidget {
    readonly ComponentGui m_gui;
    readonly WorkshopControls m_controls;
    readonly CanvasWidget m_body;
    readonly CanvasWidget m_telemetry;
    readonly CanvasWidget m_header;
    readonly BlockIconWidget m_model;
    readonly LabelWidget m_title;
    readonly RectangleWidget m_lamp;
    readonly LabelWidget m_state;
    readonly StackPanelWidget m_speed;
    readonly LabelWidget m_rpm;
    readonly RectangleWidget m_tacho;
    readonly CanvasWidget m_info;
    readonly RectangleWidget m_infoSign;
    readonly LabelWidget m_detail;
    readonly CanvasWidget m_reserve;
    readonly RectangleWidget m_energy;
    readonly CanvasWidget m_selector;
    readonly CanvasWidget m_commands;
    readonly RectangleWidget m_divider;
    readonly WorkshopButton m_close;
    readonly WorkshopButton? m_turn;
    readonly WorkshopInventory? m_bag;
    readonly WorkshopStockRow? m_stock;
    readonly WorkshopStockRow? m_filter;
    readonly WorkshopProcess? m_process;
    readonly List<WorkshopButton> m_actions = [];
    readonly List<WorkshopButton> m_choices = [];
    readonly WorkshopButton? m_power;
    readonly WorkshopButton? m_wind;
    readonly WorkshopButton? m_flip;
    double m_noticeUntil;
    ActionResult m_notice;
    bool m_closed;
    Mark? m_lastInfo;
    Station Target => m_controls.Station;
    static string L(string key) => WorkshopBlock.Label(key);

    public WorkshopPanelWidget(WorkshopControls controls, ComponentGui gui) {
        m_gui = gui;
        m_controls = controls;
        LoadContents(this, Template("Panel"));
        m_body = Children.Find<CanvasWidget>("Machine");
        m_telemetry = Children.Find<CanvasWidget>("Telemetry");
        m_header = Children.Find<CanvasWidget>("Header");
        m_model = Children.Find<BlockIconWidget>("Model");
        m_model.Value = Terrain.ReplaceLight(WorkshopBlock.Make(Target.Kind), 15);
        m_title = Children.Find<LabelWidget>("Title");
        m_lamp = Children.Find<RectangleWidget>("Lamp");
        Set(m_lamp, Mark.Light);
        m_state = Children.Find<LabelWidget>("State");
        m_speed = Children.Find<StackPanelWidget>("Speed");
        m_rpm = Children.Find<LabelWidget>("Rpm");
        m_tacho = Children.Find<RectangleWidget>("Tacho");
        Set(m_tacho, Mark.Rpm);
        m_info = Children.Find<CanvasWidget>("Information");
        m_infoSign = Children.Find<RectangleWidget>("InfoSign");
        m_detail = Children.Find<LabelWidget>("Detail");
        m_reserve = Children.Find<CanvasWidget>("Reserve");
        m_energy = Children.Find<RectangleWidget>("Energy");
        m_selector = Children.Find<CanvasWidget>("Selector");
        m_commands = Children.Find<CanvasWidget>("Commands");
        m_divider = Children.Find<RectangleWidget>("Divider");
        var tools = Children.Find<StackPanelWidget>("Tools");
        if (Target.Kind != Part.Cable) m_turn = Add(tools, StyleKind.Tool, Mark.Rotate);
        m_close = new WorkshopButton(tools, StyleKind.Tool, "Close", Mark.Close);
        switch (Target.Kind) {
            case Part.Drive:
                Choices(Operation.Low, Operation.Direct, Operation.High);
                m_wind = Add(m_commands, StyleKind.Primary, Mark.Wind);
                m_power = Add(m_commands, StyleKind.Stop, Mark.Stop);
                break;
            case Part.Shaft:
                Choices(Operation.Straight, Operation.Reduce, Operation.Multiply, Operation.Distributor);
                m_power = Add(m_commands, StyleKind.Link, Mark.Disengage);
                break;
            case Part.Probe:
                Choices(Operation.Pass, Operation.Jam);
                break;
            case Part.Stop or Part.Fork:
                Choices(Operation.Pull, Operation.Slack);
                break;
        }
        if (Target.Kind.IsTable()) {
            m_bag = new WorkshopInventory(controls, gui);
            Children.Add(m_bag);
            m_stock = new WorkshopStockRow(controls, m_bag, false);
            m_body.Children.Add(m_stock);
            m_actions.Add(m_stock.Action);
            if (Target.Kind == Part.Junction) {
                m_filter = new WorkshopStockRow(controls, m_bag, true);
                m_body.Children.Add(m_filter);
                m_actions.Add(m_filter.Action);
                m_flip = Add(m_commands, StyleKind.Link, Mark.Branch);
            } else {
                m_process = new WorkshopProcess(Target);
                m_body.Children.Add(m_process);
            }
            Children.Add(m_bag.Drag);
        }
        m_selector.IsVisible = m_choices.Count != 0;
        m_commands.IsVisible = m_commands.Children.Count != 0;
        m_divider.IsVisible = m_bag != null;
        Refresh();
    }

    WorkshopButton Add(ContainerWidget parent, StyleKind role, Mark mark) {
        var key = new WorkshopButton(parent, role, "", mark);
        m_actions.Add(key);
        return key;
    }

    void Choices(params Operation[] choices) {
        var row = m_selector.Children.Find<StackPanelWidget>("Modes");
        foreach (var op in choices) {
            var key = Add(row, StyleKind.Selector, SymbolFor(op));
            key.Bind(op, SymbolFor(op), L("Btn" + op));
            m_choices.Add(key);
        }
    }

    static Mark SymbolFor(Operation op) => op switch {
        Operation.Low or Operation.Reduce => Mark.Low,
        Operation.High or Operation.Multiply => Mark.High,
        Operation.Distributor => Mark.Split,
        Operation.Pass => Mark.Pass,
        Operation.Jam => Mark.Jam,
        Operation.Pull => Mark.Pull,
        Operation.Slack => Mark.Slack,
        _ => Mark.Direct
    };

    static Color Signal(Station s) => s.State switch {
        Condition.NoTarget or Condition.NoRecipe or Condition.Stalled or Condition.Conflict or Condition.GearConflict => Fault,
        Condition.Held or Condition.Pulled or Condition.Blocked or Condition.NoRam or Condition.NeedEngine or Condition.UnderSpeed => Warning,
        _ when s.Disengaged || s.Coupling == Coupling.Neutral => Warning,
        Condition.Idle or Condition.Slack => Muted,
        _ => Green
    };

    string Status() => Target switch {
        { State: Condition.GearConflict or Condition.Stalled } => L("Ui" + Target.State),
        { Kind: Part.Shaft, Interlocked: true } => L("UiHeld"),
        { Disengaged: true } or { Kind: Part.Shaft, ManualCoupling: Coupling.Neutral } => L("UiOpen"),
        _ => L("Ui" + Target.State)
    };

    (Mark, string) Detail() {
        var s = Target;
        if (m_noticeUntil > Time.RealTime) return (Mark.Notice, L("Ui" + m_notice));
        if (m_process?.IsVisible == false && s.Busy && s.Kind.IsDie() && !s.Released && s.Hits > 0)
            return (Mark.Deck, $"{L("UiHits")} {s.Hits}/{(s.Kind == Part.Platen ? 2 : 3)}");
        if (s.State is Condition.GearConflict or Condition.NoTarget or Condition.NoRam or Condition.Stalled)
            return (Mark.Notice, L("Hint" + s.State));
        if (s.Kind == Part.Drive) return (Mark.Time, $"{L("UiStored")} {s.Winding:0.#} s");
        if (s.Kind == Part.Shaft) return (Mark.Direct, L("Gear" + m_controls.SelectedGear));
        if (s.Kind == Part.Cable) return (Mark.Split, $"{L("UiPorts")} {System.Numerics.BitOperations.PopCount((uint)s.CablePorts)}");
        if (s.Kind.IsBar()) return (Mark.Axis, L(s.Face == 4 ? "UiVertical" : s.Face == 1 ? "UiEastWest" : "UiNorthSouth"));
        if (s.Kind == Part.Outlet) return (Mark.Direct, L(s.Delivering ? "UiSending" : "UiMinSpeed"));
        if (s.Kind == Part.Probe) return (s.Reversed ? Mark.Time : Mark.Pass, L(s.Reversed ? "UiDelay" : "UiContact"));
        if (s.Kind is Part.Stop or Part.Fork) return (s.Throw >= .5f ? Mark.Pull : Mark.Slack, L("Ui" + s.Kind + (s.Throw >= .5f ? "On" : "Off")));
        if (s.Kind == Part.Junction) return (Mark.Filter, L(s.Sample == 0 ? "UiAlternating" : "UiMatched"));
        if (s.Kind.IsTable()) return (Mark.Tap, L("UiTapTop"));
        return (s.Kind == Part.Ram ? Mark.Tap : Mark.Direct, L("Hint" + s.Kind));
    }

    void Refresh() {
        var s = Target;
        if (m_turn != null) {
            int tool = m_controls.Tool;
            bool reverse = tool != 0 && ((ScrewDriversItem)ItemsBlockManager.GetItem(tool)).m_reverse;
            string label = tool == 0 ? "UiNeedTool" : reverse ? "BtnReverse" : s.Kind.IsBar() ? "BtnAxis" : "BtnTurn";
            m_turn.Bind(Operation.Turn, s.Kind.IsBar() ? Mark.Axis : Mark.Rotate, L(label), tool,
                iconOnly: true, locked: tool == 0, mirrored: reverse);
        }
        m_stock?.Refresh();
        m_filter?.Refresh();
        m_wind?.Bind(Operation.Wind, Mark.Wind, L("BtnWind"), enabled: !s.Disengaged && s.Winding < 18);
        if (m_power != null) {
            bool clutch = s.Kind == Part.Shaft;
            bool off = clutch ? s.ManualCoupling == Coupling.Neutral : s.Disengaged;
            Operation op = clutch ? off ? Operation.Engage : Operation.Disengage : off ? Operation.Connect : Operation.Cut;
            Mark mark = clutch ? off ? Mark.Engage : Mark.Disengage : off ? Mark.Start : Mark.Stop;
            m_power.Bind(op, mark, L("Btn" + op));
        }
        m_lamp.FillColor = Signal(s);
        m_state.Text = Status();
        m_speed.IsVisible = !s.Kind.IsControl();
        m_rpm.Text = s.Kind == Part.Shaft ? $"{s.Speed * 60:0}→{s.OutputSpeed * 60:0} rpm" : $"{s.Speed * 60:0} rpm";
        if (s.Supplied && s.Kind is Part.Drive or Part.Flywheel or Part.Rod or Part.Ram)
            m_rpm.Text += $"   {L("UiLoad")} {s.LoadFraction * 100:0}%";
        // Keep the status visible on touch. Pressing or hovering an unlabelled tool
        // temporarily identifies its action in the same strip.
        if (m_turn?.Pointed == true) m_state.Text = m_turn.Description;
        else if (m_filter?.Action.Pointed == true) m_state.Text = m_filter.Action.Description;
        else if (m_flip?.Pointed == true && m_flip.Description.Length > 0) m_state.Text = m_flip.Description;
        var (icon, text) = Detail();
        if (icon != m_lastInfo) {
            Set(m_infoSign, icon);
            m_lastInfo = icon;
        }
        m_detail.Text = text;
        m_detail.Color = m_infoSign.FillColor = icon == Mark.Notice ? Fault : Muted;
        m_reserve.IsVisible = icon == Mark.Time && s.Kind == Part.Drive;
        m_energy.Size = new(92 * Math.Clamp(s.Winding / 18, 0f, 1f), 8);
    }

    public override void Update() {
        if (m_closed) return;
        if (m_gui.m_modalPanelAnimationData?.OldWidget == this || m_gui.ModalPanelWidget != this) {
            Finish();
            return;
        }
        bool outside = Input.Click is { } tap && Outside(tap.Start) && Outside(tap.End);
        if (!m_controls.IsLive || m_close.Hit.IsClicked || outside) {
            Finish();
            m_gui.ModalPanelWidget = null;
            return;
        }
        foreach (var action in m_actions) {
            if (!action.Activated()) continue;
            m_notice = m_controls.Apply(action.Op, action.Item);
            m_noticeUntil = m_notice == ActionResult.Done ? 0 : Time.RealTime + 2.25;
            break;
        }
        Refresh();
    }

    // The host quickbar uses its own drag host. A release on the panel background must not
    // fall through to ViewWidget and drop the selected stack into the world.
    public void DragOver(Widget dragWidget, object data) { }
    public void DragDrop(Widget dragWidget, object data) { }

    bool Outside(Vector2 point) => !HitTest(point) && HitTestGlobal(point) is null or ViewWidget;

    void Finish() {
        m_closed = true;
        m_bag?.FinishDrag();
    }

    public override void ChangeParent(ContainerWidget parentWidget) {
        if (parentWidget == null) Finish();
        base.ChangeParent(parentWidget);
    }

    public override void MeasureOverride(Vector2 available) {
        if (m_bag != null) LayoutStock(available, m_bag);
        else LayoutControls(available);
        LayoutHeader();
        base.MeasureOverride(available);
    }

    static float WidthOf(LabelWidget label) {
        label.Size = new(-1);
        label.Measure(new Vector2(1000, 50));
        return label.DesiredSize.X;
    }

    void LayoutHeader() {
        float w = m_body.Size.X;
        var kind = Target.Kind;
        m_title.Text = L(kind.ToString());
        float max = w - (m_turn == null ? 56 : 104);
        if (WidthOf(m_title) + 51 > max && kind is Part.Shaft or Part.Belt or Part.Rod or Part.Flywheel or
            Part.Outlet or Part.Cable or Part.Stop or Part.Pushrod or Part.Junction or Part.Feeder or Part.Roller or Part.Breaker)
            m_title.Text = L("Short" + kind);
        m_model.IsVisible = WidthOf(m_title) + 51 <= max;
        float titleX = m_model.IsVisible ? 51 : 12;
        m_header.SetWidgetPosition(m_title, new(titleX, 0));
        m_title.Size = new(max - titleX, 52);
        m_telemetry.Size = new(w, 36);
        float status = WidthOf(m_state);
        float speed = WidthOf(m_rpm);
        if (status + speed + 48 > w && m_rpm.Text.Contains("   ")) {
            m_rpm.Text = $"{Target.Speed * 60:0} rpm";
            speed = WidthOf(m_rpm);
        }
        m_speed.IsVisible = !kind.IsControl() && status + speed + 48 <= w;
        m_tacho.IsVisible = status + speed + 76 <= w;
        m_state.Size = new(w - 42 - (m_speed.IsVisible ? speed + (m_tacho.IsVisible ? 25 : 0) : 0), 36);
    }

    void Info(float x, float y, float width) {
        m_body.Place(m_info, x, y, width, 32);
        m_infoSign.IsVisible = WidthOf(m_detail) + 30 + (m_reserve.IsVisible ? 96 : 0) <= width;
        float offset = m_infoSign.IsVisible ? 30 : 0;
        m_info.SetWidgetPosition(m_detail, new(offset, 0));
        m_detail.Size = new(width - offset - (m_reserve.IsVisible ? 96 : 0), 32);
    }

    void LayoutControls(Vector2 available) {
        float width = Math.Min(Target.Kind is Part.Drive or Part.Shaft ? 428 : 376, available.X - 12);
        float inner = width - 24;
        float height = m_wind != null ? 238 : m_choices.Count > 0 ? 184 : 134;
        Size = new(width, height);
        m_body.Size = Size;
        bool clutch = Target.Kind == Part.Shaft;
        float clutchWidth = Math.Min(176, inner - Math.Max(116, WidthOf(m_detail) + 8));
        Info(12, 94, clutch ? inner - clutchWidth : inner);
        if (m_choices.Count > 0) {
            m_body.Place(m_selector, 12, 129, inner, 48);
            foreach (var button in m_choices) {
                var op = button.Op;
                bool compact = width < 394 && op is Operation.Straight or Operation.Reduce or Operation.Multiply;
                button.Bind(op, SymbolFor(op), L("Btn" + (compact ? "Short" : "") + op), selected: m_controls.Selected(op));
                button.Size = new(inner / m_choices.Count, 48);
            }
        }
        if (m_power == null) return;
        if (clutch) {
            m_body.Place(m_commands, width - clutchWidth - 12, 85, clutchWidth, 48);
            m_commands.Place(m_power, 0, 0, clutchWidth, 48);
        } else {
            m_body.Place(m_commands, 12, 182, inner, 48);
            float main = Math.Min(168, inner * .52f);
            float power = Math.Min(174, inner - main - 4);
            m_commands.Place(m_wind!, 0, 0, main, 48);
            m_commands.Place(m_power, inner - power, 0, power, 48);
        }
    }

    void LayoutStock(Vector2 available, WorkshopInventory bag) {
        bool stacked = available.X < 476;
        float width = Math.Min(624, available.X - 12);
        float maxHeight = available.Y - 12;
        float left = stacked ? Math.Min(380, width) : Math.Clamp(width - 282, 240, 342);
        float right = stacked ? left : width - left - 6;
        float height = m_filter != null ? 274 : 258;
        if (stacked) height = Math.Clamp(maxHeight - 234, m_filter != null ? 254 : 202, height);
        float bagHeight = bag.Fit(right, stacked ? maxHeight - height - 6 : maxHeight, stacked ? 0 : Math.Min(maxHeight, height));
        if (!stacked) height = bagHeight;
        Size = new(stacked ? left : width, stacked ? height + 6 + bagHeight : height);
        m_body.Size = new(left, height);
        SetWidgetPosition(bag, stacked ? new(0, height + 6) : new(left + 6, 0));
        float footer = height - 54;
        float inner = left - 24;
        float step = MathF.Floor((footer - 90) / (m_filter != null ? 2 : 1));
        if (m_process != null) {
            m_process.IsVisible = step >= 96;
            if (m_process.IsVisible) {
                float track = Math.Clamp(MathF.Floor(step * .36f), 32, 56);
                step -= track;
                m_body.Place(m_process, 14, 90 + step - 4, inner - 4, track);
            }
        }
        m_body.Place(m_stock!, 12, 90, inner, step);
        if (m_filter != null) m_body.Place(m_filter, 12, 90 + step, inner, step);
        m_divider.Size = new(inner, 1);
        m_body.SetWidgetPosition(m_divider, new(12, footer));
        float flip = m_flip == null ? 0 : Math.Clamp(inner - WidthOf(m_detail) - 6, 48, Math.Min(126, inner * .55f));
        if (m_flip != null) {
            m_flip.Bind(Operation.Flip, Mark.Branch, L("BtnFlip"), iconOnly: flip < 112, mirrored: Target.Mirrored);
            m_body.Place(m_commands, 12 + inner - flip, footer + 2, flip, 48);
            m_commands.Place(m_flip, 0, 0, flip, 48);
        }
        Info(12, footer + 10, inner - flip);
    }
}
