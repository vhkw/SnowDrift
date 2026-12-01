namespace SnowDrift;

// A layer of frost that covers the whole screen completely, like a frozen windscreen. It is thickest
// around the edges of each monitor and thinner in the middle, with feathery ice crystals through it,
// and it is scraped away by dragging with the mouse button held down.
//
// The frost is kept as two numbers per pixel: how thick it is there, which decides its colour, and
// how much of it is left, which scraping wears away. A small table turns a thickness into the colour
// to draw, so the whole layer can grow in or melt away just by changing the table.
internal sealed class Frost
{
    public readonly byte[] Thickness;               // decides the colour: low = thin bluish ice, 255 = thick white frost
    public readonly byte[] Left;                    // 255 = untouched, 0 = scraped clean
    public readonly byte[] Order;                   // when the frost reaches each point as it spreads: 0 = first, 255 = last
    public readonly uint[] Shade = new uint[65536]; // the colour drawn for each (order, thickness) pair, at the present stage of growth or melting
    public float Target = 1f;                       // 1 = freeze over, 0 = thaw

    readonly int _w, _h;
    readonly float _scale;
    readonly float[] _streaks = new float[64];      // for each narrow lane across the blade, how much frost one pass leaves behind
    float _grown = -1f;
    float _waited;

    // How long the frost takes to cover the screen.
    public float GrowSeconds = 3f;

    public bool Gone => Target <= 0f && _grown <= 0f;
    public float Grown => MathF.Max(0f, _grown);    // 0 = none yet, 1 = fully frozen over

    // "screens" are the monitors, in the same pixel coordinates as the overlay.
    public Frost(int width, int height, Rectangle[] screens, float scale)
    {
        _w = width;
        _h = height;
        _scale = scale;
        Thickness = new byte[width * height];
        Left = new byte[width * height];
        Order = new byte[width * height];
        Array.Fill(Left, (byte)255);

        Random rng = new Random();

        // A scraper never takes everything in one pass: it leaves thin lines of frost where the blade did
        // not quite bear down. About one lane in five keeps some.
        for(int i = 0; i < _streaks.Length; i++)
            _streaks[i] = rng.NextDouble() < 0.2 ? 0.25f + 0.4f * (float)rng.NextDouble() : 0f;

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
            float middle = Math.Min(sw, sh) / 2f;   // how far the middle of this monitor is from its nearest edge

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
                    Thickness[row + x] = (byte)(Math.Clamp(value, 0.06f, 1f) * 255f);

                    // Frost starts at the cold edges of the glass and works inward, but not as a straight
                    // line: it runs ahead in some patches and lags in others, and the crystals' arms
                    // reach out in front of the haze that fills in behind them.
                    float inward = Math.Min(Math.Min(x - s.Left, s.Right - 1 - x), edgeY) / middle;
                    float when = 0.72f * inward + 0.36f * (blotch - 0.5f) + 0.14f - 0.26f * crystals[crystalRow + x] + 0.05f * grain;
                    Order[row + x] = (byte)(Math.Clamp(when, 0f, 1f) * 255f);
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

        // A slow freeze is only redrawn about eight times a second. The whole screen has to be repainted
        // each time the frost moves, and at that pace nobody could see the difference between frames.
        if(GrowSeconds > 5f && Target > _grown)
        {
            _waited += dt;
            if(_waited < 0.12f)
                return false;

            dt = _waited;
        }

        _waited = 0f;

        // The moment it turns from growing to melting is remembered, since the melt works on whatever was there.
        bool melting = Target < _grown;
        if(melting && !_melting)
            _meltFrom = MathF.Max(_grown, 0.001f);

        _melting = melting;

        // Freezing over normally takes about three seconds, and melting a little less.
        float step = melting ? -dt * _meltFrom / 2.4f : dt / GrowSeconds;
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

    bool _melting;
    float _meltFrom = 1f;

    // Works out the colour for every combination of "when the frost gets here" and "how thick it is
    // here", for the present moment. Painting the screen is then a matter of looking each point up.
    //
    // Growing: at each point the fine crystals appear first, thin and glassy, then the haze fills in
    // around them and the whole turns white as it thickens.
    // Melting: it goes from the middle of the glass outward, the thin haze first and the thick crystals
    // and the cold rim last, turning glassy and wet-looking as it thins.
    void SetGrown(float grown)
    {
        _grown = grown;

        // While melting, the frost is whatever had grown when the melt began, less what has gone since.
        float peak = _melting ? _meltFrom : grown;
        float melted = _melting && _meltFrom > 0f ? 1f - grown / _meltFrom : 0f;

        for(int o = 0; o < 256; o++)
        {
            float when = o / 255f;
            float since = peak * 1.6f - when;       // how long the frost has been at this point

            for(int m = 0; m < 256; m++)
            {
                float thick = m / 255f;
                float crystal = Math.Clamp((thick - 0.42f) / 0.3f, 0f, 1f);
                float fine = Smooth(Math.Clamp(since / 0.09f, 0f, 1f));
                float haze = Smooth(Math.Clamp((since - 0.14f) / 0.3f, 0f, 1f));
                float reveal = haze + (fine - haze) * crystal;
                float body = 0.45f + 0.55f * haze;  // new ice is thin and bluish; it whitens as it builds

                if(melted > 0f)
                {
                    float gone = Smooth(Math.Clamp((melted * 1.45f - (1f - when) * 0.62f - thick * 0.36f) / 0.34f, 0f, 1f));
                    reveal *= 1f - gone;
                    body *= 1f - 0.7f * gone;
                }

                uint a = (uint)(reveal * 255f);
                float white = Math.Clamp((thick - 0.12f) / 0.7f, 0f, 1f) * body;
                uint r = (uint)(168f + 86f * white), g = (uint)(196f + 59f * white), b = (uint)(224f + 31f * white);

                // Stored already multiplied by its transparency.
                Shade[(o << 8) | m] = (a << 24) | ((r * a / 255u) << 16) | ((g * a / 255u) << 8) | (b * a / 255u);
            }
        }
    }

    public uint Pixel(int i)
    {
        uint shade = Shade[(Order[i] << 8) | Thickness[i]];
        uint left = Left[i];
        if(left == 255u)
            return shade;

        uint a = (shade >> 24) * left / 255u;
        if(a == 0u)
            return shade == 0u ? 0u : 0x01000000u;

        return (a << 24) | ((((shade >> 16) & 0xFF) * left / 255u) << 16) | ((((shade >> 8) & 0xFF) * left / 255u) << 8) | ((shade & 0xFF) * left / 255u);
    }

    // Scrapes the frost away where the scraper has just been pushed, from one point to the next.
    // The blade is a straight edge of the given half-width, held square to the direction of travel, so it
    // clears a flat-ended band and not a round blob. One pass leaves thin streaks of frost running along
    // the stroke, and the sides of the band are chipped. "stroke" changes with each new press of the
    // button, which moves the streaks, so going over the same patch again cleans most of them off.
    // Returns how much came off, as a rough count of shavings, and the area that now needs repainting.
    public int Scrape(float fromX, float fromY, float toX, float toY, float half, int stroke, out Rectangle touched)
    {
        touched = Rectangle.Empty;
        float dx = toX - fromX, dy = toY - fromY;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        if(distance < 0.5f || _grown < 0.35f)
            return 0;

        float ux = dx / distance, uy = dy / distance;   // the way the scraper is travelling
        float nx = -uy, ny = ux;                        // along the blade's edge
        float thick = 3f * _scale;                      // the blade reaches this far ahead of and behind the pointer
        float lane = 2.2f * _scale;                     // width of one streak
        float chip = 3.5f * _scale;                     // how far in from each side the chipping reaches

        float reach = half + thick + 2f;
        int x0 = Math.Max(0, (int)(Math.Min(fromX, toX) - reach)), x1 = Math.Min(_w - 1, (int)(Math.Max(fromX, toX) + reach));
        int y0 = Math.Max(0, (int)(Math.Min(fromY, toY) - reach)), y1 = Math.Min(_h - 1, (int)(Math.Max(fromY, toY) + reach));
        long removed = 0;

        for(int y = y0; y <= y1; y++)
        {
            float py = y + 0.5f - fromY;
            for(int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f - fromX;
                float along = px * ux + py * uy;
                if(along < -thick || along > distance + thick)
                    continue;

                float across = px * nx + py * ny;
                float off = MathF.Abs(across);
                if(off > half)
                    continue;

                float keep = _streaks[((int)((across + half) / lane) + stroke * 7) & 63];
                if(off > half - chip)
                {
                    float grit = (((x * 73856093) ^ (y * 19349663)) & 255) / 255f;
                    keep = MathF.Max(keep, (off - (half - chip)) / chip * (0.4f + 1.2f * grit));
                }

                if(keep >= 1f)
                    continue;

                int i = y * _w + x;
                byte before = Left[i];
                byte after = (byte)(before * keep);
                if(after < before)
                {
                    removed += before - after;
                    Left[i] = after;
                }
            }
        }

        touched = Rectangle.FromLTRB(x0 - 1, y0 - 1, x1 + 2, y1 + 2);

        return (int)Math.Min(16, removed / (long)(255f * half * 2.2f * _scale));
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
