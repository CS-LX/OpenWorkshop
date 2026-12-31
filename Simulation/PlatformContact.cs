using Engine;

namespace OpenWorkshop;

internal enum PlatformContact { Clear, Riding, Obstructed }

internal static class PlatformSafety {
    public const float DeckHeight = .24f;
    const float Skin = .001f;

    public static BoundingBox Swept(BoundingBox box, Vector3 delta) =>
        new(Vector3.Min(box.Min, box.Min + delta), Vector3.Max(box.Max, box.Max + delta));

    public static bool Overlaps(BoundingBox a, BoundingBox b) =>
        a.Min.X < b.Max.X - Skin && a.Max.X > b.Min.X + Skin &&
        a.Min.Y < b.Max.Y - Skin && a.Max.Y > b.Min.Y + Skin &&
        a.Min.Z < b.Max.Z - Skin && a.Max.Z > b.Min.Z + Skin;

    public static PlatformContact Contact(BoundingBox deck, BoundingBox body, Vector3 delta) {
        // The host insets feet by .04 on each horizontal side for vertical contact.
        if (MathF.Abs(body.Min.Y - deck.Max.Y) < .012f &&
            body.Min.X + .04f < deck.Max.X && body.Max.X - .04f > deck.Min.X &&
            body.Min.Z + .04f < deck.Max.Z && body.Max.Z - .04f > deck.Min.Z)
            return PlatformContact.Riding;
        return Overlaps(Swept(deck, delta), body) ? PlatformContact.Obstructed : PlatformContact.Clear;
    }
}
