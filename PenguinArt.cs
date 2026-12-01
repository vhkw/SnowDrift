namespace SnowDrift;

// One painted piece of the penguin: its head, its body, a flipper and so on.
internal sealed class PenguinPart
{
    public uint[] Pixels = Array.Empty<uint>();   // colour already multiplied by transparency
    public int Width, Height;
    public float PivotX, PivotY;                  // the point in the picture that the piece turns about
    public float Reach;                           // how far the picture's farthest corner is from that point
}

// The full set of pieces. The "rim" pieces are pale, slightly larger copies drawn underneath, which
// give the dark penguin an outline so it shows up on a dark wallpaper.
internal sealed class PenguinParts
{
    public PenguinPart Body = new(), BodyRim = new();
    public PenguinPart Head = new(), HeadBlink = new(), HeadRim = new();
    public PenguinPart Flipper = new(), FlipperRim = new();
    public PenguinPart Foot = new(), Tail = new();
}

// Paints the penguin as separate pieces, once, at whatever size the screen's scaling needs. The pieces
// are then moved and turned every frame like a jointed puppet (see PenguinRig), which is what lets it
// move by tiny amounts instead of jumping between whole pictures. Everything faces right; the overlay
// mirrors it when the penguin heads left.
internal static class PenguinArt
{
    // How much bigger than its design grid the penguin is drawn.
    public const float Size = 1.4f;

    // How long it is lying on its belly, and how tall standing up, in grid units.
    public const float SlideWidth = 26f;
    public const float Height = 22f;

    // Where the joints are, measured from the hips on an upright penguin (x forward, y down).
    public const float HipHeight = 6.2f;                                // hips above the soles of its feet
    public const float NeckX = 0.4f, NeckY = -6.8f;
    public const float NearShoulderX = -3.4f, NearShoulderY = -6f;
    public const float FarShoulderX = 3.6f, FarShoulderY = -5.5f;
    public const float TailX = -3.1f, TailY = 4f;
    public const float BackFootX = -1.8f, FrontFootX = 2.6f, FootY = 6.1f;

    static readonly uint Dark = Rgb(40, 46, 66);
    static readonly uint Wing = Rgb(66, 74, 100);
    static readonly uint Rim = Rgb(206, 214, 230);
    static readonly uint White = Rgb(246, 248, 252);
    static readonly uint Orange = Rgb(246, 158, 38);
    static readonly uint Eye = Rgb(18, 20, 28);

    // The shapes below are laid out on a 16 x 22 grid with the hips at (8, 15).
    public static PenguinParts Build(float scale)
    {
        float dots = scale * Size;   // screen pixels per grid unit
        PenguinParts p = new PenguinParts();

        p.Body = Paint(1f, 3.6f, 15f, 22.2f, 8f, 15f, dots, (x, y) =>
            Oval(x, y, 9.2f, 14f, 4.3f, 6.4f) ? White : Oval(x, y, 8f, 13f, 6f, 8.2f) ? Dark : 0);
        p.BodyRim = Paint(1f, 3.6f, 15f, 22.2f, 8f, 15f, dots, (x, y) =>
            Oval(x, y, 8f, 13f, 6.6f, 8.8f) ? Rim : 0);

        p.Head = Paint(3f, 0f, 16.2f, 11.2f, 8.4f, 8.2f, dots, (x, y) => HeadAt(x, y, false));
        p.HeadBlink = Paint(3f, 0f, 16.2f, 11.2f, 8.4f, 8.2f, dots, (x, y) => HeadAt(x, y, true));
        p.HeadRim = Paint(3f, 0f, 16.2f, 11.2f, 8.4f, 8.2f, dots, (x, y) =>
            Oval(x, y, 8.6f, 5.6f, 5.3f, 5.3f) ? Rim : 0);

        // A flipper hangs straight down from its shoulder, which is its turning point.
        p.Flipper = Paint(-2.4f, -1.8f, 2.4f, 9.9f, 0f, 0f, dots, (x, y) =>
            Oval(x, y, 0f, 4f, 1.5f, 5f) ? Wing : 0);
        p.FlipperRim = Paint(-2.4f, -1.8f, 2.4f, 9.9f, 0f, 0f, dots, (x, y) =>
            Oval(x, y, 0f, 4f, 2.1f, 5.6f) ? Rim : 0);

        p.Foot = Paint(-2.8f, -1.2f, 2.8f, 1.2f, 0f, 0f, dots, (x, y) =>
            Oval(x, y, 0f, 0f, 2.5f, 0.9f) ? Orange : 0);

        // A stubby tail at the bottom of its back.
        p.Tail = Paint(0.8f, 16.8f, 6f, 21.4f, 4.9f, 19f, dots, (x, y) =>
            Triangle(x, y, 4.4f, 17.2f, 5.4f, 20.6f, 1.2f, 21f) ? Dark : 0);

        return p;
    }

    static uint HeadAt(float x, float y, bool blinking)
    {
        // Open, the eye is a dot. Shut, it is a short line.
        if(blinking ? Oval(x, y, 10.7f, 5.1f, 0.95f, 0.3f) : Oval(x, y, 10.7f, 5f, 0.75f, 0.75f))
            return Eye;
        if(Triangle(x, y, 12.4f, 5.4f, 15.8f, 6.7f, 12.4f, 7.9f))
            return Orange;
        if(Oval(x, y, 10.2f, 5.9f, 2.7f, 2.5f))
            return White;
        if(Oval(x, y, 8.6f, 5.6f, 4.7f, 4.7f))
            return Dark;

        return 0;
    }

    // Paints the part of the grid between the given edges. "sample" gives the colour at a point of the
    // grid, or 0 for empty space. (pivotX, pivotY) is the grid point the finished piece will turn about.
    internal static PenguinPart Paint(float left, float top, float right, float bottom, float pivotX, float pivotY, float dots, Func<float, float, uint> sample)
    {
        PenguinPart part = new PenguinPart();
        part.Width = (int)MathF.Ceiling((right - left) * dots);
        part.Height = (int)MathF.Ceiling((bottom - top) * dots);
        part.PivotX = (pivotX - left) * dots;
        part.PivotY = (pivotY - top) * dots;
        part.Pixels = new uint[part.Width * part.Height];

        float farX = MathF.Max(part.PivotX, part.Width - part.PivotX);
        float farY = MathF.Max(part.PivotY, part.Height - part.PivotY);
        part.Reach = MathF.Sqrt(farX * farX + farY * farY);

        // Each pixel is sampled at 16 points and averaged, which is what gives the shapes smooth edges.
        const int n = 4;
        const float samples = n * n;
        for(int py = 0; py < part.Height; py++)
        {
            for(int px = 0; px < part.Width; px++)
            {
                float a = 0f, r = 0f, g = 0f, b = 0f;
                for(int sy = 0; sy < n; sy++)
                {
                    for(int sx = 0; sx < n; sx++)
                    {
                        uint c = sample(left + (px + (sx + 0.5f) / n) / dots, top + (py + (sy + 0.5f) / n) / dots);
                        if(c == 0)
                            continue;

                        a += 1f;
                        r += (c >> 16) & 0xFF;
                        g += (c >> 8) & 0xFF;
                        b += c & 0xFF;
                    }
                }

                if(a > 0f)
                    part.Pixels[py * part.Width + px] = ((uint)(a / samples * 255f) << 24) | ((uint)(r / samples) << 16) | ((uint)(g / samples) << 8) | (uint)(b / samples);
            }
        }

        return part;
    }

    internal static uint Rgb(int r, int g, int b)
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
}
