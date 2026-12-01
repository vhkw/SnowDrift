namespace SnowDrift;

// One transparent, click-through window stretched over every monitor. All the snow is drawn into a
// block of pixels in memory, which is then handed to Windows to show with per-pixel transparency.
internal sealed unsafe class Overlay : Form
{
    sealed class Sprite
    {
        public int Size;
        public byte[] Alpha = Array.Empty<byte>();
    }

    IntPtr _memDc, _bitmap, _oldBitmap;
    uint* _px;
    int _w, _h;
    Point _origin;
    readonly Sprite[] _sprites = new Sprite[Simulation.SpriteCount];
    // The plow's pictures: one set facing each way, each a run of frames with the wheels a little further round.
    uint[][] _plow = Array.Empty<uint[]>();
    uint[][] _plowLeft = Array.Empty<uint[]>();
    uint[][] _plowLit = Array.Empty<uint[]>();        // the same again with the warning light lit
    uint[][] _plowLeftLit = Array.Empty<uint[]>();
    int _plowW, _plowH;
    PenguinParts _penguin = new();
    Frost? _frost;
    bool _repaintFrost;
    // The ice scraper. The real pointer is hidden while the screen is frozen and this is drawn in its place.
    public Point Pointer;               // where the mouse is, in overlay pixels; set by the app every frame
    PenguinPart _scraperPart = new();
    Cursor? _blank;
    bool _scraping;
    Point _scrapeFrom;
    float _pushX = -0.7071f, _pushY = -0.7071f;     // the way the scraper is facing; at rest, up and to the left
    float _pile;                                    // shavings riding on the blade, waiting to fall off
    int _stroke;
    float _pushSpeed;                               // how fast the scraper is moving, in pixels per second
    double _lastMove;
    PenguinPart[] _shards = Array.Empty<PenguinPart>();

    // The "Press esc to exit" reminder, and the monitors it is shown on.
    uint[] _hint = Array.Empty<uint>();
    int _hintW, _hintH;
    Rectangle[] _frostScreens = Array.Empty<Rectangle>();
    readonly System.Diagnostics.Stopwatch _frostClock = System.Diagnostics.Stopwatch.StartNew();
    double _frostLast;
    float _scale = 1f;
    readonly List<Rectangle> _dirty = new();

    public Overlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        Text = "SnowDrift";
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;

            // Layered = per-pixel transparency. Transparent = clicks pass through.
            // Tool window + no-activate = no taskbar button and it never takes focus.
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;

            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
    }

    protected override void WndProc(ref Message m)
    {
        // Ignore Windows' request to rescale the window when it touches a monitor with different scaling.
        // The app sizes the window itself.
        if(m.Msg == Native.WM_DPICHANGED)
            return;

        base.WndProc(ref m);
    }

    // Sizes the window and its pixel buffer to cover the given area (all monitors together).
    public void SetArea(Rectangle area)
    {
        FreeBuffer();

        _origin = area.Location;
        _w = area.Width;
        _h = area.Height;

        BITMAPINFOHEADER header = default;
        header.biSize = sizeof(BITMAPINFOHEADER);
        header.biWidth = _w;
        header.biHeight = -_h;   // negative = first row is the top of the screen
        header.biPlanes = 1;
        header.biBitCount = 32;

        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        _memDc = Native.CreateCompatibleDC(screenDc);
        _bitmap = Native.CreateDIBSection(screenDc, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
        Native.ReleaseDC(IntPtr.Zero, screenDc);

        if(_bitmap == IntPtr.Zero || bits == IntPtr.Zero)
            throw new InvalidOperationException("Could not create the drawing surface for the snow overlay.");

        _oldBitmap = Native.SelectObject(_memDc, _bitmap);
        _px = (uint*)bits;
        _dirty.Clear();
        _frost = null;      // the frost was made for the old layout; the app freezes the new one again if it was on
        EndFreezeMode();

        Bounds = area;
        Present();
    }

    // Pre-draws each size of snowflake once, as a soft-edged dot, plus the shading used for drifts.
    public void BuildArt(float scale)
    {
        for(int i = 0; i < _sprites.Length; i++)
        {
            float radius = Simulation.FlakeRadius(i, scale);
            int size = (int)MathF.Ceiling(radius) * 2 + 3;
            float centre = (size - 1) / 2f;

            Sprite s = new Sprite();
            s.Size = size;
            s.Alpha = new byte[size * size];
            for(int y = 0; y < size; y++)
            {
                for(int x = 0; x < size; x++)
                {
                    float d = MathF.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                    float edge = Math.Clamp(radius + 0.5f - d, 0f, 1f);
                    float soft = 1f - 0.3f * Math.Clamp(d / radius, 0f, 1f);
                    s.Alpha[y * size + x] = (byte)(edge * soft * 255f);
                }
            }

            _sprites[i] = s;
        }

        _plow = new uint[PlowArt.Frames][];
        _plowLeft = new uint[PlowArt.Frames][];
        _plowLit = new uint[PlowArt.Frames][];
        _plowLeftLit = new uint[PlowArt.Frames][];
        for(int i = 0; i < PlowArt.Frames; i++)
        {
            float turn = i / (float)PlowArt.Frames;

            // The first picture facing each way is painted in full; the rest reuse everything but its wheels and light.
            _plow[i] = PlowArt.Build(scale, out _plowW, out _plowH, false, turn, false, i == 0 ? null : _plow[0]);
            _plowLeft[i] = PlowArt.Build(scale, out _plowW, out _plowH, true, turn, false, i == 0 ? null : _plowLeft[0]);
            _plowLit[i] = PlowArt.Build(scale, out _plowW, out _plowH, false, turn, true, _plow[0]);
            _plowLeftLit[i] = PlowArt.Build(scale, out _plowW, out _plowH, true, turn, true, _plowLeft[0]);
        }
        _penguin = PenguinArt.Build(scale);
        _scraperPart = ScraperArt.Build(scale * ScraperSizes[_scraperStep]);
        _shards = ShardArt.Build(scale);
        _iguana = IguanaArt.Build(scale);
        _hint = HintArt.Build(scale, out _hintW, out _hintH);
        _scale = scale;
    }

    // The snowplow truck, drawn standing on its floor with its blade at the plow's position.
    void DrawPlow(Ledge l)
    {
        int x0 = l.PlowDir > 0 ? (int)l.PlowX - _plowW : (int)l.PlowX;
        int y0 = l.Top - _plowH;
        _dirty.Add(new Rectangle(x0, y0, _plowW, _plowH));

        // The wheels turn with the distance covered, as rolling wheels do. They are shown turning at half
        // their true rate: at full speed the spokes pass too quickly for the eye and seem to stand still.
        float spokes = l.PlowX * l.PlowDir / (4.85f * _scale) * 0.5f * 5f / MathF.Tau;
        int frame = (int)((spokes - MathF.Floor(spokes)) * PlowArt.Frames) % PlowArt.Frames;

        // The warning light flashes a little over twice a second.
        bool lit = Environment.TickCount64 % 440 < 220;
        uint[] picture = l.PlowDir > 0 ? (lit ? _plowLit : _plow)[frame] : (lit ? _plowLeftLit : _plowLeft)[frame];

        for(int y = 0; y < _plowH; y++)
        {
            int py = y0 + y;
            if((uint)py >= (uint)_h)
                continue;

            for(int x = 0; x < _plowW; x++)
            {
                // Stay inside this floor's own monitor, so the truck disappears at the screen edge.
                int px = x0 + x;
                if(px < l.Left || px >= l.Right || (uint)px >= (uint)_w)
                    continue;

                // Driving left, the picture is read back to front, which mirrors it.
                // (It has its own picture for that, with the lettering on its door reversed so that it still reads properly.)
                uint s = picture[y * _plowW + (l.PlowDir > 0 ? x : _plowW - 1 - x)];
                uint a = s >> 24;
                if(a == 0)
                    continue;

                uint* p = _px + (nint)py * _w + px;
                uint d = *p;
                uint inv = 255u - a;
                uint sr = ((s >> 16) & 0xFF) * a / 255u;
                uint sg = ((s >> 8) & 0xFF) * a / 255u;
                uint sb = (s & 0xFF) * a / 255u;
                *p = ((a + (d >> 24) * inv / 255u) << 24)
                    | ((sr + ((d >> 16) & 0xFF) * inv / 255u) << 16)
                    | ((sg + ((d >> 8) & 0xFF) * inv / 255u) << 8)
                    | (sb + (d & 0xFF) * inv / 255u);
            }
        }
    }

    // The penguin on top of a window, assembled from its separate pieces the way the rig has posed them.
    void DrawPenguin(Ledge l)
    {
        int n = l.H.Length;
        if(n == 0)
            return;

        PenguinRig rig = l.Rig;
        PenguinParts parts = _penguin;
        int dir = l.PenguinDir;
        int state = l.PenguinState;
        float dots = PenguinArt.Size * _scale;      // screen pixels per unit of the penguin's design grid

        // While it slides, the simulation tracks the tip of its nose; the puppet is built around its hips.
        float column = l.PenguinPos;
        if(state == Simulation.PenguinSliding)
            column -= dir * PenguinArt.SlideWidth * dots * 0.6f;

        // How deep the snow is just in front of it.
        int ahead = Math.Clamp((int)(column + dir * 10f * _scale), 0, n - 1);
        int here = Math.Clamp((int)column, 0, n - 1);
        float depth = 0f;
        for(int k = Math.Min(here, ahead); k <= Math.Max(here, ahead); k++)
            depth += l.H[k];

        depth /= Math.Abs(ahead - here) + 1;

        // On its feet it wades: it sinks into the snow, though never by more than a third of its height,
        // so that its legs disappear but the rest of it can still be seen. Once it has scraped the snow
        // away it is on the bare top of the window, and the leap glides from one down to the other.
        float sunk = MathF.Min(depth, PenguinArt.Height * dots * 0.33f);
        float standing = l.Top - depth + sunk;
        float ground = standing;
        if(state == Simulation.PenguinSliding || state == Simulation.PenguinGettingUp)
            ground = l.Top;
        else if(state == Simulation.PenguinDiving)
        {
            float along = Math.Clamp(l.PenguinT / Simulation.PenguinDiveTime, 0f, 1f);
            float flight = Math.Max(0f, (along - Simulation.PenguinCrouchShare) / (1f - Simulation.PenguinCrouchShare));
            ground = standing + (l.Top - standing) * flight * flight;
        }

        // Nothing is ever drawn below the top of the window, which is how it comes up from behind the
        // window and goes back down behind it. The snow itself is drawn afterwards, over the penguin,
        // which is what hides the part of it that is standing in the drift.
        int cutOff = l.Top;
        float originX = l.Left + column;
        float originY = ground + rig.Sink * PenguinArt.Height * dots;
        bool flip = dir < 0;

        // Turns a point given relative to the hips of an upright penguin into where it is now,
        // allowing for the body's tilt, squash and stretch.
        float radians = rig.Lean * MathF.PI / 180f;
        float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
        float JointX(float x, float y) => originX + dir * (rig.HipX + x * rig.Wide * cos - y * rig.Tall * sin) * dots;
        float JointY(float x, float y) => originY + (rig.HipY + x * rig.Wide * sin + y * rig.Tall * cos) * dots;

        float hipX = JointX(0f, 0f), hipY = JointY(0f, 0f);
        float neckX = JointX(PenguinArt.NeckX, PenguinArt.NeckY), neckY = JointY(PenguinArt.NeckX, PenguinArt.NeckY);
        float nearX = JointX(PenguinArt.NearShoulderX, PenguinArt.NearShoulderY), nearY = JointY(PenguinArt.NearShoulderX, PenguinArt.NearShoulderY);
        float farX = JointX(PenguinArt.FarShoulderX, PenguinArt.FarShoulderY), farY = JointY(PenguinArt.FarShoulderX, PenguinArt.FarShoulderY);
        float tailX = JointX(PenguinArt.TailX, PenguinArt.TailY), tailY = JointY(PenguinArt.TailX, PenguinArt.TailY);

        // The pale outlines go down first, so that no outline is ever drawn across another piece.
        BlitPart(parts.FlipperRim, farX, farY, rig.Lean + rig.FarWing, 1f, 1f, flip, l, cutOff);
        BlitPart(parts.BodyRim, hipX, hipY, rig.Lean, rig.Wide, rig.Tall, flip, l, cutOff);
        BlitPart(parts.HeadRim, neckX, neckY, rig.Lean + rig.Head, 1f, 1f, flip, l, cutOff);

        // Then the pieces themselves, from the back of the penguin to the front.
        BlitPart(parts.Flipper, farX, farY, rig.Lean + rig.FarWing, 1f, 1f, flip, l, cutOff);
        BlitPart(parts.Tail, tailX, tailY, rig.Lean + rig.Tail, 1f, 1f, flip, l, cutOff);
        BlitPart(parts.Body, hipX, hipY, rig.Lean, rig.Wide, rig.Tall, flip, l, cutOff);
        BlitPart(parts.Foot, originX + dir * rig.Foot0X * dots, originY + rig.Foot0Y * dots, rig.Foot0Turn, 1f, 1f, flip, l, cutOff);
        BlitPart(parts.Foot, originX + dir * rig.Foot1X * dots, originY + rig.Foot1Y * dots, rig.Foot1Turn, 1f, 1f, flip, l, cutOff);
        BlitPart(rig.Blink ? parts.HeadBlink : parts.Head, neckX, neckY, rig.Lean + rig.Head, 1f, 1f, flip, l, cutOff);

        // The near flipper lies across the body, so it keeps its own outline to stand out against it.
        BlitPart(parts.FlipperRim, nearX, nearY, rig.Lean + rig.NearWing, 1f, 1f, flip, l, cutOff);
        BlitPart(parts.Flipper, nearX, nearY, rig.Lean + rig.NearWing, 1f, 1f, flip, l, cutOff);
    }

    // Draws one piece of the penguin with its turning point at (cx, cy), turned by the given angle and
    // squashed or stretched, optionally mirrored. Because the piece can sit at any angle and any fraction
    // of a pixel, each screen pixel is traced back to where it falls on the piece and blended from the
    // four nearest dots there, which keeps slow movement smooth instead of jumping pixel by pixel.
    // Given a ledge, the piece is kept within that ledge's own window and hidden where another window is
    // in front. It is cut off below the given row.
    void BlitPart(PenguinPart part, float cx, float cy, float degrees, float wide, float tall, bool flip, Ledge? l, int cutOff, float fade = 1f)
    {
        float radians = degrees * MathF.PI / 180f;
        float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
        float reach = part.Reach * MathF.Max(wide, tall) + 2f;

        int x0 = (int)MathF.Floor(cx - reach), x1 = (int)MathF.Ceiling(cx + reach);
        int y0 = (int)MathF.Floor(cy - reach), y1 = (int)MathF.Ceiling(cy + reach);
        _dirty.Add(new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1));

        x0 = Math.Max(x0, Math.Max(0, l?.Left ?? 0));
        x1 = Math.Min(x1, Math.Min(_w, l?.Right ?? _w) - 1);
        y0 = Math.Max(y0, 0);
        y1 = Math.Min(y1, Math.Min(_h, cutOff) - 1);

        uint[] pixels = part.Pixels;
        int w = part.Width, h = part.Height;

        for(int y = y0; y <= y1; y++)
        {
            float dy = y + 0.5f - cy;
            for(int x = x0; x <= x1; x++)
            {
                if(l != null && l.Covered[x - l.Left])
                    continue;

                float dx = x + 0.5f - cx;
                if(flip)
                    dx = -dx;

                // Where this screen pixel falls on the piece.
                float u = (dx * cos + dy * sin) / wide + part.PivotX - 0.5f;
                float v = (-dx * sin + dy * cos) / tall + part.PivotY - 0.5f;
                if(u <= -1f || v <= -1f || u >= w || v >= h)
                    continue;

                int iu = (int)MathF.Floor(u), iv = (int)MathF.Floor(v);
                float fu = u - iu, fv = v - iv;
                uint p00 = (uint)iu < (uint)w && (uint)iv < (uint)h ? pixels[iv * w + iu] : 0u;
                uint p10 = (uint)(iu + 1) < (uint)w && (uint)iv < (uint)h ? pixels[iv * w + iu + 1] : 0u;
                uint p01 = (uint)iu < (uint)w && (uint)(iv + 1) < (uint)h ? pixels[(iv + 1) * w + iu] : 0u;
                uint p11 = (uint)(iu + 1) < (uint)w && (uint)(iv + 1) < (uint)h ? pixels[(iv + 1) * w + iu + 1] : 0u;
                if((p00 | p10 | p01 | p11) == 0u)
                    continue;

                // "fade" thins the whole piece out evenly, by weakening each of the four dots it is blended from.
                float w00 = (1f - fu) * (1f - fv) * fade, w10 = fu * (1f - fv) * fade, w01 = (1f - fu) * fv * fade, w11 = fu * fv * fade;
                uint a = (uint)((p00 >> 24) * w00 + (p10 >> 24) * w10 + (p01 >> 24) * w01 + (p11 >> 24) * w11);
                if(a == 0u)
                    continue;

                uint r = (uint)(((p00 >> 16) & 0xFF) * w00 + ((p10 >> 16) & 0xFF) * w10 + ((p01 >> 16) & 0xFF) * w01 + ((p11 >> 16) & 0xFF) * w11);
                uint g = (uint)(((p00 >> 8) & 0xFF) * w00 + ((p10 >> 8) & 0xFF) * w10 + ((p01 >> 8) & 0xFF) * w01 + ((p11 >> 8) & 0xFF) * w11);
                uint b = (uint)((p00 & 0xFF) * w00 + (p10 & 0xFF) * w10 + (p01 & 0xFF) * w01 + (p11 & 0xFF) * w11);

                uint* p = _px + (nint)y * _w + x;
                uint d = *p;
                uint inv = 255u - a;
                *p = ((a + (d >> 24) * inv / 255u) << 24)
                    | ((r + ((d >> 16) & 0xFF) * inv / 255u) << 16)
                    | ((g + ((d >> 8) & 0xFF) * inv / 255u) << 8)
                    | (b + (d & 0xFF) * inv / 255u);
            }
        }
    }

    public void Render(Simulation sim, List<Rectangle> hidden)
    {
        if(_px == null)
            return;

        // While frost is growing in or melting away its whole look changes, so the whole screen is repainted.
        if(_frost != null)
        {
            double now = _frostClock.Elapsed.TotalSeconds;
            float dt = (float)Math.Clamp(now - _frostLast, 0.0, 0.05);
            _frostLast = now;

            if(_frost.Advance(dt) || _repaintFrost)
            {
                PaintFrost();
                _dirty.Clear();
                _repaintFrost = false;
            }

            if(_frost.Gone)
            {
                _frost = null;
                new Span<uint>(_px, _w * _h).Clear();
                _dirty.Clear();
            }
        }

        // Wipe only what was drawn last frame. Clearing every pixel of a 4K screen each frame would be wasteful.
        foreach(Rectangle r in _dirty)
            ClearRect(r);
        _dirty.Clear();

        foreach(Ledge l in sim.Ledges)
        {
            if(IsHidden(hidden, (l.Left + l.Right) / 2, l.Top - 1))
                continue;

            // A penguin goes down before the snow of its own window, so that the drift is in front of it.
            if(l.PenguinState != 0)
                DrawPenguin(l);

            // Penguins in a snowball fight borrow the window's own penguin for a moment to be drawn.
            foreach(Simulation.Fighter f in sim.Fighters)
            {
                if(f.L == l)
                    DrawFighter(f);
            }

            // Likewise the iguana, which lands in the drift along the bottom of the screen.
            if(sim.IguanaState != 0 && sim.IguanaFloor == l)
                DrawIguana(sim, l);

            DrawLedge(l);
        }

        foreach(Ledge l in sim.Ledges)
        {
            if(IsHidden(hidden, (l.Left + l.Right) / 2, l.Top - 1))
                continue;

            if(l.PlowActive)
                DrawPlow(l);
        }

        DrawSnowballs(sim, hidden);

        // The lights hang in front of the windows but behind the falling snow.
        if(_lightsOn)
            DrawLights(hidden);

        for(int i = 0; i < sim.FlakeCount; i++)
        {
            ref Flake f = ref sim.Flakes[i];
            if(hidden.Count > 0 && IsHidden(hidden, (int)f.X, (int)f.Y))
                continue;

            if(f.Shape != 0 && f.Shape <= _shards.Length)
                DrawShard(ref f);
            else
                DrawFlake(ref f);
        }

        // On a frozen screen: the reminder of how to get out, then the scraper over everything, since it
        // stands in for the pointer.
        if(_frost != null && _frost.Target > 0f && !_creeping)
        {
            DrawHint();
            DrawScraper();
        }

        Present();
    }

    // Empties the overlay completely. Used when the snow is paused.
    public void Blank()
    {
        if(_px == null)
            return;

        new Span<uint>(_px, _w * _h).Clear();
        _dirty.Clear();
        _repaintFrost = true;   // any frost is put back when drawing resumes
        Present();
    }

    // Other always-on-top windows can end up above this one, so it re-asserts itself now and then.
    public void KeepOnTop()
    {
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    static bool IsHidden(List<Rectangle> hidden, int x, int y)
    {
        foreach(Rectangle r in hidden)
        {
            if(r.Contains(x, y))
                return true;
        }

        return false;
    }

    void ClearRect(Rectangle r)
    {
        int x0 = Math.Max(0, r.Left);
        int y0 = Math.Max(0, r.Top);
        int x1 = Math.Min(_w, r.Right);
        int y1 = Math.Min(_h, r.Bottom);
        if(x1 <= x0)
            return;

        if(_frost == null)
        {
            for(int y = y0; y < y1; y++)
                new Span<uint>(_px + (nint)y * _w + x0, x1 - x0).Clear();

            return;
        }

        // With frost on the screen, "wiping" means putting the frost back, not clearing to nothing.
        Frost frost = _frost;
        for(int y = y0; y < y1; y++)
        {
            int row = y * _w;
            uint* line = _px + (nint)row;
            for(int x = x0; x < x1; x++)
                line[x] = frost.Pixel(row + x);
        }
    }

    // ---------------------------------------------------------------- frost

    // Frosts over the given monitors (in overlay pixels). Normally it creeps in from the edges; with
    // "instant" it is simply there, which is used to put it back after the monitor layout changes.
    //
    // A frozen screen works differently from the snow. The snow lets every click pass through to
    // whatever is underneath. The frost covers the screen completely, so while it is on, this window
    // takes the mouse itself: the pointer becomes an ice scraper, and dragging with the button held
    // down scrapes the frost off.
    public void Freeze(Rectangle[] screens, bool instant)
    {
        if(_px == null)
            return;

        _frost = new Frost(_w, _h, screens, _scale);
        if(instant)
            _frost.FinishGrowing();

        _frostLast = _frostClock.Elapsed.TotalSeconds;
        _repaintFrost = true;
        _frostScreens = screens;
        _creeping = false;

        // The real pointer is swapped for an invisible one, and the scraper is drawn where it would be.
        SetClickThrough(false);
        _blank ??= new Cursor(new Bitmap(32, 32).GetHicon());
        Cursor = _blank;
        _pile = 0f;
    }

    // Starts the frost creeping in slowly, for when the computer has been left alone. Until it has
    // covered the screen it is only a picture: the mouse still works on whatever is underneath, and the
    // pointer is left as it is. BeginScraping() is called once it is complete.
    bool _creeping;

    public void FreezeSlowly(Rectangle[] screens, float seconds)
    {
        if(_px == null)
            return;

        _frost = new Frost(_w, _h, screens, _scale);
        _frost.GrowSeconds = seconds;
        _frostLast = _frostClock.Elapsed.TotalSeconds;
        _repaintFrost = true;
        _frostScreens = screens;
        _creeping = true;
        _pile = 0f;
    }

    // True once a slow freeze has covered the whole screen.
    public bool FrozenOver => _frost != null && _frost.Target > 0f && _frost.Grown >= 1f;

    // Turns a finished slow freeze into an ordinary frozen screen: the frost takes the mouse and the
    // pointer becomes the scraper.
    public void BeginScraping()
    {
        _creeping = false;
        SetClickThrough(false);
        _blank ??= new Cursor(new Bitmap(32, 32).GetHicon());
        Cursor = _blank;
    }

    public void Thaw()
    {
        _creeping = false;
        if(_frost != null)
            _frost.Target = 0f;

        EndFreezeMode();
    }

    // Back to how the snow works: clicks pass through again and the pointer is the ordinary one.
    void EndFreezeMode()
    {
        _scraping = false;
        _pile = 0f;
        if(IsHandleCreated)
        {
            Capture = false;
            SetClickThrough(true);
            Cursor = Cursors.Default;
        }
    }

    void SetClickThrough(bool on)
    {
        if(!IsHandleCreated)
            return;

        int style = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
        int wanted = on ? style | Native.WS_EX_TRANSPARENT : style & ~Native.WS_EX_TRANSPARENT;
        if(wanted != style)
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, wanted);
    }

    // Scraping only happens while the left button is held down and the mouse is moving.
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if(_frost != null && _frost.Target > 0f && e.Button == MouseButtons.Left)
        {
            _scraping = true;
            _scrapeFrom = e.Location;
            _stroke++;
            Capture = true;     // keep getting the mouse for the whole drag
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(_frost != null)
        {
            // The scraper swings round to face the way it is being moved, a little at a time so it
            // turns smoothly instead of snapping.
            float dx = e.X - _scrapeFrom.X, dy = e.Y - _scrapeFrom.Y;
            float distance = MathF.Sqrt(dx * dx + dy * dy);
            if(distance >= 1.5f)
            {
                // How fast it is going, smoothed so that one jerky reading does not throw it.
                double now = _frostClock.Elapsed.TotalSeconds;
                double since = now - _lastMove;
                _lastMove = now;
                if(since > 0.0005 && since < 0.25)
                    _pushSpeed += (MathF.Min(distance / (float)since, 4000f * _scale) - _pushSpeed) * 0.4f;

                float turn = MathF.Min(1f, distance / (18f * _scale));
                float x = _pushX + (dx / distance - _pushX) * turn, y = _pushY + (dy / distance - _pushY) * turn;
                float length = MathF.Sqrt(x * x + y * y);
                if(length > 0.001f)
                {
                    _pushX = x / length;
                    _pushY = y / length;
                }
            }

            if(_scraping)
            {
                int came = _frost.Scrape(_scrapeFrom.X, _scrapeFrom.Y, e.X, e.Y, BladeHalf, _stroke, out Rectangle touched);
                if(!touched.IsEmpty)
                    _dirty.Add(touched);

                _pile = MathF.Min(_pile + came, 90f);
            }

            if(_scraping || distance >= 1.5f)
                _scrapeFrom = e.Location;
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if(e.Button == MouseButtons.Left)
        {
            _scraping = false;
            Capture = false;
        }

        base.OnMouseUp(e);
    }

    // Lets some of the ice riding on the blade come off, and says how much, where the blade is, which way
    // it faces, how wide it is and how fast it is going, so the app can throw it. A fifth of the heap goes
    // each frame, so it builds up while scraping and trickles away once the scraping stops.
    public int TakeShavings(out Point at, out float pushX, out float pushY, out float half, out float speed)
    {
        at = Pointer;
        pushX = _pushX;
        pushY = _pushY;
        half = BladeHalf;
        speed = _pushSpeed;
        _pushSpeed *= 0.9f;     // with no fresh movement, it is taken to be slowing to a stop

        int count = _pile <= 0f ? 0 : Math.Min(12, (int)MathF.Ceiling(_pile * 0.2f));
        _pile = MathF.Max(0f, _pile - count);

        return count;
    }

    // A shaving of ice, turned to wherever it has tumbled to. It catches the light as it turns: bright
    // when it is face-on, faint when it is edge-on, which is what makes falling ice glitter.
    void DrawShard(ref Flake f)
    {
        float glint = 0.55f + 0.45f * MathF.Abs(MathF.Cos(f.Turn * 0.0122f + f.Phase));

        // No two are alike: each has its own size and proportions, and half are mirror images.
        // (These are worked out from a number each piece keeps for its whole life, so they never change mid-fall.)
        float size = 0.5f + 0.6f * Frac(f.Phase * 7.31f);
        float squash = 0.7f + 0.6f * Frac(f.Phase * 3.17f);
        BlitPart(_shards[f.Shape - 1], f.X, f.Y, f.Turn, size, size * squash, Frac(f.Phase * 11.9f) < 0.5f, null, int.MaxValue, glint * f.Alpha / 255f);
    }

    static float Frac(float value)
    {
        return value - MathF.Floor(value);
    }

    // The scraper comes in five sizes. Turning the mouse wheel on a frozen screen steps through them,
    // and the app is told so that it can remember the choice.
    static readonly float[] ScraperSizes = { 0.7f, 1f, 1.45f, 2f, 2.7f };
    public const int ScraperSizeCount = 5;
    int _scraperStep = 1;
    public event Action<int>? ScraperResized;

    float BladeHalf => ScraperArt.BladeHalf * ScraperArt.Size * ScraperSizes[_scraperStep] * _scale;

    public void SetScraperSize(int step)
    {
        step = Math.Clamp(step, 0, ScraperSizeCount - 1);
        if(step == _scraperStep)
            return;

        _scraperStep = step;
        if(_scale > 0f)
            _scraperPart = ScraperArt.Build(_scale * ScraperSizes[step]);
    }

    // Makes the scraper one size bigger (+1) or smaller (-1).
    public void ResizeScraper(int by)
    {
        int before = _scraperStep;
        SetScraperSize(_scraperStep + by);
        if(_scraperStep != before)
            ScraperResized?.Invoke(_scraperStep);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if(_frost != null && _frost.Target > 0f && e.Delta != 0)
            ResizeScraper(e.Delta > 0 ? 1 : -1);

        base.OnMouseWheel(e);
    }

    // The reminder at the bottom of each frozen monitor. It comes in as the frost finishes arriving.
    void DrawHint()
    {
        if(_frost == null || _hintW == 0)
            return;

        float shown = Math.Clamp((_frost.Grown - 0.6f) / 0.4f, 0f, 1f);
        if(shown <= 0f)
            return;

        uint strength = (uint)(shown * 255f);
        foreach(Rectangle s in _frostScreens)
        {
            int x0 = s.Left + (s.Width - _hintW) / 2;
            int y0 = s.Bottom - _hintH - (int)(96f * _scale);
            if(x0 < 0 || y0 < 0 || x0 + _hintW > _w || y0 + _hintH > _h)
                continue;

            _dirty.Add(new Rectangle(x0, y0, _hintW, _hintH));
            for(int y = 0; y < _hintH; y++)
            {
                uint* row = _px + (nint)(y0 + y) * _w + x0;
                for(int x = 0; x < _hintW; x++)
                {
                    uint p = _hint[y * _hintW + x];
                    uint a = (p >> 24) * strength / 255u;
                    if(a == 0u)
                        continue;

                    uint d = row[x];
                    uint inv = 255u - a;
                    row[x] = ((a + (d >> 24) * inv / 255u) << 24)
                        | ((((p >> 16) & 0xFF) * strength / 255u + ((d >> 16) & 0xFF) * inv / 255u) << 16)
                        | ((((p >> 8) & 0xFF) * strength / 255u + ((d >> 8) & 0xFF) * inv / 255u) << 8)
                        | ((p & 0xFF) * strength / 255u + (d & 0xFF) * inv / 255u);
                }
            }
        }
    }

    // Draws the scraper at the pointer, facing the way it is being pushed, with the frost it has scraped
    // up heaped along the front of its blade.
    void DrawScraper()
    {
        float x = Pointer.X, y = Pointer.Y;
        float half = BladeHalf;
        float nx = -_pushY, ny = _pushX;

        // Pressed against the glass and moving, it judders a little, the way a real scraper chatters on ice.
        if(_scraping && _pile > 0.5f)
        {
            float judder = MathF.Sin((float)_frostClock.Elapsed.TotalSeconds * 95f) * 0.9f * _scale;
            x += nx * judder;
            y += ny * judder;
        }

        // The heap on the blade: a row of white lumps along its edge, more and bigger the more it carries.
        int lumps = Math.Min(18, (int)(_pile * 0.6f));
        for(int i = 0; i < lumps; i++)
        {
            // Each lump keeps its own place along the blade from frame to frame.
            float along = ((i * 37 % 19) / 9f - 1f) * 0.92f;
            float ahead = (1.5f + (i * 53 % 7)) * _scale;
            Flake lump = default;
            lump.X = x + nx * along * half + _pushX * ahead;
            lump.Y = y + ny * along * half + _pushY * ahead;
            lump.Sprite = (byte)(2 + i * 29 % 4);
            lump.Alpha = 245;
            lump.Ice = i % 3 != 0;      // mostly blue-grey so the heap shows, with some white through it
            DrawFlake(ref lump);
        }

        // Held just off the glass it is drawn a touch larger; pressed down, at its true size.
        float lifted = _scraping ? 1f : 1.07f;
        float degrees = MathF.Atan2(_pushY, _pushX) * 180f / MathF.PI;
        BlitPart(_scraperPart, x, y, degrees, lifted, lifted, false, null, int.MaxValue);
    }

    void PaintFrost()
    {
        if(_frost == null)
            return;

        Frost frost = _frost;
        int count = _w * _h;
        for(int i = 0; i < count; i++)
            _px[i] = frost.Pixel(i);
    }

    // The three layers of a drift, oldest at the bottom: pale blue, a lighter blue, then fresh white on top.
    const uint BaseSnow = 0xFFBCCEEC;
    const uint MiddleSnow = 0xFFDCE6F7;
    const uint FreshSnow = 0xFFFCFDFF;

    void DrawLedge(Ledge l)
    {
        int tallest = (int)l.MaxH + 2;
        _dirty.Add(new Rectangle(l.Left, l.Top - tallest, l.Width, tallest));

        float[] heights = l.H;
        bool[] covered = l.Covered;

        for(int k = 0; k < heights.Length; k++)
        {
            float h = heights[k];
            if(h < 0.04f || covered[k])
                continue;

            int x = l.Left + k;
            if((uint)x >= (uint)_w)
                continue;

            // Where one layer gives way to the next, measured up from the ledge. The boundaries wander
            // gently from column to column, so the layers look settled and not ruled with a pen.
            float c = k / _scale;
            float first = h * (0.30f + 0.07f * MathF.Sin(c * 0.021f + 1.3f) + 0.04f * MathF.Sin(c * 0.067f));
            float second = h * (0.62f + 0.08f * MathF.Sin(c * 0.017f + 4.1f) + 0.04f * MathF.Sin(c * 0.051f + 2f));

            int full = (int)h;
            int yTop = l.Top - full;
            for(int y = Math.Max(0, yTop); y < l.Top && y < _h; y++)
            {
                // How far this pixel's middle is above the ledge.
                float up = l.Top - y - 0.5f;
                uint colour;
                if(up < first - 0.5f)
                    colour = BaseSnow;
                else if(up < first + 0.5f)
                    colour = Mix(BaseSnow, MiddleSnow, up - first + 0.5f);
                else if(up < second - 0.5f)
                    colour = MiddleSnow;
                else if(up < second + 0.5f)
                    colour = Mix(MiddleSnow, FreshSnow, up - second + 0.5f);
                else
                    colour = FreshSnow;

                _px[(nint)y * _w + x] = colour;
            }

            // The top pixel is drawn partly see-through to match the fractional height, which keeps
            // the surface of the drift smooth instead of stepped. It is blended over whatever is already
            // there, which may be a penguin standing in the snow.
            int yEdge = yTop - 1;
            uint a = (uint)((h - full) * 255f);
            if(a > 4 && (uint)yEdge < (uint)_h)
            {
                uint* edge = _px + (nint)yEdge * _w + x;
                uint under = *edge;
                uint inv = 255u - a;
                *edge = ((a + (under >> 24) * inv / 255u) << 24)
                    | ((a + ((under >> 16) & 0xFF) * inv / 255u) << 16)
                    | ((a + ((under >> 8) & 0xFF) * inv / 255u) << 8)
                    | (a + (under & 0xFF) * inv / 255u);
            }
        }
    }

    // A colour part of the way from one solid colour to another (0 = all "from", 1 = all "to").
    static uint Mix(uint from, uint to, float amount)
    {
        uint r = (uint)(((from >> 16) & 0xFF) + (((to >> 16) & 0xFF) - (float)((from >> 16) & 0xFF)) * amount);
        uint g = (uint)(((from >> 8) & 0xFF) + (((to >> 8) & 0xFF) - (float)((from >> 8) & 0xFF)) * amount);
        uint b = (uint)((from & 0xFF) + ((to & 0xFF) - (float)(from & 0xFF)) * amount);

        return 0xFF000000u | (r << 16) | (g << 8) | b;
    }

    void DrawFlake(ref Flake f)
    {
        Sprite s = _sprites[f.Sprite];
        int size = s.Size;
        int x0 = (int)MathF.Round(f.X) - size / 2;
        int y0 = (int)MathF.Round(f.Y) - size / 2;
        if(x0 < 0 || y0 < 0 || x0 + size > _w || y0 + size > _h)
            return;

        _dirty.Add(new Rectangle(x0, y0, size, size));

        byte[] alpha = s.Alpha;
        uint strength = f.Alpha;

        // Snow is white. Chips of ice are a blue-grey, so that they show against white frost.
        uint red = f.Ice ? 108u : 255u, green = f.Ice ? 152u : 255u, blue = f.Ice ? 204u : 255u;

        for(int y = 0; y < size; y++)
        {
            uint* row = _px + (nint)(y0 + y) * _w + x0;
            for(int x = 0; x < size; x++)
            {
                uint a = alpha[y * size + x] * strength / 255u;
                if(a == 0)
                    continue;

                // Blended over whatever is already there. The colour values are stored already
                // multiplied by their transparency, which is the form Windows expects.
                uint d = row[x];
                uint inv = 255u - a;
                uint da = a + (d >> 24) * inv / 255u;
                uint dr = red * a / 255u + ((d >> 16) & 0xFF) * inv / 255u;
                uint dg = green * a / 255u + ((d >> 8) & 0xFF) * inv / 255u;
                uint db = blue * a / 255u + (d & 0xFF) * inv / 255u;
                row[x] = (da << 24) | (dr << 16) | (dg << 8) | db;
            }
        }
    }

    void Present()
    {
        if(_px == null || !IsHandleCreated)
            return;

        POINT destination;
        destination.X = _origin.X;
        destination.Y = _origin.Y;
        SIZE size;
        size.Cx = _w;
        size.Cy = _h;
        POINT source = default;
        BLENDFUNCTION blend;
        blend.BlendOp = Native.AC_SRC_OVER;
        blend.BlendFlags = 0;
        blend.SourceConstantAlpha = 255;
        blend.AlphaFormat = Native.AC_SRC_ALPHA;

        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        Native.UpdateLayeredWindow(Handle, screenDc, ref destination, ref size, _memDc, ref source, 0, ref blend, Native.ULW_ALPHA);
        Native.ReleaseDC(IntPtr.Zero, screenDc);
    }

    void FreeBuffer()
    {
        if(_memDc != IntPtr.Zero)
        {
            Native.SelectObject(_memDc, _oldBitmap);
            Native.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }

        if(_bitmap != IntPtr.Zero)
        {
            Native.DeleteObject(_bitmap);
            _bitmap = IntPtr.Zero;
        }

        _px = null;
    }

    // A penguin in a snowball fight is drawn by the same routine as any other. That routine reads the
    // penguin from the window it is on, so the fighter is put there, drawn, and what was there put back.
    void DrawFighter(Simulation.Fighter f)
    {
        Ledge l = f.L;
        (int state, float pos, int dir, float t, PenguinRig rig) = (l.PenguinState, l.PenguinPos, l.PenguinDir, l.PenguinT, l.Rig);
        (l.PenguinState, l.PenguinPos, l.PenguinDir, l.PenguinT, l.Rig) = (f.State, f.Pos, f.Dir, f.T, f.Rig);
        DrawPenguin(l);
        (l.PenguinState, l.PenguinPos, l.PenguinDir, l.PenguinT, l.Rig) = (state, pos, dir, t, rig);
    }

    // Snowballs in the air: a white ball with a blue-grey edge and shadow side, so it shows on any background.
    void DrawSnowballs(Simulation sim, List<Rectangle> hidden)
    {
        float r = 4.2f * _scale;
        foreach(Simulation.Snowball ball in sim.Snowballs)
        {
            if(IsHidden(hidden, (int)ball.X, (int)ball.Y))
                continue;

            _dirty.Add(new Rectangle((int)(ball.X - r) - 3, (int)(ball.Y - r) - 3, (int)(2f * r) + 7, (int)(2f * r) + 7));
            Disc(ball.X, ball.Y, r + 0.9f * _scale, r + 0.9f * _scale, 0x8FA6C8, 1f, false);
            Disc(ball.X, ball.Y, r, r, 0xDCE6F5, 1f, false);
            Disc(ball.X - 0.6f * _scale, ball.Y - 0.7f * _scale, r * 0.72f, r * 0.72f, 0xFFFFFF, 1f, false);
        }
    }

    IguanaParts _iguana = new();

    // The iguana puppet: each piece is placed at its joint and turned, working outward from the body.
    // It is drawn before the snow of the drift it is in, so the drift hides whatever is down in it, and
    // nothing of it is ever drawn below the bottom edge of that drift.
    void DrawIguana(Simulation sim, Ledge floor)
    {
        IguanaParts parts = _iguana;
        int dir = sim.IguanaDir;
        bool flip = dir < 0;
        int cutOff = floor.Top;
        float dots = IguanaArt.Size * _scale;
        float wide = sim.IguanaWide, tall = sim.IguanaTall;
        float lean = sim.IguanaLean;

        // Turns a point measured from the middle of the body into where it is on screen.
        float radians = lean * MathF.PI / 180f;
        float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
        float JointX(float x, float y) => sim.IguanaX + dir * (x * wide * cos - y * tall * sin) * dots;
        float JointY(float x, float y) => sim.IguanaY + (x * wide * sin + y * tall * cos) * dots;

        // A leg reaches from its hip to wherever its foot is, bending at the knee. Given the hip and
        // the foot, there is only one place the knee can be (on one side or the other): front legs
        // bend with the knee to the rear, like an elbow, and back legs with the knee to the front.
        void Leg(int which, bool far)
        {
            bool front = which < 2;
            float hx = JointX(front ? IguanaArt.FrontHipX : IguanaArt.BackHipX, IguanaArt.HipY) + (far ? dir * 1.2f * dots : 0f);
            float hy = JointY(front ? IguanaArt.FrontHipX : IguanaArt.BackHipX, IguanaArt.HipY);
            float fx = sim.IguanaFootX[which] + (far ? dir * 1.2f * dots : 0f), fy = sim.IguanaFootY[which];

            float upper = IguanaArt.ThighLength * dots, lower = IguanaArt.ShinLength * dots;
            float dx = fx - hx, dy = fy - hy;
            float span = Math.Clamp(MathF.Sqrt(dx * dx + dy * dy), MathF.Abs(upper - lower) + 0.5f, upper + lower - 0.5f);
            float toFoot = MathF.Atan2(dy, dx);
            float bend = MathF.Acos(Math.Clamp((upper * upper + span * span - lower * lower) / (2f * upper * span), -1f, 1f));
            float thighWay = toFoot + bend * (front ? 1f : -1f) * dir;
            float kx = hx + MathF.Cos(thighWay) * upper, ky = hy + MathF.Sin(thighWay) * upper;
            float shinWay = MathF.Atan2(hy + MathF.Sin(toFoot) * span - ky, hx + MathF.Cos(toFoot) * span - kx);

            // Each piece was painted hanging straight down, so it is turned from "down" to the way it must point.
            float thighTurn = MathF.Atan2(-MathF.Cos(thighWay) * dir, MathF.Sin(thighWay)) * 180f / MathF.PI;
            float shinTurn = MathF.Atan2(-MathF.Cos(shinWay) * dir, MathF.Sin(shinWay)) * 180f / MathF.PI;
            BlitPart(far ? parts.FarShin : parts.Shin, kx, ky, shinTurn, 1f, 1f, flip, floor, cutOff);
            BlitPart(far ? parts.FarThigh : parts.Thigh, hx, hy, thighTurn, 1f, 1f, flip, floor, cutOff);
        }

        // The legs on the far side first, since the body hides the tops of them.
        Leg(1, true);
        Leg(3, true);

        // The tail, from its tip inward, so that each length tucks under the one ahead of it.
        float a1 = lean + sim.IguanaTail[0], a2 = a1 + sim.IguanaTail[1], a3 = a2 + sim.IguanaTail[2];
        float x1 = JointX(IguanaArt.TailX, IguanaArt.TailY), y1 = JointY(IguanaArt.TailX, IguanaArt.TailY);
        float length = IguanaArt.TailLength * dots;
        float x2 = x1 - dir * MathF.Cos(a1 * MathF.PI / 180f) * length, y2 = y1 - MathF.Sin(a1 * MathF.PI / 180f) * length;
        float x3 = x2 - dir * MathF.Cos(a2 * MathF.PI / 180f) * length, y3 = y2 - MathF.Sin(a2 * MathF.PI / 180f) * length;
        BlitPart(parts.Tail3, x3, y3, a3, 1f, 1f, flip, floor, cutOff);
        BlitPart(parts.Tail2, x2, y2, a2, 1f, 1f, flip, floor, cutOff);
        BlitPart(parts.Tail1, x1, y1, a1, 1f, 1f, flip, floor, cutOff);

        BlitPart(sim.IguanaBlink ? parts.HeadBlink : parts.Head, JointX(IguanaArt.NeckX, IguanaArt.NeckY), JointY(IguanaArt.NeckX, IguanaArt.NeckY), lean + sim.IguanaHead, 1f, 1f, flip, floor, cutOff);
        BlitPart(parts.Body, sim.IguanaX, sim.IguanaY, lean, wide, tall, flip, floor, cutOff);

        // And the near legs over the top.
        Leg(0, false);
        Leg(2, false);
    }

    // ---------------------------------------------------------------- Christmas lights

    bool _lightsOn;
    Rectangle[] _lightScreens = Array.Empty<Rectangle>();

    // The colours of the bulbs, in the order they come along the string.
    static readonly uint[] BulbColours = { 0xFF3A30, 0x30DC5A, 0xFFBE28, 0x3C8CFF, 0xFF5AC8 };

    // Switches the string of lights along the top of each monitor on or off.
    public void SetLights(bool on, Rectangle[] screens)
    {
        _lightsOn = on;
        _lightScreens = screens;
    }

    // A string of coloured bulbs strung across the top of each monitor in a row of shallow swags,
    // each bulb glowing and fading in its own time.
    void DrawLights(List<Rectangle> hidden)
    {
        float time = (float)_frostClock.Elapsed.TotalSeconds;
        float sag = 15f * _scale, top = 3f * _scale, thick = 1.5f * _scale;
        int bulb = 0;

        foreach(Rectangle s in _lightScreens)
        {
            if(s.Width <= 0 || IsHidden(hidden, s.Left + s.Width / 2, s.Top + 2))
                continue;

            int height = (int)(top + sag + 25f * _scale);
            _dirty.Add(new Rectangle(s.Left, s.Top, s.Width, height));

            // The string is pinned up at even intervals and hangs in a curve between the pins.
            int swags = Math.Max(1, (int)MathF.Round(s.Width / (175f * _scale)));
            float swag = s.Width / (float)swags;

            // The wire, a column of the screen at a time.
            for(int x = s.Left; x < s.Right; x++)
            {
                float along = (x - s.Left + 0.5f) / swag;
                along -= MathF.Floor(along);
                float y = s.Top + top + sag * 4f * along * (1f - along);
                for(int py = (int)(y - thick); py <= (int)(y + thick) + 1; py++)
                    Blend(x, py, 0x1C4428, Math.Clamp(thick / 2f + 0.5f - MathF.Abs(py + 0.5f - y), 0f, 1f) * 0.95f);
            }

            // The bulbs, evenly spaced along each swag.
            int perSwag = Math.Max(2, (int)MathF.Round(swag / (34f * _scale)));
            for(int i = 0; i < swags; i++)
            {
                for(int j = 0; j < perSwag; j++, bulb++)
                {
                    float along = (j + 0.5f) / perSwag;
                    float x = s.Left + (i + along) * swag;
                    float y = s.Top + top + sag * 4f * along * (1f - along);

                    // Each bulb has its own slow rhythm, so the string twinkles instead of pulsing as one.
                    float rhythm = 1.3f + (bulb * 37 % 11) * 0.17f;
                    float glow = 0.55f + 0.45f * MathF.Sin(time * rhythm + bulb * 2.4f);

                    // At the top of each swell it flares for a moment, which is the twinkle.
                    float flare = glow * glow * glow * glow;
                    uint colour = BulbColours[bulb % BulbColours.Length];

                    // The halo of light around it, the socket holding it to the wire, the bulb, and a glint on the glass.
                    Disc(x, y + 6.5f * _scale, 16f * _scale, 16f * _scale, colour, 0.3f * glow + 0.4f * flare, true);
                    Disc(x, y + 6.5f * _scale, 8f * _scale, 8f * _scale, colour, 0.2f * glow + 0.35f * flare, true);
                    Disc(x, y + 1.2f * _scale, 1.9f * _scale, 1.9f * _scale, 0x20382A, 1f, false);
                    Disc(x, y + 6.5f * _scale, 3.3f * _scale, 4.7f * _scale, Dim(colour, 0.45f + 0.55f * glow), 0.96f, false);

                    // Lit, the middle of the bulb burns nearly white, as a real filament does through coloured glass.
                    Disc(x, y + 6.8f * _scale, 2.6f * _scale, 3.6f * _scale, 0xFFFFFF, 0.15f * glow + 0.5f * flare, true);
                    Disc(x - 1.1f * _scale, y + 4.9f * _scale, 1f * _scale, 1.4f * _scale, 0xFFFFFF, 0.25f + 0.5f * glow, false);
                }
            }
        }
    }

    static uint Dim(uint colour, float by)
    {
        return ((uint)(((colour >> 16) & 0xFF) * by) << 16) | ((uint)(((colour >> 8) & 0xFF) * by) << 8) | (uint)((colour & 0xFF) * by);
    }

    // An oval of one colour. "soft" fades it away evenly from the middle to the edge, for a glow;
    // otherwise it is solid with a smooth edge.
    void Disc(float cx, float cy, float rx, float ry, uint colour, float strength, bool soft)
    {
        for(int y = (int)(cy - ry) - 1; y <= (int)(cy + ry) + 1; y++)
        {
            for(int x = (int)(cx - rx) - 1; x <= (int)(cx + rx) + 1; x++)
            {
                float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float cover = soft ? (1f - d) * (1f - d) : (1f - d) * MathF.Min(rx, ry) + 0.5f;
                if(d < 1f || !soft)
                    Blend(x, y, colour, Math.Clamp(cover, 0f, 1f) * strength);
            }
        }
    }

    // Lays one dot of colour over whatever is already at that point of the screen.
    void Blend(int x, int y, uint colour, float strength)
    {
        if(strength <= 0f || (uint)x >= (uint)_w || (uint)y >= (uint)_h)
            return;

        uint a = (uint)(strength * 255f);
        uint* p = _px + (nint)y * _w + x;
        uint d = *p;
        uint inv = 255u - a;
        *p = ((a + (d >> 24) * inv / 255u) << 24)
            | ((((colour >> 16) & 0xFF) * a / 255u + ((d >> 16) & 0xFF) * inv / 255u) << 16)
            | ((((colour >> 8) & 0xFF) * a / 255u + ((d >> 8) & 0xFF) * inv / 255u) << 8)
            | ((colour & 0xFF) * a / 255u + (d & 0xFF) * inv / 255u);
    }

    protected override void Dispose(bool disposing)
    {
        FreeBuffer();
        base.Dispose(disposing);
    }
}
