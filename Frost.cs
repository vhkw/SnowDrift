namespace SnowDrift;

// A layer of frost over the whole screen. It is a milky haze, thickest around the edges of each monitor
// and thinner in the middle, with feathery ice crystals growing through it, and the cursor scrapes it away.
//
// The frost is kept as one number per pixel saying how thick it is there. A small table turns a
// thickness into the colour to draw, so the whole layer can grow in or melt away just by changing
// the table, without touching the thickness of any pixel.
internal sealed class Frost
{
    public readonly byte[] Thickness;               // 0 = clear glass, 255 = thickest
    public readonly uint[] Shade = new uint[256];   // the colour drawn for each thickness, at its present stage of growth
    public float Target = 1f;                       // 1 = freeze over, 0 = thaw

    readonly int _w, _h;
    readonly float _scale;
    float _grown = -1f;

    public bool Gone => Target <= 0f && _grown <= 0f;

    // "screens" are the monitors, in the same pixel coordinates as the overlay.
    public Frost(int width, int height, Rectangle[] screens, float scale)
    {
        _w = width;
        _h = height;
        _scale = scale;
        Thickness = new byte[width * height];

        Random rng = new Random();

        // Large soft blotches, so the haze is not the same thickness everywhere.
        int cell = Math.Max(8, (int)(110f * scale));
        int gridW = width / cell + 2, gridH = height / cell + 2;
        float[] blotches = new float[gridW * gridH];
        for(int i = 0; i < blotches.Length; i++)
            blotches[i] = (float)rng.NextDouble();

        float rim = 240f * scale;   // how far in from a monitor's edge the thick border reaches

        foreach(Rectangle s in screens)
        {
            int x0 = Math.Max(0, s.Left), x1 = Math.Min(width, s.Right);
            int y0 = Math.Max(0, s.Top), y1 = Math.Min(height, s.Bottom);
            if(x1 <= x0 || y1 <= y0)
                continue;

            // The crystals are drawn first, into a picture of their own, one monitor at a time.
            int sw = x1 - x0, sh = y1 - y0;
            float[] crystals = Crystals(sw, sh, scale, rng);

            for(int y = y0; y < y1; y++)
            {
                float edgeY = Math.Min(y - s.Top, s.Bottom - 1 - y);
                int gy = y / cell;
                float fy = Smooth(y / (float)cell - gy);
                int row = y * width;
                int crystalRow = (y - y0) * sw - x0;

                for(int x = x0; x < x1; x++)
                {
                    float edge = Math.Min(Math.Min(x - s.Left, s.Right - 1 - x), edgeY) / rim;
                    float border = edge >= 1f ? 0f : (1f - edge) * (1f - edge);

                    int gx = x / cell;
                    float fx = Smooth(x / (float)cell - gx);
                    float top = blotches[gy * gridW + gx] + (blotches[gy * gridW + gx + 1] - blotches[gy * gridW + gx]) * fx;
                    float bottom = blotches[(gy + 1) * gridW + gx] + (blotches[(gy + 1) * gridW + gx + 1] - blotches[(gy + 1) * gridW + gx]) * fx;
                    float blotch = top + (bottom - top) * fy;

                    // Haze, plus the crystals standing out of it, plus a fine sparkle of grain.
                    float grain = (((x * 73856093) ^ (y * 19349663)) & 255) / 255f - 0.5f;
                    float haze = 0.30f + 0.30f * border + 0.20f * (blotch - 0.5f);
                    float value = haze + 0.6f * crystals[crystalRow + x] + 0.07f * grain;
                    Thickness[row + x] = (byte)(Math.Clamp(value, 0f, 1f) * 255f);
                }
            }
        }

        SetGrown(0f);
    }

    // Moves the frost a step toward frozen over or thawed. Returns true if its look changed, in which
    // case the whole screen needs repainting.
    public bool Advance(float dt)
    {
        if(_grown == Target)
            return false;

        // Freezing over takes about two seconds; thawing is a little quicker.
        float step = Target > _grown ? dt / 2f : -dt / 1.3f;
        float next = Math.Clamp(_grown + step, 0f, 1f);
        if(Target > _grown ? next > Target : next < Target)
            next = Target;

        SetGrown(next);

        return true;
    }

    public void FinishGrowing()
    {
        SetGrown(Target);
    }

    // Works out the colour for each thickness at the given stage (0 = none yet, 1 = fully frozen).
    // The thickest frost shows first, and since the frost is thickest around the edges of the screen,
    // it creeps in from the edges toward the middle.
    void SetGrown(float grown)
    {
        _grown = grown;
        for(int m = 0; m < 256; m++)
        {
            float thick = m / 255f;
            float reveal = Smooth(Math.Clamp((grown * 1.3f - (1f - thick)) / 0.3f, 0f, 1f));
            uint a = (uint)(thick * reveal * 0.9f * 255f);

            // An icy blue-white, stored already multiplied by its transparency.
            Shade[m] = (a << 24) | ((232u * a / 255u) << 16) | ((243u * a / 255u) << 8) | (255u * a / 255u);
        }
    }

    // Scrapes the frost away along the line the cursor has just moved. Returns how much came off, as a
    // rough count of shavings, and gives the area of the screen that now needs repainting.
    public int Scrape(float fromX, float fromY, float toX, float toY, out Rectangle touched)
    {
        touched = Rectangle.Empty;
        float dx = toX - fromX, dy = toY - fromY;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        if(distance < 0.5f || _grown < 0.35f)
            return 0;

        float radius = 20f * _scale;
        float core = radius * 0.55f;                // inside this it is scraped clean
        int steps = Math.Clamp((int)(distance / (radius * 0.4f)) + 1, 1, 60);
        long removed = 0;

        for(int s = 1; s <= steps; s++)
        {
            float cx = fromX + dx * s / steps, cy = fromY + dy * s / steps;
            int x0 = Math.Max(0, (int)(cx - radius)), x1 = Math.Min(_w - 1, (int)(cx + radius));
            int y0 = Math.Max(0, (int)(cy - radius)), y1 = Math.Min(_h - 1, (int)(cy + radius));

            for(int y = y0; y <= y1; y++)
            {
                for(int x = x0; x <= x1; x++)
                {
                    float ox = x - cx, oy = y - cy;
                    float d = MathF.Sqrt(ox * ox + oy * oy);
                    if(d >= radius)
                        continue;

                    // Clean in the middle of the stroke, with a ragged, chipped edge.
                    float keep = d <= core ? 0f : (d - core) / (radius - core);
                    float grit = (((x * 73856093) ^ (y * 19349663)) & 255) / 255f;
                    keep = Math.Clamp(keep * keep + (grit - 0.5f) * 0.5f * keep, 0f, 1f);

                    int i = y * _w + x;
                    byte before = Thickness[i];
                    byte after = (byte)(before * keep);
                    if(after < before)
                    {
                        removed += before - after;
                        Thickness[i] = after;
                    }
                }
            }
        }

        int left = (int)(Math.Min(fromX, toX) - radius) - 1, top = (int)(Math.Min(fromY, toY) - radius) - 1;
        int right = (int)(Math.Max(fromX, toX) + radius) + 2, bottom = (int)(Math.Max(fromY, toY) + radius) + 2;
        touched = Rectangle.FromLTRB(left, top, right, bottom);

        return (int)Math.Min(6, removed / (long)(255f * radius * radius * 0.35f));
    }

    static float Smooth(float t)
    {
        return t * t * (3f - 2f * t);
    }

    // Draws the ice crystals for one monitor. Each crystal is a six-armed star, like a snowflake, with
    // smaller side branches along every arm. They crowd together around the edges of the screen, where
    // frost forms first, and are larger there; toward the middle they thin out. Returns one brightness
    // per pixel, from 0 (no crystal) to 1.
    static float[] Crystals(int width, int height, float scale, Random rng)
    {
        float[] picture = new float[width * height];
        float rim = 300f * scale;
        int tries = (int)(width * (long)height / (scale * scale) / 5200);

        for(int i = 0; i < tries; i++)
        {
            float x = (float)rng.NextDouble() * width, y = (float)rng.NextDouble() * height;
            float edge = Math.Min(Math.Min(x, width - x), Math.Min(y, height - y)) / rim;
            float near = Math.Clamp(1f - edge, 0f, 1f);

            // Far from the edges most candidates are dropped, which is what thins the crystals out.
            if(rng.NextDouble() > 0.3 + 0.7 * near * near)
                continue;

            float reach = (46f + 80f * (float)rng.NextDouble() + 70f * near) * scale;
            float turn = (float)rng.NextDouble() * MathF.PI / 3f;
            float bright = 0.55f + 0.45f * (float)rng.NextDouble();

            for(int arm = 0; arm < 6; arm++)
            {
                float angle = turn + arm * MathF.PI / 3f;
                float dx = MathF.Cos(angle), dy = MathF.Sin(angle);
                Needle(picture, width, height, x, y, dx, dy, reach, bright);

                // Side branches, shorter toward the tip of the arm, splaying forward on both sides.
                float gap = (7f + 4f * (float)rng.NextDouble()) * scale;
                for(float along = gap; along < reach * 0.9f; along += gap)
                {
                    // Real crystals are never quite regular: some branches are stunted, some missing.
                    if(rng.NextDouble() < 0.18)
                        continue;

                    float length = (1f - along / reach) * reach * 0.42f * (0.45f + 0.55f * (float)rng.NextDouble());
                    float bx = x + dx * along, by = y + dy * along;
                    float left = angle + MathF.PI / 3f + ((float)rng.NextDouble() - 0.5f) * 0.16f;
                    float right = angle - MathF.PI / 3f + ((float)rng.NextDouble() - 0.5f) * 0.16f;
                    float fade = bright * (0.75f - 0.35f * along / reach);
                    Needle(picture, width, height, bx, by, MathF.Cos(left), MathF.Sin(left), length, fade);
                    Needle(picture, width, height, bx, by, MathF.Cos(right), MathF.Sin(right), length, fade);
                }
            }
        }

        // Soften the needles slightly, so they read as ice and not as ruled lines.
        float[] soft = new float[picture.Length];
        for(int y = 1; y < height - 1; y++)
        {
            int row = y * width;
            for(int x = 1; x < width - 1; x++)
            {
                int i = row + x;
                soft[i] = picture[i] * 0.5f + (picture[i - 1] + picture[i + 1] + picture[i - width] + picture[i + width]) * 0.125f;
            }
        }

        return soft;
    }

    // Draws one straight needle of ice from (x, y) in the direction (dx, dy), brightest at its root and
    // fading toward its tip. The brightness is spread over the two pixels the line passes between,
    // which keeps it smooth at any angle.
    static void Needle(float[] picture, int width, int height, float x, float y, float dx, float dy, float length, float bright)
    {
        bool steep = MathF.Abs(dy) > MathF.Abs(dx);
        int steps = (int)(length * (steep ? MathF.Abs(dy) : MathF.Abs(dx)));
        if(steps <= 0)
            return;

        float stride = length / steps;
        for(int i = 0; i <= steps; i++)
        {
            float px = x + dx * stride * i, py = y + dy * stride * i;
            float value = bright * (1f - 0.75f * i / steps);

            // Along a steep line, each step lands between two pixels side by side; along a shallow one,
            // between two pixels one above the other.
            int cx = (int)MathF.Floor(px), cy = (int)MathF.Floor(py);
            float part = steep ? px - cx : py - cy;
            int ox = steep ? 1 : 0, oy = steep ? 0 : 1;

            if((uint)cx < (uint)width && (uint)cy < (uint)height)
            {
                int at = cy * width + cx;
                picture[at] = MathF.Max(picture[at], value * (1f - part));
            }

            if((uint)(cx + ox) < (uint)width && (uint)(cy + oy) < (uint)height)
            {
                int at = (cy + oy) * width + cx + ox;
                picture[at] = MathF.Max(picture[at], value * part);
            }
        }
    }
}
