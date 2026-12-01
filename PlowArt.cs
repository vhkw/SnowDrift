namespace SnowDrift;

// Draws the little snowplow: a white car with a plow blade on its nose and a flashing light on its roof. It is described as simple shapes on a 77 x 31 grid and painted at
// whatever size the screen's scaling needs, so it stays sharp on any monitor and needs no image file.
// It faces right; the overlay mirrors it when it drives left.
internal static class PlowArt
{
    public const float Width = 77f;
    public const float Height = 31f;

    // Returns the plow as pixels in the form the overlay uses (colour already multiplied by transparency).
    // "readsLeft" paints the lettering on the door back to front, for the copy that the overlay mirrors
    // when the plow drives left. Mirrored a second time on screen, the lettering reads the right way round.
    //
    // "turn" is how far round the wheels are, from 0 up to 1, where 1 brings the next spoke to where
    // this one started. A run of pictures with "turn" stepping up is what makes the wheels spin.
    // "lit" is whether the warning light on the roof is in the bright half of its flash.
    //
    // Only the wheels and the light differ from one picture to the next, so when a finished picture is
    // passed in as "basis", everything else is copied from it instead of being painted again.
    public static uint[] Build(float scale, out int width, out int height, bool readsLeft = false, float turn = 0f, bool lit = false, uint[]? basis = null)
    {
        _lit = lit;
        _backward = readsLeft;
        _turn = turn;
        width = (int)MathF.Ceiling(Width * scale);
        height = (int)MathF.Ceiling(Height * scale);
        uint[] pixels = new uint[width * height];

        // Each pixel is sampled at 16 points and averaged, which is what gives the shapes smooth edges.
        const int n = 4;
        for(int py = 0; py < height; py++)
        {
            for(int px = 0; px < width; px++)
            {
                if(basis != null && !Changes((px + 0.5f) / scale, (py + 0.5f) / scale))
                {
                    pixels[py * width + px] = basis[py * width + px];
                    continue;
                }

                float a = 0f, r = 0f, g = 0f, b = 0f;
                for(int sy = 0; sy < n; sy++)
                {
                    for(int sx = 0; sx < n; sx++)
                    {
                        uint c = Sample((px + (sx + 0.5f) / n) / scale, (py + (sy + 0.5f) / n) / scale);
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
                pixels[py * width + px] = (alpha << 24) | ((uint)(r / samples) << 16) | ((uint)(g / samples) << 8) | (uint)(b / samples);
            }
        }

        return pixels;
    }

    // Whether a point of the grid is somewhere that differs between pictures: a wheel, or the light and its rays.
    static bool Changes(float x, float y)
    {
        if(y >= 20.5f)
            return MathF.Abs(x - RearWheelX) <= 6f || MathF.Abs(x - FrontWheelX) <= 6f;

        return y <= 9.5f && x >= 22.5f && x <= 35.5f;
    }

    static bool _backward;
    static float _turn;
    static bool _lit;

    // How many pictures make up one spoke's worth of turning.
    public const int Frames = 8;

    static uint Rgb(int r, int g, int b)
    {
        return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    }

    static bool Box(float x, float y, float left, float top, float right, float bottom, float radius = 0f)
    {
        if(x < left || x > right || y < top || y > bottom)
            return false;
        if(radius <= 0f)
            return true;

        // Round the corners: inside the corner squares, only points within the corner circle count.
        float cx = Math.Clamp(x, left + radius, right - radius);
        float cy = Math.Clamp(y, top + radius, bottom - radius);

        return (x - cx) * (x - cx) + (y - cy) * (y - cy) <= radius * radius;
    }

    static float Distance(float x, float y, float cx, float cy)
    {
        return MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
    }

    // How far a point is from the straight line between two others.
    static float Stroke(float x, float y, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float along = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);

        return Distance(x, y, ax + dx * along, ay + dy * along);
    }

    // The company's logo on the doors, like a vinyl decal: the letters VHKW in teal, then the red
    // hibiscus flower with its yellow stamen. Returns 0 where the decal leaves the paint showing.
    static uint Decal(float x, float y)
    {
        // (The decal was laid out for an earlier car; this slides it to the middle of this one's doors.)
        x -= 4.4f;
        y -= 4.3f;
        if(x < 18f || x > 37.6f || y < 13.9f || y > 18.9f)
            return 0;

        if(_backward)
            x = 55.6f - x;

        const float top = 14.5f, bottom = 18.3f, middle = 16.4f, pen = 0.42f;
        uint teal = Rgb(22, 160, 176);

        // V
        if(Stroke(x, y, 18.7f, top, 20f, bottom) <= pen || Stroke(x, y, 21.3f, top, 20f, bottom) <= pen)
            return teal;

        // H
        if(Stroke(x, y, 22.3f, top, 22.3f, bottom) <= pen || Stroke(x, y, 24.5f, top, 24.5f, bottom) <= pen || Stroke(x, y, 22.3f, middle, 24.5f, middle) <= pen * 0.8f)
            return teal;

        // K
        if(Stroke(x, y, 25.6f, top, 25.6f, bottom) <= pen || Stroke(x, y, 27.7f, top, 25.8f, middle) <= pen || Stroke(x, y, 26.3f, middle - 0.3f, 27.9f, bottom) <= pen)
            return teal;

        // W
        if(Stroke(x, y, 28.7f, top, 29.7f, bottom) <= pen || Stroke(x, y, 29.7f, bottom, 30.7f, top + 0.9f) <= pen
            || Stroke(x, y, 30.7f, top + 0.9f, 31.7f, bottom) <= pen || Stroke(x, y, 31.7f, bottom, 32.7f, top) <= pen)
            return teal;

        // The flower's stamen: a yellow sweep from its middle up and out past the petals.
        if(Stroke(x, y, 35.1f, 16.7f, 36.8f, 14.5f) <= 0.28f)
            return Rgb(255, 206, 0);

        // Five rounded petals.
        float fx = x - 34.9f, fy = y - 16.5f;
        float reach = 2.05f * (0.6f + 0.4f * MathF.Abs(MathF.Cos(2.5f * (MathF.Atan2(fy, fx) + 0.35f))));
        if(fx * fx + fy * fy <= reach * reach)
            return Rgb(208, 42, 82);

        return 0;
    }

    // The car is the one from the owner's own sketch, as redrawn cleanly from it. Its outline and
    // details are kept below as the corner points of that drawing, in the drawing's own measurements
    // (where it faced left); In() and Edge() turn a point of our grid into those measurements first.
    static readonly float[] BodyX = { 90, 100, 120, 270, 460, 500, 648, 760, 888, 1090, 1180, 1238, 1240, 1215, 1290, 1335, 1345, 1340, 1220, 215, 160, 93, 90 };
    static readonly float[] BodyY = { 372, 340, 328, 292, 258, 232, 162, 145, 133, 146, 160, 176, 186, 196, 255, 298, 460, 480, 527, 527, 500, 497, 470 };
    static readonly float[] FrontGlassX = { 604, 768, 768, 604, 596 };
    static readonly float[] FrontGlassY = { 213, 167, 254, 263, 240 };
    static readonly float[] RearGlassX = { 832, 978, 1006, 1034, 834 };
    static readonly float[] RearGlassY = { 163, 162, 180, 240, 254 };
    static readonly float[] QuarterGlassX = { 1034, 1102, 1096, 1070 };
    static readonly float[] QuarterGlassY = { 170, 183, 205, 216 };
    static readonly float[] MirrorX = { 556, 586, 608, 578 };
    static readonly float[] MirrorY = { 268, 250, 264, 284 };
    static readonly float[] HeadlightX = { 93, 200, 205, 96 };
    static readonly float[] HeadlightY = { 356, 320, 331, 375 };
    static readonly float[] TailLightX = { 1284, 1338, 1338, 1290 };
    static readonly float[] TailLightY = { 248, 294, 312, 282 };

    // Whether a point lies inside a shape given by its corners.
    static bool In(float[] cx, float[] cy, float u, float v)
    {
        bool inside = false;
        for(int i = 0, j = cx.Length - 1; i < cx.Length; j = i++)
        {
            if((cy[i] > v) != (cy[j] > v) && u < (cx[j] - cx[i]) * (v - cy[i]) / (cy[j] - cy[i]) + cx[i])
                inside = !inside;
        }

        return inside;
    }

    // How far a point is from the nearest edge of a shape.
    static float Edge(float[] cx, float[] cy, float u, float v)
    {
        float nearest = float.MaxValue;
        for(int i = 0, j = cx.Length - 1; i < cx.Length; j = i++)
            nearest = MathF.Min(nearest, Stroke(u, v, cx[j], cy[j], cx[i], cy[i]));

        return nearest;
    }

    // One pane of glass: dark, with a pale trim around its edge. Returns 0 outside the pane.
    static uint Glass(float[] cx, float[] cy, float u, float v)
    {
        if(!In(cx, cy, u, v))
            return 0;

        return Edge(cx, cy, u, v) < 4f ? Rgb(176, 181, 192) : Rgb(44, 48, 56);
    }

    const float WheelY = 26.15f, RearWheelX = 15.1f, FrontWheelX = 53.45f;

    // The colour of the plow at one point of the grid, or 0 for empty space. Front-most shapes come first.
    static uint Sample(float x, float y)
    {
        // Plow blade: a curved slice of a ring, hollow side facing forward.
        float blade = Distance(x, y, 81.75f, 18.5f);
        if(blade >= 11.5f && blade <= 14f && x <= 75.75f && y >= 6f)
            return blade > 13.1f ? Rgb(112, 122, 138) : Rgb(172, 182, 196);

        // Wheels: a tyre around a dark wheel with a silver rim and five pairs of silver spokes.
        float rear = Distance(x, y, RearWheelX, WheelY);
        float front = Distance(x, y, FrontWheelX, WheelY);
        float wheel = MathF.Min(rear, front);
        if(wheel <= 4.85f)
        {
            if(wheel > 3.65f)
                return Rgb(30, 31, 36);
            if(wheel > 3.3f)
                return Rgb(196, 199, 206);
            if(wheel < 0.75f)
                return Rgb(36, 37, 43);

            float cx = rear < front ? RearWheelX : FrontWheelX;
            float turn = MathF.Atan2(y - WheelY, x - cx) / MathF.Tau * 5f - _turn;
            turn -= MathF.Floor(turn);

            // Each spoke is a pair of slim bars with a gap between them.
            return turn < 0.1f || (turn > 0.17f && turn < 0.27f) ? Rgb(196, 199, 206) : Rgb(62, 64, 72);
        }

        // Warning light on the roof.
        // It flashes: dull amber when dark, and bright with short rays of light around it when lit.
        if(Box(x, y, 27f, 5.3f, 31f, 8.3f, 1f))
            return _lit ? Rgb(255, 238, 150) : Rgb(190, 122, 0);
        if(_lit && Box(x, y, 26.4f, 4.7f, 31.6f, 8.3f, 1.4f))
            return Rgb(255, 190, 0);
        if(_lit && (Stroke(x, y, 29f, 3.8f, 29f, 2.6f) <= 0.3f || Stroke(x, y, 25.6f, 4.7f, 24.5f, 3.8f) <= 0.3f || Stroke(x, y, 32.4f, 4.7f, 33.5f, 3.8f) <= 0.3f
            || Stroke(x, y, 25.3f, 6.8f, 23.9f, 6.8f) <= 0.3f || Stroke(x, y, 32.7f, 6.8f, 34.1f, 6.8f) <= 0.3f))
            return Rgb(255, 208, 40);

        // From here on, the point is looked up in the sketch's own measurements. The sketch faced left
        // and was twenty times the size of this grid.
        float u = 1345f - (x - 3f) * 20f, v = (y - 1.25f) * 20f;
        uint outline = Rgb(108, 112, 122);

        // Door mirror: it stands out from the body, so it comes before the body itself.
        if(In(MirrorX, MirrorY, u, v))
            return Edge(MirrorX, MirrorY, u, v) < 5f ? outline : Rgb(246, 246, 244);

        if(!In(BodyX, BodyY, u, v))
        {
            // Arm holding the blade, reaching forward from under the nose.
            return Box(x, y, 64f, 22.4f, 70.2f, 24.4f) ? Rgb(70, 72, 80) : 0u;
        }

        // The wheel openings are cut out of the body, with a dark band of trim around each.
        float arch = MathF.Min(Distance(u, v, 1103f, 498f), Distance(u, v, 336f, 498f));
        if(arch < 108f)
            return 0;
        if(arch < 124f)
            return Rgb(44, 46, 52);

        // Dark trim along the sills and under each bumper.
        float trim = u < 215f ? 468f + (u - 93f) / 122f * 24f : u > 1220f ? 492f - (u - 1220f) / 125f * 32f : 495f;
        if(v > trim)
            return Rgb(44, 46, 52);

        // The red tail light sits right on the edge of the body, so it comes before the outline.
        if(In(TailLightX, TailLightY, u, v))
            return Rgb(190, 40, 48);

        // A grey line around the body, so that a white car shows up against white snow.
        if(Edge(BodyX, BodyY, u, v) < 8f)
            return outline;

        // Lights.
        if(In(HeadlightX, HeadlightY, u, v))
            return Edge(HeadlightX, HeadlightY, u, v) < 3f ? Rgb(150, 160, 178) : Rgb(226, 236, 250);

        // Windows.
        uint glass = Glass(FrontGlassX, FrontGlassY, u, v);
        if(glass == 0)
            glass = Glass(RearGlassX, RearGlassY, u, v);
        if(glass == 0)
            glass = Glass(QuarterGlassX, QuarterGlassY, u, v);
        if(glass != 0)
            return glass;

        // The decal goes over the doors and whatever lines cross them.
        uint decal = Decal(x, y);
        if(decal != 0)
            return decal;

        // The crease along the shoulder, the door shut lines and the handles.
        uint detail = Rgb(186, 190, 200);
        if(Stroke(u, v, 280f, 324f, 1310f, 284f) < 3f)
            return detail;
        if(Stroke(u, v, 565f, 282f, 557f, 495f) < 3f || Stroke(u, v, 800f, 166f, 806f, 495f) < 3f || Stroke(u, v, 1048f, 250f, 1036f, 365f) < 3f)
            return detail;
        if(Stroke(u, v, 670f, 322f, 710f, 323f) < 5f || Stroke(u, v, 920f, 318f, 960f, 319f) < 5f)
            return Rgb(196, 199, 206);

        // White paint.
        return Rgb(246, 246, 244);
    }
}
