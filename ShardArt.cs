namespace SnowDrift;

// Paints the shavings of ice that come off the scraper: a thin sliver, a curl and a chip. Each is a
// pale, glassy blue with a darker edge so that it shows against white frost. They are painted once
// and then turned as they tumble.
// (They are painted with the same routine as the penguin's pieces, which is why they borrow its type.)
internal static class ShardArt
{
    // How much bigger than its design grid a shaving is drawn.
    public const float Size = 1.7f;

    public static PenguinPart[] Build(float scale)
    {
        float dots = scale * Size;

        return new[]
        {
            PenguinArt.Paint(-5.2f, -1.8f, 5.2f, 1.8f, 0f, 0f, dots, Sliver),
            PenguinArt.Paint(-4f, -4f, 4f, 1.4f, 0f, -1.4f, dots, Curl),
            PenguinArt.Paint(-3.4f, -2.8f, 3.4f, 2.6f, 0f, 0f, dots, Chip),
        };
    }

    static readonly uint Core = PenguinArt.Rgb(186, 216, 246);
    static readonly uint Edge = PenguinArt.Rgb(78, 124, 188);

    // A long, thin splinter, pointed at both ends.
    static uint Sliver(float x, float y)
    {
        float d = MathF.Abs(x) / 4.6f + MathF.Abs(y) / 1.15f;

        return d > 1f ? 0u : d > 0.5f ? Edge : Core;
    }

    // A curl, like the peel that comes off under a blade: the upper part of a ring.
    static uint Curl(float x, float y)
    {
        float r = MathF.Sqrt(x * x + y * y);
        if(r < 2.1f || r > 3.5f || y > 0.9f)
            return 0u;

        return r < 2.5f || r > 3.1f || y > 0.4f ? Edge : Core;
    }

    // A small, lopsided chip with four corners.
    static uint Chip(float x, float y)
    {
        if(!InChip(x, y, 1f))
            return 0u;

        return InChip(x, y, 0.58f) ? Core : Edge;
    }

    static bool InChip(float x, float y, float size)
    {
        float[] cx = { -2.6f, 1.8f, 2.8f, -1.6f };
        float[] cy = { -1.4f, -2.2f, 1f, 2f };

        // Inside if the point is on the same side of all four edges.
        for(int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            float ax = cx[i] * size, ay = cy[i] * size, bx = cx[j] * size, by = cy[j] * size;
            if((bx - ax) * (y - ay) - (by - ay) * (x - ax) < 0f)
                return false;
        }

        return true;
    }
}
