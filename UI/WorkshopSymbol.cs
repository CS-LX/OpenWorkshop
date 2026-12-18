using Engine;
using Engine.Graphics;
using Game;

namespace OpenWorkshop;

// Printed artwork lives in Art/UI. Runtime widgets only select a tile in the packaged texture.
internal static class WorkshopSymbol {
    public enum Mark {
        Close, Rotate, Lock, Bag, Back, Next, Rpm, Light,
        Deck, Filter, Clear, Branch, Load, Take, Wind, Tap,
        Start, Stop, Direct, Split, Low, High, Pass, Jam,
        Pull, Slack, Disengage, Engage, Alloy, Time, Axis, Notice
    }

    public static void Set(RectangleWidget image, Mark mark) {
        var size = new Vector2(1f / 8, 1f / 4);
        var uv = new Vector2((int)mark % 8, (int)mark / 8) * size;
        image.Subtexture = new Subtexture(ContentManager.Get<Texture2D>("Textures/OpenWorkshop/PanelIcons"), uv, uv + size);
    }
}
