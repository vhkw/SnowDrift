namespace SnowDrift;

// Draws the penguin that clears the tops of windows, in two poses: standing, and sliding on its belly.
// Like the snowplow, each pose is described as simple shapes on a small grid and painted at whatever
// size the screen's scaling needs. Both poses face right; the overlay mirrors them when it heads left.
internal static class PenguinArt
{
    // How much bigger than its grid the penguin is drawn.
    public const float Size = 1.4f;

    public const float StandWidth = 16f;
    public const float StandHeight = 22f;
    public const float SlideWidth = 26f;
    public const float SlideHeight = 12f;

    public static uint[] BuildStanding(float scale, out int width, out int height)
    {
        return Rasterize(StandWidth, StandHeight, scale * Size, true, out width, out height);
    }

    public static uint[] BuildSliding(float scale, out int width, out int height)
    {
        return Rasterize(SlideWidth, SlideHeight, scale * Size, false, out width, out height);
    }

    // Returns the pose as pixels in the form the overlay uses (colour already multiplied by transparency).
    static uint[] Rasterize(float gridWidth, float gridHeight, float scale, bool standing, out int width, out int height)
    {
        width = (int)MathF.Ceiling(gridWidth * scale);
        height = (int)MathF.Ceiling(gridHeight * scale);
        uint[] pixels = new uint[width * height];

        // Each pixel is sampled at 16 points and averaged, which is what gives the shapes smooth edges.
        const int n = 4;
        for(int py = 0; py < height; py++)
        {
            for(int px = 0; px < width; px++)
            {
                float a = 0f, r = 0f, g = 0f, b = 0f;
                for(int sy = 0; sy < n; sy++)
                {
                    for(int sx = 0; sx < n; sx++)
                    {
                        float x = (px + (sx + 0.5f) / n) / scale;
                        float y = (py + (sy + 0.5f) / n) / scale;
                        uint c = standing ? Standing(x, y) : Sliding(x, y);
                        if(c == 0)
                            continue;

                        a += 1f;
                        r += (c >> 16) & 0xFF;
                        g += (c >> 8) & 0xFF;
                        b += c & 0xFF;
                    }
                }

                if(a == 0f)
                    continue;

                float samples = n * n;
                uint alpha = (uint)(a / samples * 255f);
                pixels[py * width + px] = (alpha << 24) | ((uint)(r / a) << 16) | ((uint)(g / a) << 8) | (uint)(b / a);
            }
        }

        return pixels;
    }

    static readonly uint Dark = Rgb(40, 46, 66);
    static readonly uint Wing = Rgb(66, 74, 100);
    static readonly uint Rim = Rgb(206, 214, 230);   // pale outline, so the dark body shows up on a dark wallpaper
    static readonly uint White = Rgb(246, 248, 252);
    static readonly uint Orange = Rgb(246, 158, 38);
    static readonly uint Eye = Rgb(18, 20, 28);

    static uint Rgb(int r, int g, int b)
    {
        return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    }

    // True inside an oval centred on (cx, cy) that reaches rx sideways and ry up and down.
    static bool Oval(float x, float y, float cx, float cy, float rx, float ry)
    {
        float dx = (x - cx) / rx;
        float dy = (y - cy) / ry;

        return dx * dx + dy * dy <= 1f;
    }

    // True inside the triangle with the three given corners.
    static bool Triangle(float x, float y, float ax, float ay, float bx, float by, float cx, float cy)
    {
        float d1 = (x - bx) * (ay - by) - (ax - bx) * (y - by);
        float d2 = (x - cx) * (by - cy) - (bx - cx) * (y - cy);
        float d3 = (x - ax) * (cy - ay) - (cx - ax) * (y - ay);
        bool negative = d1 < 0f || d2 < 0f || d3 < 0f;
        bool positive = d1 > 0f || d2 > 0f || d3 > 0f;

        return !(negative && positive);
    }

    // Standing pose on a 16 x 22 grid. Front-most shapes come first.
    static uint Standing(float x, float y)
    {
        if(Oval(x, y, 10.7f, 5.0f, 0.75f, 0.75f))
            return Eye;
        if(Triangle(x, y, 12.4f, 5.4f, 15.8f, 6.7f, 12.4f, 7.9f))
            return Orange;
        if(Oval(x, y, 10.2f, 5.9f, 2.7f, 2.5f))
            return White;
        if(Oval(x, y, 6.2f, 21.1f, 2.5f, 0.9f) || Oval(x, y, 10.6f, 21.1f, 2.5f, 0.9f))
            return Orange;
        if(Oval(x, y, 4.4f, 13f, 1.5f, 5f))
            return Wing;
        if(Oval(x, y, 9.2f, 14f, 4.3f, 6.4f))
            return White;
        if(Oval(x, y, 8.6f, 5.6f, 4.7f, 4.7f))
            return Dark;
        if(Oval(x, y, 8f, 13f, 6f, 8.2f))
            return Dark;
        if(Oval(x, y, 8.6f, 5.6f, 5.3f, 5.3f) || Oval(x, y, 8f, 13f, 6.6f, 8.8f) || Oval(x, y, 4.4f, 13f, 2.1f, 5.6f))
            return Rim;

        return 0;
    }

    // Belly-sliding pose on a 26 x 12 grid, head first.
    static uint Sliding(float x, float y)
    {
        if(Oval(x, y, 22.6f, 5.2f, 0.7f, 0.7f))
            return Eye;
        if(Triangle(x, y, 24.3f, 5.6f, 26f, 6.6f, 24.3f, 7.6f))
            return Orange;
        if(Oval(x, y, 22.2f, 6.2f, 2.2f, 1.9f))
            return White;
        if(Oval(x, y, 1.9f, 8.2f, 1.9f, 0.9f))
            return Orange;
        if(Oval(x, y, 10.5f, 5f, 4.6f, 1.2f))
            return Wing;
        if(Oval(x, y, 12.5f, 9.6f, 8.6f, 2.2f))
            return White;
        if(Oval(x, y, 21f, 6f, 3.9f, 3.9f))
            return Dark;
        if(Oval(x, y, 12f, 7.2f, 10f, 4.6f))
            return Dark;
        if(Oval(x, y, 21f, 6f, 4.5f, 4.5f) || Oval(x, y, 12f, 7.2f, 10.6f, 5.2f))
            return Rim;

        return 0;
    }
}
