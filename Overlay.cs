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
    uint[] _plow = Array.Empty<uint>();
    int _plowW, _plowH;
    uint[] _penguinStand = Array.Empty<uint>();
    uint[][] _penguinSlides = Array.Empty<uint[]>();
    uint[][] _penguinPoses = Array.Empty<uint[]>();
    int _standW, _standH, _slideW, _slideH, _poseW, _poseH;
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

        _plow = PlowArt.Build(scale, out _plowW, out _plowH);
        _penguinStand = PenguinArt.BuildStanding(scale, out _standW, out _standH);
        _penguinSlides = PenguinArt.BuildSlides(scale, out _slideW, out _slideH);
        _penguinPoses = PenguinArt.BuildPoses(scale, out _poseW, out _poseH);
        _scale = scale;
    }

    // The snowplow truck, drawn standing on its floor with its blade at the plow's position.
    void DrawPlow(Ledge l)
    {
        int x0 = l.PlowDir > 0 ? (int)l.PlowX - _plowW : (int)l.PlowX;
        int y0 = l.Top - _plowH;
        _dirty.Add(new Rectangle(x0, y0, _plowW, _plowH));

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
                uint s = _plow[y * _plowW + (l.PlowDir > 0 ? x : _plowW - 1 - x)];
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

    // The penguin on top of a window, in whichever pose its current stage calls for.
    void DrawPenguin(Ledge l)
    {
        int n = l.H.Length;
        if(n == 0)
            return;

        int dir = l.PenguinDir;
        int state = l.PenguinState;
        float t = l.PenguinT;

        if(state == Simulation.PenguinSliding)
        {
            // On its belly, nose at the penguin's position, lying on the scraped ledge. Its flipper
            // paddles and its feet flutter, and it rides up a touch as it goes over lumps.
            int nose = l.Left + (int)l.PenguinPos;
            uint[] picture = _penguinSlides[(int)(t * 7f) % PenguinArt.SlideFrames];
            int bump = (int)(MathF.Abs(MathF.Sin(l.PenguinPos * 0.11f / _scale)) * 1.3f * _scale);
            Blit(picture, _slideW, _slideH, dir > 0 ? nose - _slideW : nose, l.Top - _slideH - bump, dir < 0, l, int.MaxValue);
            return;
        }

        // On its feet it stands on the surface of the snow, sunk in a little.
        float surface = l.Top - l.H[Math.Clamp((int)l.PenguinPos, 0, n - 1)] + 1.5f * _scale;
        float centre = l.Left + l.PenguinPos;

        if(state == Simulation.PenguinRising)
        {
            // Rises out of the snow: drawn lower at first, with the part below the surface cut off.
            float rise = Math.Clamp(t / Simulation.PenguinRiseTime, 0f, 1f);
            float bottom = surface + (1f - rise) * _standH;
            Blit(_penguinStand, _standW, _standH, (int)centre - _standW / 2, (int)bottom - _standH, dir < 0, l, (int)surface);
            return;
        }

        int frame;
        float ground = surface;
        float lift = 0f;
        int cutOff = int.MaxValue;
        float step = l.PenguinPhase / MathF.Tau;

        if(state == Simulation.PenguinWaddling)
        {
            frame = PenguinArt.WalkStart + (int)(step * PenguinArt.WalkFrames) % PenguinArt.WalkFrames;
            lift = MathF.Abs(MathF.Sin(l.PenguinPhase)) * 0.8f * _scale;
        }
        else if(state == Simulation.PenguinRunning)
        {
            // A jog while it is still building speed, a full sprint once it is most of the way there.
            // Each stride has a bounce in it, bigger at a sprint.
            bool sprint = l.PenguinSpeed > 0.6f * Simulation.PenguinTopSpeed * _scale;
            frame = (sprint ? PenguinArt.SprintStart : PenguinArt.JogStart) + (int)(step * PenguinArt.RunFrames) % PenguinArt.RunFrames;
            lift = MathF.Abs(MathF.Sin(l.PenguinPhase)) * (sprint ? 2.6f : 1.8f) * _scale;
        }
        else if(state == Simulation.PenguinDiving)
        {
            float progress = Math.Clamp(t / Simulation.PenguinDiveTime, 0f, 0.999f);
            if(progress < Simulation.PenguinCrouchShare)
                frame = PenguinArt.CrouchFrame;
            else
            {
                // The leap: up and over, coming down from the top of the snow onto the ledge.
                float flight = (progress - Simulation.PenguinCrouchShare) / (1f - Simulation.PenguinCrouchShare);
                frame = PenguinArt.DiveStart + (int)(flight * PenguinArt.DiveFrames);
                lift = MathF.Sin(flight * MathF.PI) * 10f * _scale;
                ground = surface + (l.Top - surface) * flight * flight;
            }
        }
        else if(state == Simulation.PenguinGettingUp)
        {
            // The dive in reverse: from flat on its belly back up onto its feet.
            float progress = Math.Clamp(t / Simulation.PenguinGetUpTime, 0f, 0.999f);
            frame = PenguinArt.DiveStart + PenguinArt.DiveFrames - 1 - (int)(progress * PenguinArt.DiveFrames);
            ground = l.Top;
        }
        else if(state == Simulation.PenguinSpreading)
        {
            // The flippers come up over the first part, then two little hops of triumph.
            float progress = Math.Clamp(t / Simulation.PenguinSpreadTime, 0f, 0.999f);
            float raising = Math.Clamp(progress / 0.3f, 0f, 0.999f);
            frame = PenguinArt.SpreadStart + (int)(raising * PenguinArt.SpreadFrames);
            if(progress > 0.3f)
                lift = MathF.Abs(MathF.Sin((progress - 0.3f) / 0.7f * MathF.Tau)) * 3.5f * _scale;
        }
        else
        {
            // Topples backwards in full view first. Only once it is nearly flat does it sink behind the top
            // of the window, by which time the snow it throws up is already in the air around it.
            float progress = Math.Clamp(t / Simulation.PenguinFallTime, 0f, 0.999f);
            float tipping = Math.Clamp(progress / Simulation.PenguinFallHold, 0f, 0.999f);
            float sinking = Math.Clamp((progress - Simulation.PenguinFallHold) / (1f - Simulation.PenguinFallHold), 0f, 1f);
            frame = PenguinArt.FallStart + (int)(tipping * PenguinArt.FallFrames);
            ground = surface + sinking * sinking * _poseH * 0.85f;
            cutOff = (int)surface;
        }

        // The poses share a canvas with the feet at a fixed spot, which is lined up with the penguin's position.
        int anchor = (int)(PenguinArt.PoseAnchor * PenguinArt.Size * _scale);
        int x0 = dir > 0 ? (int)centre - anchor : (int)centre - (_poseW - 1 - anchor);
        Blit(_penguinPoses[frame], _poseW, _poseH, x0, (int)(ground - lift) - _poseH, dir < 0, l, cutOff);
    }

    // Draws a picture onto the overlay, optionally mirrored. It is kept within the ledge's own window,
    // hidden where another window is in front, and cut off below the given row.
    void Blit(uint[] sprite, int w, int h, int x0, int y0, bool mirror, Ledge l, int cutOff)
    {
        _dirty.Add(new Rectangle(x0, y0, w, h));

        for(int y = 0; y < h; y++)
        {
            int py = y0 + y;
            if((uint)py >= (uint)_h || py >= cutOff)
                continue;

            for(int x = 0; x < w; x++)
            {
                int px = x0 + x;
                if(px < l.Left || px >= l.Right || (uint)px >= (uint)_w || l.Covered[px - l.Left])
                    continue;

                uint s = sprite[y * w + (mirror ? w - 1 - x : x)];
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

    public void Render(Simulation sim, List<Rectangle> hidden)
    {
        if(_px == null)
            return;

        // Wipe only what was drawn last frame. Clearing every pixel of a 4K screen each frame would be wasteful.
        foreach(Rectangle r in _dirty)
            ClearRect(r);
        _dirty.Clear();

        foreach(Ledge l in sim.Ledges)
        {
            if(!IsHidden(hidden, (l.Left + l.Right) / 2, l.Top - 1))
                DrawLedge(l);
        }

        foreach(Ledge l in sim.Ledges)
        {
            if(IsHidden(hidden, (l.Left + l.Right) / 2, l.Top - 1))
                continue;

            if(l.PlowActive)
                DrawPlow(l);
            if(l.PenguinState != 0)
                DrawPenguin(l);
        }

        for(int i = 0; i < sim.FlakeCount; i++)
        {
            ref Flake f = ref sim.Flakes[i];
            if(hidden.Count > 0 && IsHidden(hidden, (int)f.X, (int)f.Y))
                continue;

            DrawFlake(ref f);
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

        for(int y = y0; y < y1; y++)
            new Span<uint>(_px + (nint)y * _w + x0, x1 - x0).Clear();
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
            // the surface of the drift smooth instead of stepped.
            int yEdge = yTop - 1;
            uint a = (uint)((h - full) * 255f);
            if(a > 4 && (uint)yEdge < (uint)_h)
                _px[(nint)yEdge * _w + x] = (a << 24) | (a << 16) | (a << 8) | a;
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

        for(int y = 0; y < size; y++)
        {
            uint* row = _px + (nint)(y0 + y) * _w + x0;
            for(int x = 0; x < size; x++)
            {
                uint a = alpha[y * size + x] * strength / 255u;
                if(a == 0)
                    continue;

                // White, blended over whatever is already there. The colour values are stored already
                // multiplied by their transparency, which is the form Windows expects.
                uint d = row[x];
                uint inv = 255u - a;
                uint da = a + (d >> 24) * inv / 255u;
                uint dr = a + ((d >> 16) & 0xFF) * inv / 255u;
                uint dg = a + ((d >> 8) & 0xFF) * inv / 255u;
                uint db = a + (d & 0xFF) * inv / 255u;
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

    protected override void Dispose(bool disposing)
    {
        FreeBuffer();
        base.Dispose(disposing);
    }
}
