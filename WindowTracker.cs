namespace SnowDrift;

internal struct TrackedWindow
{
    public IntPtr Hwnd;
    public RECT Rect;            // screen coordinates, visible frame only
    public bool LedgeCandidate;  // an ordinary app window whose top edge can hold snow
}

// Asks Windows for every open window, front-most first, and keeps the ones that matter.
internal sealed unsafe class WindowTracker
{
    public readonly List<TrackedWindow> Windows = new();

    readonly Native.EnumWindowsProc _callback;
    readonly Dictionary<IntPtr, bool> _shellCache = new();
    IntPtr _self;
    int _minWidth, _minHeight, _refreshCount;

    public WindowTracker()
    {
        // Held in a field so the garbage collector cannot free it while Windows is calling it.
        _callback = OnWindow;
    }

    public void Refresh(IntPtr self, float scale)
    {
        _self = self;
        _minWidth = (int)(150 * scale);
        _minHeight = (int)(80 * scale);

        // Window handles get reused over time, so the class-name cache is thrown away now and then.
        if(++_refreshCount % 600 == 0)
            _shellCache.Clear();

        Windows.Clear();
        Native.EnumWindows(_callback, IntPtr.Zero);
    }

    bool OnWindow(IntPtr hWnd, IntPtr lParam)
    {
        if(hWnd == _self)
            return true;
        if(!Native.IsWindowVisible(hWnd) || Native.IsIconic(hWnd))
            return true;

        int ex = Native.GetWindowLong(hWnd, Native.GWL_EXSTYLE);

        // Click-through windows are other overlays, not something snow should react to.
        if((ex & Native.WS_EX_TRANSPARENT) != 0)
            return true;

        // "Cloaked" windows exist but are not shown, such as apps on another virtual desktop.
        if(Native.DwmGetWindowAttribute(hWnd, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return true;

        if(IsShellWindow(hWnd))
            return true;

        // The plain window rectangle includes an invisible resize border, so prefer the visible frame.
        if(Native.DwmGetWindowAttribute(hWnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, sizeof(RECT)) != 0)
        {
            if(!Native.GetWindowRect(hWnd, out r))
                return true;
        }

        if(r.Width < 8 || r.Height < 8)
            return true;

        int style = Native.GetWindowLong(hWnd, Native.GWL_STYLE);
        bool framed = (style & Native.WS_CAPTION) == Native.WS_CAPTION || (style & Native.WS_THICKFRAME) != 0;
        bool popup = (ex & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) != 0;

        TrackedWindow w;
        w.Hwnd = hWnd;
        w.Rect = r;
        w.LedgeCandidate = framed && !popup && !Native.IsZoomed(hWnd) && r.Width >= _minWidth && r.Height >= _minHeight;
        Windows.Add(w);

        return true;
    }

    // The desktop and the taskbar are windows too, and are ignored.
    bool IsShellWindow(IntPtr hWnd)
    {
        if(_shellCache.TryGetValue(hWnd, out bool cached))
            return cached;

        char* buffer = stackalloc char[64];
        int length = Native.GetClassNameW(hWnd, buffer, 64);
        string name = length > 0 ? new string(buffer, 0, length) : "";
        bool shell = name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd";

        _shellCache[hWnd] = shell;

        return shell;
    }

    // Adds every screen that is completely covered by a full-screen app (a game, a video) to the list,
    // so the snow can get out of the way there.
    public void FindFullScreen(Rectangle[] screenBounds, List<Rectangle> covered)
    {
        covered.Clear();

        IntPtr fg = Native.GetForegroundWindow();
        if(fg == IntPtr.Zero || fg == _self || IsShellWindow(fg))
            return;

        // A full-screen app has no title bar. A maximised window does, and should still get snow.
        int style = Native.GetWindowLong(fg, Native.GWL_STYLE);
        if((style & Native.WS_CAPTION) == Native.WS_CAPTION)
            return;
        if(!Native.GetWindowRect(fg, out RECT r))
            return;

        foreach(Rectangle s in screenBounds)
        {
            if(r.Left <= s.Left && r.Top <= s.Top && r.Right >= s.Right && r.Bottom >= s.Bottom)
                covered.Add(s);
        }
    }
}
