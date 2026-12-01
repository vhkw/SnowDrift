namespace SnowDrift;

// Draws the little snowplow: a white family car with a plow blade on its nose. It is described as simple shapes on a 68 x 31 grid and painted at
// whatever size the screen's scaling needs, so it stays sharp on any monitor and needs no image file.
// It faces right; the overlay mirrors it when it drives left.
internal static class PlowArt
{
    public const float Width = 68f;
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
        if(y >= 18f)
            return MathF.Abs(x - RearWheelX) <= 7f || MathF.Abs(x - FrontWheelX) <= 7f;

        return y <= 10f && x >= 18.5f && x <= 31.5f;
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
        // (The decal was laid out before the car was lengthened; this slides it along to sit mid-way along the doors.)
        x -= 2.6f;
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

    // The line of the roof and bonnet: how high the body reaches at each point along its length.
    // (Smaller numbers are higher up.) Outside the body's length it returns a height below the body.
    // The shape is the one most modern crossovers share: a raked tailgate under a small roof spoiler,
    // a roof that is highest over the front seats and falls gently toward the back, a fast windscreen
    // and a short bonnet that rolls over into the nose.
    static float Top(float x)
    {
        if(x < 4f || x > 57f)
            return 99f;

        // Blending each point with its neighbours takes the corners off where two lines meet.
        float before = MathF.Max(x - 0.9f, 4f), after = MathF.Min(x + 0.9f, 57f);

        return (Line(before) + 2f * Line(x) + Line(after)) / 4f;
    }

    static float Line(float x)
    {
        if(x < 5.5f)
            return 15.6f - (x - 4f) * 1.1f;                 // the tail, tucking in below the rear window
        if(x < 10.5f)
            return 13.95f - (x - 5.5f) / 5f * 6.5f;         // the raked rear window
        if(x < 12f)
            return 7.45f - (x - 10.5f) * 0.2f;              // the spoiler over it
        if(x < 30f)
            return 7.15f - 1.3f * MathF.Sin((x - 12f) / 18f * MathF.PI / 2f);  // the roof, rising toward the front seats
        if(x < 35f)
            return 5.85f + (x - 30f) * (x - 30f) * 0.018f;  // easing over into the windscreen
        if(x < 46f)
            return 6.3f + (x - 35f) / 11f * 6f;             // the windscreen
        if(x < 52.5f)
            return 12.3f + (x - 46f) / 6.5f * 1.6f;         // the bonnet

        // The nose curves over and down.
        float nose = x - 52.5f;

        return 13.9f + 4.5f - MathF.Sqrt(20.25f - nose * nose);
    }

    // The line along the bottom of the windows. It climbs toward the back, which is what gives the
    // side glass its wedge shape.
    static float Belt(float x)
    {
        return 12.5f - (45f - x) * 0.05f;
    }

    // Whether a point is inside the painted body of the car.
    static bool Body(float x, float y)
    {
        if(y < Top(x) || y > 22f)
            return false;

        // Well-rounded lower corners at the tail and the nose.
        if(y > 18.5f && (x < 7.5f || x > 53.5f))
            return Distance(x, y, x < 7.5f ? 7.5f : 53.5f, 18.5f) <= 3.5f;

        return true;
    }

    static uint Mix(uint from, uint to, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        int r = (int)(((from >> 16) & 0xFF) * (1f - amount) + ((to >> 16) & 0xFF) * amount);
        int g = (int)(((from >> 8) & 0xFF) * (1f - amount) + ((to >> 8) & 0xFF) * amount);
        int b = (int)((from & 0xFF) * (1f - amount) + (to & 0xFF) * amount);

        return Rgb(r, g, b);
    }

    const float WheelY = 22.3f, RearWheelX = 14f, FrontWheelX = 46.5f;

    // The colour of the plow at one point of the grid, or 0 for empty space. Front-most shapes come first.
    // It is a white crossover with a plow blade on the front and a warning light on the roof.
    static uint Sample(float x, float y)
    {
        // Plow blade: a curved slice of a ring, hollow side facing forward.
        float blade = Distance(x, y, 73f, 18.5f);
        if(blade >= 11.5f && blade <= 14f && x <= 67f && y >= 6f)
            return blade > 13.1f ? Rgb(112, 122, 138) : Rgb(172, 182, 196);

        // The car itself is drawn lower than the grid it was designed on, so that with its wheels tucked
        // up into the body they still reach the ground.
        y -= 3f;

        // Arm holding the blade.
        if(Box(x, y, 54f, 19.4f, 61.5f, 21.6f))
            return Rgb(70, 72, 80);

        // Wheels: a low tyre around a large silver wheel, with five dark gaps between its spokes.
        float rear = Distance(x, y, RearWheelX, WheelY);
        float front = Distance(x, y, FrontWheelX, WheelY);
        float wheel = MathF.Min(rear, front);
        if(wheel <= 5.7f)
        {
            if(wheel > 4.3f)
                return Rgb(28, 29, 34);
            if(wheel > 3.9f)
                return Rgb(214, 219, 228);      // the bright rim
            if(wheel < 0.9f)
                return Rgb(70, 73, 82);

            float cx = rear < front ? RearWheelX : FrontWheelX;
            float turn = MathF.Atan2(y - WheelY, x - cx) / MathF.Tau * 5f - _turn;
            turn -= MathF.Floor(turn);

            return wheel > 1.5f && turn < 0.42f ? Rgb(40, 42, 50) : Rgb(188, 194, 205);
        }

        // Warning light on the roof.
        // It flashes: dull amber when dark, and bright with short rays of light around it when lit.
        if(Box(x, y, 23f, 3f, 27f, 5.8f, 1f))
            return _lit ? Rgb(255, 238, 150) : Rgb(190, 122, 0);
        if(_lit && Box(x, y, 22.4f, 2.4f, 27.6f, 5.8f, 1.4f))
            return Rgb(255, 190, 0);
        if(_lit && (Stroke(x, y, 25f, 1.5f, 25f, 0.3f) <= 0.3f || Stroke(x, y, 21.6f, 2.4f, 20.5f, 1.5f) <= 0.3f || Stroke(x, y, 28.4f, 2.4f, 29.5f, 1.5f) <= 0.3f
            || Stroke(x, y, 21.3f, 4.4f, 19.9f, 4.4f) <= 0.3f || Stroke(x, y, 28.7f, 4.4f, 30.1f, 4.4f) <= 0.3f))
            return Rgb(255, 208, 40);

        // Roof rail: a slim silver bar standing just proud of the roof.
        if(x >= 14.5f && x <= 33f && y >= Top(x) - 0.62f && y <= Top(x) - 0.12f)
            return Rgb(150, 158, 172);

        // Door mirror, in the body colour with a dark foot.
        if(Box(x, y, 42.6f, 10.5f, 45.2f, 12.3f, 0.8f))
            return y > 11.8f ? Rgb(60, 64, 74) : Rgb(236, 240, 246);

        if(!Body(x, y))
            return 0;

        // A grey line around the whole body, so that a white car shows up against white snow.
        const float line = 0.55f;
        if(!Body(x - line, y) || !Body(x + line, y) || !Body(x, y - line) || !Body(x, y + line))
            return Rgb(104, 114, 132);

        // Dark trim around the wheel openings, along the sills and under each bumper.
        if(wheel <= 7f || y >= 20.4f || (y >= 19f && (x < 6.5f || x > 54f)))
            return Rgb(46, 49, 58);

        // Lights: a slim headlight sweeping back from the nose, and a slim red light wrapping round the tail.
        if(Box(x, y, 50.2f, 14.5f, 56f, 15.5f, 0.5f) && y <= 14.5f + (56f - x) * 0.12f + 0.5f)
            return x < 51.4f ? Rgb(150, 160, 176) : Rgb(255, 246, 200);
        if(Box(x, y, 4.3f, 14.1f, 8.6f, 15.2f, 0.5f))
            return Rgb(206, 34, 40);

        // Windows: dark glass under the roof line and above the rising belt line, so that it narrows to
        // a point at the back. The pillars between the panes are gloss black, which makes it read as one sweep of glass.
        float belt = Belt(x);
        if(y <= belt && y >= Top(x) + 1.15f && x >= 8f && x <= 44.9f && y >= Top(x - 1.3f) + 0.5f && y >= Top(x + 1.3f) + 0.5f)
        {
            if((x >= 18.4f && x <= 19.3f) || (x >= 30.7f && x <= 31.5f))
                return Rgb(20, 22, 28);

            // Sky reflected in the upper glass, fading down into the dark of the cabin.
            return Mix(Rgb(120, 140, 166), Rgb(34, 40, 52), (y - Top(x) - 1.15f) / 2.6f);
        }

        // A bright strip of trim along the bottom of the windows.
        if(y > belt && y <= belt + 0.38f && x >= 9.5f && x <= 45f)
            return Rgb(176, 184, 198);

        // The decal goes over the doors and whatever lines cross them.
        uint decal = Decal(x, y);
        if(decal != 0)
            return decal;

        // Door shut lines and slim handles.
        if(y > belt + 0.4f && ((x >= 18.6f && x <= 18.9f) || (x >= 31f && x <= 31.3f) || (x >= 43.2f && x <= 43.5f)))
            return Rgb(182, 190, 204);
        if(Box(x, y, 26.6f, 13f, 29.4f, 13.5f, 0.25f) || Box(x, y, 38.8f, 13.2f, 41.6f, 13.7f, 0.25f))
            return Rgb(160, 170, 186);

        // Paint. Gloss white is brightest along the shoulder, where the panel faces the sky, and falls
        // into soft shadow as the doors curve under toward the sill, with one crisp crease along the side.
        if(y > 18.55f && y < 18.95f && x > 20f && x < 41f)
            return Rgb(198, 206, 220);

        float under = (y - 13.6f) / 6.8f;

        return y < 13.6f ? Rgb(253, 254, 255) : Mix(Rgb(250, 252, 254), Rgb(208, 216, 229), under * under);
    }
}
