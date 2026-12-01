namespace SnowDrift;

// Paints the shavings of ice that come off the scraper: splinters, curls and chips, each a different uneven shape. Each is a
// pale, glassy blue with a darker edge so that it shows against white frost. They are painted once
// and then turned as they tumble.
// (They are painted with the same routine as the penguin's pieces, which is why they borrow its type.)
internal static class ShardArt
{
    // How much bigger than its design grid a shaving is drawn.
    public const float Size = 1.35f;

    // The first four are light shavings and the last two are heavier chips.
    public const int Shavings = 4;

    public static PenguinPart[] Build(float scale)
    {
        float dots = scale * Size;

        return new[]
        {
            PenguinArt.Paint(-5.4f, -2.4f, 5.4f, 2.2f, 0f, 0f, dots, Splinter),
            PenguinArt.Paint(-5.2f, -3f, 5.2f, 2.6f, 0f, 0f, dots, BentSliver),
            PenguinArt.Paint(-3.6f, -3.6f, 3.6f, 3.6f, 0f, 0f, dots, TightCurl),
            PenguinArt.Paint(-4.6f, -4.6f, 4.6f, 4.6f, 0f, 0f, dots, LooseCurl),
            PenguinArt.Paint(-3.4f, -2.8f, 3.4f, 2.6f, 0f, 0f, dots, Chip),
            PenguinArt.Paint(-3.2f, -2.8f, 3.2f, 2.8f, 0f, 0f, dots, Wedge),
        };
    }

    static readonly uint Core = PenguinArt.Rgb(186, 216, 246);
    static readonly uint Edge = PenguinArt.Rgb(78, 124, 188);

    // None of these shapes is the same on both sides: real shavings are torn off, not cut out.

    // A splinter: fat toward one end, drawn out to a long point at the other, with one ragged side.
    static uint Splinter(float x, float y)
    {
        if(x < -5f || x > 5f)
            return 0u;

        float thick = x < -2.2f ? (x + 5f) / 2.8f * 0.95f : 0.95f * (5f - x) / 7.2f;
        float above = thick * (0.75f + 0.25f * MathF.Sin(x * 2.3f)), below = thick * 0.55f;
        if(y < -above || y > below)
            return 0u;

        return y < -above * 0.45f || y > below * 0.4f ? Edge : Core;
    }

    // A thin sliver with a bend in it, thicker at one end than the other.
    static uint BentSliver(float x, float y)
    {
        if(x < -4.8f || x > 4.8f)
            return 0u;

        float middle = x < 0.8f ? 0.9f - (x + 4.8f) * 0.32f : -0.9f + (x - 0.8f) * 0.42f;
        float thick = 0.25f + 0.45f * (x + 4.8f) / 9.6f * (4.8f - x) / 2.6f;
        thick = MathF.Min(thick, 0.7f);
        float off = MathF.Abs(y - middle);

        return off > thick ? 0u : off > thick * 0.5f ? Edge : Core;
    }

    // Curls are a strip wound around on itself, like the peel that comes off under a blade: wide where
    // it left the blade and tapering to nothing at the other end.
    static uint TightCurl(float x, float y)
    {
        return Wound(x, y, 1.1f, 2.6f, 4.9f, 0.48f);
    }

    static uint LooseCurl(float x, float y)
    {
        return Wound(x, y, 2.2f, 3.9f, 3.4f, 0.45f);
    }

    // A strip that starts "inner" from the middle and winds out to "outer" over "sweep" radians,
    // thinning from "thick" down to a point.
    static uint Wound(float x, float y, float inner, float outer, float sweep, float thick)
    {
        float r = MathF.Sqrt(x * x + y * y);
        float angle = MathF.Atan2(y, x);
        if(angle < 0f)
            angle += MathF.Tau;

        if(angle > sweep)
            return 0u;

        float along = angle / sweep;
        float off = MathF.Abs(r - (inner + (outer - inner) * along));
        float half = thick * (1f - 0.85f * along);

        return off > half ? 0u : off > half * 0.5f ? Edge : Core;
    }

    // A small, lopsided chip with four corners.
    static readonly float[] ChipX = { -2.6f, 1.8f, 2.8f, -1.6f };
    static readonly float[] ChipY = { -1.4f, -2.2f, 1f, 2f };

    static uint Chip(float x, float y)
    {
        if(!Inside(ChipX, ChipY, x, y, 1f))
            return 0u;

        return Inside(ChipX, ChipY, x + 0.3f, y + 0.2f, 0.55f) ? Core : Edge;
    }

    // A three-cornered wedge.
    static readonly float[] WedgeX = { -2.7f, 2.6f, -0.4f };
    static readonly float[] WedgeY = { -0.6f, -2.1f, 2.4f };

    static uint Wedge(float x, float y)
    {
        if(!Inside(WedgeX, WedgeY, x, y, 1f))
            return 0u;

        return Inside(WedgeX, WedgeY, x - 0.2f, y + 0.1f, 0.5f) ? Core : Edge;
    }

    // Whether a point lies inside a shape given by its corners, optionally shrunk toward the middle.
    static bool Inside(float[] cx, float[] cy, float x, float y, float size)
    {
        for(int i = 0; i < cx.Length; i++)
        {
            int j = (i + 1) % cx.Length;
            float ax = cx[i] * size, ay = cy[i] * size, bx = cx[j] * size, by = cy[j] * size;
            if((bx - ax) * (y - ay) - (by - ay) * (x - ax) < 0f)
                return false;
        }

        return true;
    }
}
