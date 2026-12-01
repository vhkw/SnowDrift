namespace SnowDrift;

// Draws the little snowplow truck. It is described as simple shapes on a 62 x 31 grid and painted at
// whatever size the screen's scaling needs, so it stays sharp on any monitor and needs no image file.
// The truck faces right; the overlay mirrors it when it drives left.
internal static class PlowArt
{
    public const float Width = 62f;
    public const float Height = 31f;

    // Returns the truck as pixels in the form the overlay uses (colour already multiplied by transparency).
    public static uint[] Build(float scale, out int width, out int height)
    {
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

    // The colour of the truck at one point of the grid, or 0 for empty space. Front-most shapes come first.
    static uint Sample(float x, float y)
    {
        // Plow blade: a curved slice of a ring, hollow side facing forward.
        float blade = Distance(x, y, 67f, 18.5f);
        if(blade >= 11.5f && blade <= 14f && x <= 61f && y >= 6f)
            return blade > 13.1f ? Rgb(112, 122, 138) : Rgb(172, 182, 196);

        // Arm holding the blade.
        if(Box(x, y, 49f, 21f, 55.5f, 23.5f))
            return Rgb(70, 72, 80);

        // Wheels.
        float rear = Distance(x, y, 15f, 25.6f);
        float front = Distance(x, y, 39f, 25.6f);
        float wheel = MathF.Min(rear, front);
        if(wheel <= 5.2f)
            return wheel <= 2.1f ? Rgb(176, 181, 190) : Rgb(38, 38, 44);

        // Headlight, window and warning light.
        if(Box(x, y, 49.6f, 15f, 51f, 17.6f))
            return Rgb(255, 240, 170);
        if(Box(x, y, 35.5f, 8.5f, 43.5f, 15f, 1.2f))
            return Rgb(176, 216, 240);
        if(Box(x, y, 36.5f, 2.2f, 40f, 5.2f, 1f))
            return Rgb(255, 196, 0);

        // A load of snow heaped in the back.
        float lx = (x - 17.5f) / 12.5f;
        float ly = (y - 10.5f) / 4.2f;
        if(lx * lx + ly * ly <= 1f && y <= 10.6f)
            return Rgb(250, 252, 255);

        // Cab, bonnet and load bed.
        if(Box(x, y, 31f, 5f, 45.5f, 22f, 2.2f))
            return Rgb(240, 150, 30);
        if(Box(x, y, 44f, 13.5f, 51f, 22f, 1.6f))
            return Rgb(228, 138, 24);
        if(Box(x, y, 4f, 10f, 31.5f, 22f, 1.2f))
            return y < 12f ? Rgb(214, 128, 22) : Rgb(250, 176, 40);

        // Chassis.
        if(Box(x, y, 5f, 21.5f, 50f, 25f, 1f))
            return Rgb(58, 60, 68);

        return 0;
    }
}
