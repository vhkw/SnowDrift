namespace SnowDrift;

// Draws the little snowplow: a white family car with a plow blade on its nose. It is described as simple shapes on a 62 x 31 grid and painted at
// whatever size the screen's scaling needs, so it stays sharp on any monitor and needs no image file.
// It faces right; the overlay mirrors it when it drives left.
internal static class PlowArt
{
    public const float Width = 62f;
    public const float Height = 31f;

    // Returns the plow as pixels in the form the overlay uses (colour already multiplied by transparency).
    // "readsLeft" paints the lettering on the door back to front, for the copy that the overlay mirrors
    // when the plow drives left. Mirrored a second time on screen, the lettering reads the right way round.
    //
    // "turn" is how far round the wheels are, from 0 up to 1, where 1 brings the next spoke to where
    // this one started. A run of pictures with "turn" stepping up is what makes the wheels spin.
    public static uint[] Build(float scale, out int width, out int height, bool readsLeft = false, float turn = 0f)
    {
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

    static bool _backward;
    static float _turn;

    // How many pictures make up one spoke's worth of turning.
    public const int Frames = 12;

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
    static float Top(float x)
    {
        if(x < 4f || x > 51f)
            return 99f;
        if(x < 6f)
            return 13.4f - (x - 4f) * 0.5f;         // the upright tail
        if(x < 13f)
            return 12.4f - (x - 6f) / 7f * 6.2f;    // the sloping rear window
        if(x < 31f)
            return 6.2f - MathF.Sin((x - 13f) / 18f * MathF.PI) * 0.5f;     // the roof, very slightly arched
        if(x < 40.5f)
            return 6.2f + (x - 31f) / 9.5f * 6.6f;  // the windscreen

        return 12.8f + (x - 40.5f) / 10.5f * 2.2f;  // the bonnet, falling toward the nose
    }

    // Whether a point is inside the painted body of the car.
    static bool Body(float x, float y)
    {
        if(y < Top(x) || y > 22f)
            return false;

        // Rounded lower corners at the tail and the nose.
        if(y > 20f && (x < 6f || x > 49f))
            return Distance(x, y, x < 6f ? 6f : 49f, 20f) <= 2f;

        return true;
    }

    // The colour of the plow at one point of the grid, or 0 for empty space. Front-most shapes come first.
    // It is a white family car with a plow blade on the front and a warning light on the roof.
    static uint Sample(float x, float y)
    {
        // Plow blade: a curved slice of a ring, hollow side facing forward.
        float blade = Distance(x, y, 67f, 18.5f);
        if(blade >= 11.5f && blade <= 14f && x <= 61f && y >= 6f)
            return blade > 13.1f ? Rgb(112, 122, 138) : Rgb(172, 182, 196);

        // The car itself is drawn lower than the grid it was designed on, so that with its wheels tucked
        // up into the body they still reach the ground.
        y -= 3f;

        // Arm holding the blade.
        if(Box(x, y, 50f, 20.2f, 55.5f, 22.4f))
            return Rgb(70, 72, 80);

        // Wheels: a tyre, then a silver wheel with five dark gaps between its spokes.
        float rear = Distance(x, y, 14f, 22.6f);
        float front = Distance(x, y, 41f, 22.6f);
        float wheel = MathF.Min(rear, front);
        if(wheel <= 5.2f)
        {
            if(wheel > 3.5f)
                return Rgb(30, 31, 36);
            if(wheel < 0.9f)
                return Rgb(60, 62, 70);

            float cx = rear < front ? 14f : 41f;
            float turn = MathF.Atan2(y - 22.6f, x - cx) / MathF.Tau * 5f - _turn;
            turn -= MathF.Floor(turn);

            return wheel > 1.5f && turn < 0.3f ? Rgb(52, 54, 62) : Rgb(196, 201, 210);
        }

        // Warning light on the roof.
        if(Box(x, y, 20f, 3.2f, 24f, 5.9f, 1f))
            return Rgb(255, 196, 0);

        // Door mirror.
        if(Box(x, y, 37.4f, 11.2f, 39.6f, 13f, 0.7f))
            return Rgb(96, 104, 118);

        if(!Body(x, y))
            return 0;

        // A grey line around the whole body, so that a white car shows up against white snow.
        const float line = 0.55f;
        if(!Body(x - line, y) || !Body(x + line, y) || !Body(x, y - line) || !Body(x, y + line))
            return Rgb(104, 114, 132);

        // Dark trim around the wheel openings and along the sills.
        if(wheel <= 6.5f || y >= 20.4f)
            return Rgb(52, 55, 64);

        // Lights: a slim headlight at the nose, a red light at the tail.
        if(Box(x, y, 46.2f, 14.6f, 50.4f, 15.8f, 0.5f))
            return Rgb(255, 244, 190);
        if(Box(x, y, 4.6f, 13.6f, 6.6f, 15.6f, 0.5f))
            return Rgb(214, 40, 44);

        // Windows: dark glass set in from the roof line, split by two pillars.
        if(y <= 12.2f && y >= Top(x) + 1.1f && x >= 8.5f && x <= 39.2f && y >= Top(x - 1.2f) + 0.4f && y >= Top(x + 1.2f) + 0.4f)
        {
            if((x >= 17.2f && x <= 18.3f) || (x >= 27.4f && x <= 28.4f))
                return Rgb(238, 241, 246);

            // A band of reflected sky across the upper glass.
            return y < Top(x) + 2.4f ? Rgb(92, 108, 130) : Rgb(44, 52, 66);
        }

        // The decal goes over the doors and whatever lines cross them.
        uint decal = Decal(x, y);
        if(decal != 0)
            return decal;

        // Door shut lines and handles.
        if(y > 12.6f && ((x >= 17.6f && x <= 17.95f) || (x >= 27.8f && x <= 28.15f) || (x >= 37.6f && x <= 37.95f)))
            return Rgb(176, 184, 198);
        if(Box(x, y, 23.6f, 13.1f, 26f, 13.7f) || Box(x, y, 33.4f, 13.1f, 35.8f, 13.7f))
            return Rgb(150, 160, 176);

        // White paint, a little shaded below the crease that runs along the doors.
        return y > 16.4f ? Rgb(226, 231, 239) : Rgb(251, 252, 254);
    }
}
