using System.Xml.Linq;
using Engine;
using Game;
using static OpenWorkshop.WorkshopSymbol;

namespace OpenWorkshop;

internal static class WorkshopSkin {
    public static readonly Color Ink = new(36, 54, 47);
    public static readonly Color Paper = new(255, 253, 241);
    public static readonly Color Muted = new(83, 99, 87);
    public static readonly Color Green = new(33, 104, 77);
    public static readonly Color Blue = new(38, 90, 102);
    public static readonly Color Warning = new(224, 154, 39);
    public static readonly Color Fault = new(161, 57, 39);
    public static XElement Template(string name) => ContentManager.Get<XElement>("Widgets/OpenWorkshop/" + name);

    public static void Place(this CanvasWidget parent, CanvasWidget child, float x, float y, float w, float h) {
        child.Size = new(w, h);
        parent.SetWidgetPosition(child, new(x, y));
    }
}

// One XML control with five visual roles. Its hit area never shrinks to the size of the ink.
internal sealed class WorkshopButton : CanvasWidget {
    public enum StyleKind { Tool, Link, Selector, Primary, Stop }
    readonly RectangleWidget m_face;
    readonly RectangleWidget m_icon;
    readonly RectangleWidget m_lock;
    readonly LabelWidget m_caption;
    readonly StyleKind m_style;
    Mark? m_mark;
    bool m_selected;
    float m_width;
    Operation m_pressed;
    int m_pressedItem;
    uint m_pressedVersion;
    bool m_tracking;
    public readonly ClickableWidget Hit;
    public Operation Op { get; private set; }
    public int Item { get; private set; }
    public uint Version { get; private set; }
    public string Description { get; private set; } = "";
    public bool Pointed => Hit.IsPressed || Input.IsMouseCursorVisible && Input.MousePosition is { } point &&
        HitTestGlobal(point) == Hit;

    public WorkshopButton(ContainerWidget parent, StyleKind style, string name, Mark mark) {
        m_style = style;
        LoadContents(this, WorkshopSkin.Template("Action"));
        Hit = Children.Find<ClickableWidget>("Hit");
        m_face = Children.Find<RectangleWidget>("Face");
        m_caption = Children.Find<LabelWidget>("Caption");
        m_icon = Children.Find<RectangleWidget>("Sign");
        m_lock = Children.Find<RectangleWidget>("Lock");
        Set(m_lock, Mark.Lock);
        m_lock.IsVisible = false;
        Size = new(48);
        parent.Children.Add(this);
        Show(name, mark);
    }

    public void Bind(Operation op, Mark mark, string title, int item = 0, bool selected = false,
        bool enabled = true, bool iconOnly = false, bool locked = false, bool mirrored = false, uint version = 0) {
        Op = op;
        Item = item;
        Version = version;
        Description = title;
        m_lock.IsVisible = locked;
        m_icon.FlipHorizontal = mirrored;
        Show(op.ToString(), mark, iconOnly ? "" : title, selected, enabled);
    }

    void Show(string name, Mark mark, string text = "", bool selected = false, bool enabled = true) {
        Hit.Name = "Workshop." + name;
        Hit.IsEnabled = enabled;
        m_selected = selected;
        if (m_mark != mark) {
            Set(m_icon, mark);
            m_mark = mark;
        }
        if (m_caption.Text != text) {
            m_caption.Text = text;
            m_caption.Measure(new Vector2(1000, 48));
            m_width = m_caption.DesiredSize.X;
        }
    }

    public override void MeasureOverride(Vector2 available) {
        bool text = m_caption.Text.Length > 0 && Size.X >= m_width + 6;
        m_caption.IsVisible = text;
        m_icon.IsVisible = !text || Size.X >= m_width + 38;
        m_icon.MarginRight = text && m_icon.IsVisible ? 6 : 0;
        bool active = Hit.IsEnabled && (Hit.IsPressed || Pointed);
        (Color bg, Color fg) = m_style switch {
            StyleKind.Tool => (Color.Transparent, WorkshopSkin.Paper),
            StyleKind.Selector when m_selected => (WorkshopSkin.Green, WorkshopSkin.Paper),
            StyleKind.Selector => (Color.Transparent, WorkshopSkin.Ink),
            StyleKind.Primary when Hit.IsEnabled => (WorkshopSkin.Green, WorkshopSkin.Paper),
            StyleKind.Stop when Op == Operation.Connect => (new Color(208, 223, 206), WorkshopSkin.Green),
            StyleKind.Stop => (new Color(236, 216, 201), WorkshopSkin.Fault),
            _ => (Color.Transparent, WorkshopSkin.Blue)
        };
        if (!Hit.IsEnabled) fg = new Color(118, 129, 118);
        if (active) {
            float strength = Hit.IsPressed ? .29f : .13f;
            bg = bg.A == 0 ? new Color(fg, strength) : Color.Lerp(bg, WorkshopSkin.Ink, strength);
        }
        m_face.FillColor = bg;
        m_face.Margin = new Vector2(text ? 2 : Math.Max(4, (Size.X - 36) / 2), 0);
        m_caption.Color = m_icon.FillColor = fg;
        base.MeasureOverride(available);
    }

    public override void Update() {
        if (Hit.IsTapped || Hit.IsPressed && !m_tracking) {
            m_tracking = true;
            m_pressed = Op;
            m_pressedItem = Item;
            m_pressedVersion = Version;
        }
        if (!Hit.IsClicked && !Hit.IsPressed && !Hit.IsTapped) m_tracking = false;
    }

    public bool Activated() {
        if (!Hit.IsEnabled || !Hit.IsClicked) return false;
        bool valid = !m_tracking || m_pressed == Op && m_pressedItem == Item && m_pressedVersion == Version;
        m_tracking = false;
        return valid;
    }
}
