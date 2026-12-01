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

    // The moving poses share one canvas. PoseAnchor is where the penguin's feet meet the ground on it.
    public const float PoseWidth = 36f;
    public const float PoseHeight = 28f;
    public const float PoseAnchor = 15f;
    public const int WalkFrames = 4;
    public const int RunFrames = 6;
    public const int DiveFrames = 3;
    public const int FallFrames = 3;

    // Where each group of frames starts in the list that BuildPoses returns.
    public const int RunStart = WalkFrames;
    public const int DiveStart = RunStart + RunFrames;
    public const int SpreadFrame = DiveStart + DiveFrames;
    public const int FallStart = SpreadFrame + 1;

    public static uint[] BuildStanding(float scale, out int width, out int height)
    {
        return Rasterize(StandWidth, StandHeight, scale * Size, Standing, out width, out height);
    }

    public static uint[] BuildSliding(float scale, out int width, out int height)
    {
        return Rasterize(SlideWidth, SlideHeight, scale * Size, Sliding, out width, out height);
    }

    // Every moving frame, in order: walking, running, diving forward onto its belly, then the finish,
    // where it throws its flippers wide and topples over backwards.
    public static uint[][] BuildPoses(float scale, out int width, out int height)
    {
        width = 0;
        height = 0;
        List<uint[]> frames = new();

        // Walking: upright, small steps, rocking a little.
        for(int i = 0; i < WalkFrames; i++)
        {
            float phase = MathF.Tau * i / WalkFrames;
            float tilt = 2f + 5f * MathF.Sin(phase);
            float wing = 8f * MathF.Sin(phase);
            frames.Add(Rasterize(PoseWidth, PoseHeight, scale * Size, (x, y) => Pose(x, y, tilt, phase, 2f, 0.9f, wing, false), out width, out height));
        }

        // Running: leaning into it, long strides, flippers swept back.
        for(int i = 0; i < RunFrames; i++)
        {
            float phase = MathF.Tau * i / RunFrames;
            float wing = 55f + 12f * MathF.Sin(phase);
            frames.Add(Rasterize(PoseWidth, PoseHeight, scale * Size, (x, y) => Pose(x, y, 24f, phase, 4.6f, 2.8f, wing, false), out width, out height));
        }

        // Diving: tipping from a lean to flat out.
        float[] tilts = { 45f, 64f, 82f };
        for(int i = 0; i < DiveFrames; i++)
        {
            float tilt = tilts[i];
            frames.Add(Rasterize(PoseWidth, PoseHeight, scale * Size, (x, y) => Pose(x, y, tilt, 0f, 0f, 0f, 70f, true), out width, out height));
        }

        // Flippers flung wide, standing tall.
        frames.Add(Rasterize(PoseWidth, PoseHeight, scale * Size, (x, y) => Pose(x, y, 0f, 0f, 0f, 0f, 115f, true, 115f), out width, out height));

        // Toppling backwards, flippers still out and feet coming up off the ground.
        float[] falls = { -28f, -58f, -86f };
        for(int i = 0; i < FallFrames; i++)
        {
            float tilt = falls[i];
            frames.Add(Rasterize(PoseWidth, PoseHeight, scale * Size, (x, y) => Pose(x, y, tilt, 0f, 0f, 0f, 125f, true, 125f), out width, out height));
        }

        return frames.ToArray();
    }

    // Returns a picture as pixels in the form the overlay uses. "sample" gives the colour at a point of the grid.
    static uint[] Rasterize(float gridWidth, float gridHeight, float scale, Func<float, float, uint> sample, out int width, out int height)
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
                        uint c = sample((px + (sx + 0.5f) / n) / scale, (py + (sy + 0.5f) / n) / scale);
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

    // Standing pose on a 16 x 22 grid: the body with its feet planted side by side.
    static uint Standing(float x, float y)
    {
        if(Oval(x, y, 6.2f, 21.1f, 2.5f, 0.9f) || Oval(x, y, 10.6f, 21.1f, 2.5f, 0.9f))
            return Orange;

        return Body(x, y, 0f);
    }

    // The penguin without its feet, on the same 16 x 22 grid. Front-most shapes come first.
    // "wing" is how far the near flipper is swept back, in degrees. "farWing" raises the flipper on the
    // far side out in front by that many degrees; 0 leaves it tucked out of sight behind the body.
    static uint Body(float x, float y, float wing, float farWing = 0f)
    {
        if(Oval(x, y, 10.7f, 5.0f, 0.75f, 0.75f))
            return Eye;
        if(Triangle(x, y, 12.4f, 5.4f, 15.8f, 6.7f, 12.4f, 7.9f))
            return Orange;
        if(Oval(x, y, 10.2f, 5.9f, 2.7f, 2.5f))
            return White;

        // The flipper hangs from the shoulder and swings about it.
        float radians = wing * MathF.PI / 180f;
        float wx = x - 4.6f;
        float wy = y - 9f;
        float fx = wx * MathF.Cos(radians) + wy * MathF.Sin(radians);
        float fy = -wx * MathF.Sin(radians) + wy * MathF.Cos(radians);
        if(Oval(fx, fy, 0f, 4f, 1.5f, 5f))
            return Wing;
        if(wing != 0f && Oval(fx, fy, 0f, 4f, 2.1f, 5.6f))
            return Rim;

        if(Oval(x, y, 9.2f, 14f, 4.3f, 6.4f))
            return White;
        if(Oval(x, y, 8.6f, 5.6f, 4.7f, 4.7f))
            return Dark;
        if(Oval(x, y, 8f, 13f, 6f, 8.2f))
            return Dark;

        // The far flipper is behind the body, so only the part sticking out past it shows.
        float gx = 0f, gy = 100f;
        if(farWing != 0f)
        {
            float far = -farWing * MathF.PI / 180f;
            float vx = x - 11.6f;
            float vy = y - 9.5f;
            gx = vx * MathF.Cos(far) + vy * MathF.Sin(far);
            gy = -vx * MathF.Sin(far) + vy * MathF.Cos(far);
            if(Oval(gx, gy, 0f, 4f, 1.5f, 5f))
                return Wing;
        }

        if(Oval(x, y, 8.6f, 5.6f, 5.3f, 5.3f) || Oval(x, y, 8f, 13f, 6.6f, 8.8f) || Oval(fx, fy, 0f, 4f, 2.1f, 5.6f) || Oval(gx, gy, 0f, 4f, 2.1f, 5.6f))
            return Rim;

        return 0;
    }

    // One frame of movement on the 36 x 28 pose canvas. The body is tipped forward by "tilt" degrees about
    // its hips. With free feet, "phase" says where in the step it is, "stride" how far each foot reaches
    // and "lift" how high it comes off the ground. In a dive the feet stay attached and trail behind.
    static uint Pose(float x, float y, float tilt, float phase, float stride, float lift, float wing, bool feetAttached, float farWing = 0f)
    {
        if(!feetAttached)
        {
            for(int i = 0; i < 2; i++)
            {
                float step = phase + i * MathF.PI;
                float footX = PoseAnchor + 0.3f + MathF.Sin(step) * stride;
                float footY = 27.1f - MathF.Max(0f, MathF.Cos(step)) * lift;
                if(Oval(x, y, footX, footY, 2.5f, 0.9f))
                    return Orange;
            }
        }

        // Turn the point back by the tilt, which gives where it falls on the upright body.
        float radians = tilt * MathF.PI / 180f;
        float dx = x - PoseAnchor;
        float dy = y - 21f;
        float bx = 8f + dx * MathF.Cos(radians) + dy * MathF.Sin(radians);
        float by = 15f - dx * MathF.Sin(radians) + dy * MathF.Cos(radians);

        if(feetAttached && (Oval(bx, by, 6.2f, 21.1f, 2.5f, 0.9f) || Oval(bx, by, 10.6f, 21.1f, 2.5f, 0.9f)))
            return Orange;

        return Body(bx, by, wing, farWing);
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
