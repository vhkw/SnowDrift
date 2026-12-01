namespace SnowDrift;

// Draws the penguin that clears the tops of windows. It is described as simple shapes on a small grid
// and painted at whatever size the screen's scaling needs, so it stays sharp on any monitor and needs
// no image files. Every frame of every movement is painted once, up front; the overlay then just picks
// the right one. All frames face right, and the overlay mirrors them when the penguin heads left.
internal static class PenguinArt
{
    // How much bigger than its grid the penguin is drawn.
    public const float Size = 1.4f;

    // The upright picture used while it rises out of the snow.
    public const float StandWidth = 16f;
    public const float StandHeight = 22f;

    // The belly-slide pictures.
    public const float SlideWidth = 26f;
    public const float SlideHeight = 13f;
    public const int SlideFrames = 4;

    // Every other movement shares one canvas. PoseAnchor is where its feet meet the ground on it.
    public const float PoseWidth = 36f;
    public const float PoseHeight = 28f;
    public const float PoseAnchor = 15f;

    // How many frames each movement has, and where each group starts in the list BuildPoses returns.
    public const int WalkFrames = 8;
    public const int RunFrames = 10;        // there are two sets of these: an easy jog and a flat-out sprint
    public const int DiveFrames = 6;
    public const int SpreadFrames = 3;
    public const int FallFrames = 6;
    public const int WalkStart = 0;
    public const int JogStart = WalkStart + WalkFrames;
    public const int SprintStart = JogStart + RunFrames;
    public const int CrouchFrame = SprintStart + RunFrames;
    public const int DiveStart = CrouchFrame + 1;
    public const int SpreadStart = DiveStart + DiveFrames;
    public const int FallStart = SpreadStart + SpreadFrames;

    // Everything that describes one frame of the penguin on its feet or in the air.
    struct Stance
    {
        public float Tilt;          // degrees the body is tipped forward about its hips (negative = backward)
        public float Phase;         // where in the step it is
        public float Stride;        // how far each foot reaches
        public float Lift;          // how high a foot comes off the ground
        public float Wing;          // degrees the near flipper is swept back
        public float FarWing;       // degrees the far flipper is raised in front (0 = tucked away)
        public float Stretch;       // 1 = normal; below 1 it squashes down and widens, above 1 it stretches up
        public bool FeetAttached;   // true in the air, where the feet go with the body instead of staying on the ground

        // Worked out once per frame by Ready, so the painting does not repeat the same sums for every dot.
        public float TiltCos, TiltSin, WingCos, WingSin, FarCos, FarSin;
        public float FootX0, FootY0, FootX1, FootY1;
    }

    static Stance Ready(Stance s)
    {
        const float degrees = MathF.PI / 180f;
        s.TiltCos = MathF.Cos(s.Tilt * degrees);
        s.TiltSin = MathF.Sin(s.Tilt * degrees);
        s.WingCos = MathF.Cos(s.Wing * degrees);
        s.WingSin = MathF.Sin(s.Wing * degrees);
        s.FarCos = MathF.Cos(-s.FarWing * degrees);
        s.FarSin = MathF.Sin(-s.FarWing * degrees);

        // Feet on the ground take turns: one swings forward through the air while the other pushes back.
        s.FootX0 = PoseAnchor + 0.3f + MathF.Sin(s.Phase) * s.Stride;
        s.FootY0 = 27.1f - MathF.Max(0f, MathF.Cos(s.Phase)) * s.Lift;
        s.FootX1 = PoseAnchor + 0.3f + MathF.Sin(s.Phase + MathF.PI) * s.Stride;
        s.FootY1 = 27.1f - MathF.Max(0f, MathF.Cos(s.Phase + MathF.PI)) * s.Lift;

        return s;
    }

    static readonly Stance Upright = Ready(new Stance { Stretch = 1f });

    public static uint[] BuildStanding(float scale, out int width, out int height)
    {
        return Rasterize(StandWidth, StandHeight, scale * Size, Standing, out width, out height);
    }

    // The belly-slide, with the flipper paddling and the feet fluttering from frame to frame.
    public static uint[][] BuildSlides(float scale, out int width, out int height)
    {
        width = 0;
        height = 0;
        float[] wings = { 0f, 18f, 32f, 14f };
        float[] kicks = { 0f, -0.7f, 0f, 0.7f };
        uint[][] frames = new uint[SlideFrames][];

        for(int i = 0; i < SlideFrames; i++)
        {
            bool raised = wings[i] != 0f;
            float cos = MathF.Cos(wings[i] * MathF.PI / 180f);
            float sin = MathF.Sin(wings[i] * MathF.PI / 180f);
            float kick = kicks[i];
            frames[i] = Rasterize(SlideWidth, SlideHeight, scale * Size, (x, y) => Sliding(x, y, raised, cos, sin, kick), out width, out height);
        }

        return frames;
    }

    // Every frame on the shared canvas, in the order given by the ...Start constants above.
    public static uint[][] BuildPoses(float scale, out int width, out int height)
    {
        List<Stance> stances = new();

        // Walking: upright, rocking from foot to foot, flippers held a little way out and swinging.
        for(int i = 0; i < WalkFrames; i++)
        {
            float phase = MathF.Tau * i / WalkFrames;
            Stance s = default;
            s.Tilt = 1f + 6f * MathF.Sin(phase);
            s.Phase = phase;
            s.Stride = 2.2f;
            s.Lift = 1f;
            s.Wing = 14f - 10f * MathF.Sin(phase);
            s.Stretch = 1f + 0.03f * MathF.Cos(2f * phase);
            stances.Add(s);
        }

        // Running, first at a jog and then flat out: more lean, longer strides, flippers further back,
        // and the body bobbing down as each foot lands.
        for(int set = 0; set < 2; set++)
        {
            for(int i = 0; i < RunFrames; i++)
            {
                float phase = MathF.Tau * i / RunFrames;
                Stance s = default;
                s.Tilt = (set == 0 ? 14f : 26f) + 3f * MathF.Sin(2f * phase);
                s.Phase = phase;
                s.Stride = set == 0 ? 3.6f : 4.8f;
                s.Lift = set == 0 ? 2f : 3f;
                s.Wing = (set == 0 ? 40f : 62f) + 17f * MathF.Sin(phase);
                s.Stretch = 1f + (set == 0 ? 0.04f : 0.05f) * MathF.Cos(2f * phase);
                stances.Add(s);
            }
        }

        // Crouching for a moment before the leap.
        Stance crouch = default;
        crouch.Tilt = 20f;
        crouch.Stride = 1.5f;
        crouch.Wing = 32f;
        crouch.Stretch = 0.84f;
        stances.Add(crouch);

        // Diving: stretched out as it leaves the ground, tipping over until it is flat.
        for(int i = 0; i < DiveFrames; i++)
        {
            float along = i / (float)(DiveFrames - 1);
            Stance s = default;
            s.Tilt = 34f + 52f * along * (2f - along);
            s.Wing = 22f + 56f * along;
            s.Stretch = 1.07f - 0.07f * along;
            s.FeetAttached = true;
            stances.Add(s);
        }

        // Raising both flippers wide.
        float[] spreads = { 42f, 82f, 115f };
        for(int i = 0; i < SpreadFrames; i++)
        {
            Stance s = default;
            s.Tilt = -3f;
            s.Wing = spreads[i];
            s.FarWing = spreads[i];
            s.Stretch = 1.03f;
            s.FeetAttached = true;
            stances.Add(s);
        }

        // Toppling over backwards, slowly at first and then quickly, flippers out and feet in the air.
        for(int i = 0; i < FallFrames; i++)
        {
            float along = (i + 1) / (float)FallFrames;
            Stance s = default;
            s.Tilt = -86f * MathF.Pow(along, 1.6f);
            s.Wing = 125f;
            s.FarWing = 125f;
            s.Stretch = 1f;
            s.FeetAttached = true;
            stances.Add(s);
        }

        width = 0;
        height = 0;
        uint[][] frames = new uint[stances.Count][];
        for(int i = 0; i < frames.Length; i++)
        {
            Stance s = Ready(stances[i]);
            frames[i] = Rasterize(PoseWidth, PoseHeight, scale * Size, (x, y) => Pose(x, y, s), out width, out height);
        }

        return frames;
    }

    // Returns a picture as pixels in the form the overlay uses. "sample" gives the colour at a point of the grid.
    static uint[] Rasterize(float gridWidth, float gridHeight, float scale, Func<float, float, uint> sample, out int width, out int height)
    {
        width = (int)MathF.Ceiling(gridWidth * scale);
        height = (int)MathF.Ceiling(gridHeight * scale);
        uint[] pixels = new uint[width * height];

        // Each pixel is sampled at 16 points and averaged, which is what gives the shapes smooth edges.
        // A pixel that is empty at nine points spread across it is skipped, which saves most of the work.
        const int n = 4;
        for(int py = 0; py < height; py++)
        {
            for(int px = 0; px < width; px++)
            {
                bool empty = true;
                for(int cy = 0; cy <= 2 && empty; cy++)
                {
                    for(int cx = 0; cx <= 2 && empty; cx++)
                        empty = sample((px + cx / 2f) / scale, (py + cy / 2f) / scale) == 0;
                }

                if(empty)
                    continue;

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

        return Body(x, y, Upright);
    }

    // The penguin without its feet, on the same 16 x 22 grid. Front-most shapes come first.
    // The stance says how far the near flipper is swept back, and whether the flipper on the far side
    // is raised out in front or left tucked out of sight behind the body.
    static uint Body(float x, float y, in Stance s)
    {
        if(Oval(x, y, 10.7f, 5.0f, 0.75f, 0.75f))
            return Eye;
        if(Triangle(x, y, 12.4f, 5.4f, 15.8f, 6.7f, 12.4f, 7.9f))
            return Orange;
        if(Oval(x, y, 10.2f, 5.9f, 2.7f, 2.5f))
            return White;

        // The flipper hangs from the shoulder and swings about it.
        float wx = x - 4.6f;
        float wy = y - 9f;
        float fx = wx * s.WingCos + wy * s.WingSin;
        float fy = -wx * s.WingSin + wy * s.WingCos;
        if(Oval(fx, fy, 0f, 4f, 1.5f, 5f))
            return Wing;
        if(s.Wing != 0f && Oval(fx, fy, 0f, 4f, 2.1f, 5.6f))
            return Rim;

        if(Oval(x, y, 9.2f, 14f, 4.3f, 6.4f))
            return White;
        if(Oval(x, y, 8.6f, 5.6f, 4.7f, 4.7f))
            return Dark;
        if(Oval(x, y, 8f, 13f, 6f, 8.2f))
            return Dark;

        // The far flipper is behind the body, so only the part sticking out past it shows.
        float gx = 0f, gy = 100f;
        if(s.FarWing != 0f)
        {
            float vx = x - 11.6f;
            float vy = y - 9.5f;
            gx = vx * s.FarCos + vy * s.FarSin;
            gy = -vx * s.FarSin + vy * s.FarCos;
            if(Oval(gx, gy, 0f, 4f, 1.5f, 5f))
                return Wing;
        }

        if(Oval(x, y, 8.6f, 5.6f, 5.3f, 5.3f) || Oval(x, y, 8f, 13f, 6.6f, 8.8f) || Oval(fx, fy, 0f, 4f, 2.1f, 5.6f) || Oval(gx, gy, 0f, 4f, 2.1f, 5.6f))
            return Rim;

        return 0;
    }

    // One frame on the 36 x 28 pose canvas.
    static uint Pose(float x, float y, in Stance s)
    {
        if(!s.FeetAttached && (Oval(x, y, s.FootX0, s.FootY0, 2.5f, 0.9f) || Oval(x, y, s.FootX1, s.FootY1, 2.5f, 0.9f)))
            return Orange;

        // Turn the point back by the tilt, which gives where it falls on the upright body.
        float dx = x - PoseAnchor;
        float dy = y - 21f;
        float bx = 8f + dx * s.TiltCos + dy * s.TiltSin;
        float by = 15f - dx * s.TiltSin + dy * s.TiltCos;

        // Squash or stretch about the soles of its feet, keeping its bulk the same.
        if(s.Stretch != 1f)
        {
            by = 21.2f - (21.2f - by) / s.Stretch;
            bx = 8f + (bx - 8f) * s.Stretch;
        }

        if(s.FeetAttached && (Oval(bx, by, 6.2f, 21.1f, 2.5f, 0.9f) || Oval(bx, by, 10.6f, 21.1f, 2.5f, 0.9f)))
            return Orange;

        return Body(bx, by, s);
    }

    // Belly-sliding pose on a 26 x 13 grid, head first. The flipper is lifted off its back by the angle
    // whose cosine and sine are given ("raised" says whether it is lifted at all), and "kick" moves its
    // trailing feet up or down.
    static uint Sliding(float x, float y, bool raised, float cos, float sin, float kick)
    {
        // The whole picture sits one row lower than the grid's top, leaving headroom for the raised flipper.
        y -= 1f;

        if(Oval(x, y, 22.6f, 5.2f, 0.7f, 0.7f))
            return Eye;
        if(Triangle(x, y, 24.3f, 5.6f, 26f, 6.6f, 24.3f, 7.6f))
            return Orange;
        if(Oval(x, y, 22.2f, 6.2f, 2.2f, 1.9f))
            return White;
        if(Oval(x, y, 1.9f, 8.2f + kick, 1.9f, 0.9f))
            return Orange;

        // The flipper is hinged at the shoulder and trails back along the body.
        float dx = x - 14.8f;
        float dy = y - 5.4f;
        float fx = dx * cos + dy * sin;
        float fy = -dx * sin + dy * cos;
        if(Oval(fx, fy, -4.3f, 0f, 4.6f, 1.2f))
            return Wing;
        if(raised && Oval(fx, fy, -4.3f, 0f, 5.2f, 1.8f) && !Oval(x, y, 12f, 7.2f, 10f, 4.6f))
            return Rim;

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
