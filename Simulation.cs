namespace SnowDrift;

internal enum Intensity
{
    Light,
    Medium,
    Heavy
}

internal struct Flake
{
    public float X, Y;      // position, in overlay pixels
    public float Vx, Vy;    // velocity, pixels per second
    public float Term;      // the steady falling speed this flake settles to
    public float Phase;     // offsets the side-to-side sway so flakes do not move in step
    public float Sway;      // how strongly wind moves this flake
    public float Grace;     // seconds before a knocked-loose flake is allowed to land again
    public byte Sprite;     // which size of flake to draw (0 = smallest)
    public byte Alpha;      // how opaque the flake is
    public bool Lands;      // false = falls in front of windows and only settles on the floor
    public IntPtr Skip;     // the window this flake fell off, which it will not settle back onto
    public byte Shape;      // 0 = a round flake; 1 and up = a shaving of ice (one of the pictures in ShardArt) that tumbles as it falls
    public float Turn;      // how far a shaving has turned, in degrees
    public float TurnRate;  // how fast it is turning, in degrees per second
    public bool Ice;        // true = a chip of ice, drawn blue-grey so it shows against white frost
    public float FadeRate;  // how fast a fading flake fades, in parts of 255 per second (0 = the usual rate)
    public bool Fading;     // true = spray thrown up by the snowplow: it fades out in the air and never lands
}

// Spots a window being shaken: several quick back-and-forth swings in a row.
internal struct ShakeDetector
{
    int _direction;
    float _travel;
    int _reversals;
    double _firstReversal;

    public bool Update(float delta, double now, float minSwing)
    {
        if(delta == 0)
            return false;

        int direction = delta > 0 ? 1 : -1;
        if(direction == _direction)
        {
            _travel += MathF.Abs(delta);
            return false;
        }

        // The window just changed direction. Only a decent-sized swing counts, so hand jitter is ignored.
        bool realSwing = _travel >= minSwing;
        _direction = direction;
        _travel = MathF.Abs(delta);
        if(!realSwing)
            return false;

        if(_reversals == 0 || now - _firstReversal > 0.9)
        {
            _reversals = 1;
            _firstReversal = now;
            return false;
        }

        if(++_reversals < 3)
            return false;

        _reversals = 0;

        return true;
    }
}

// A horizontal edge that snow can settle on: the top of a window, or the floor of a monitor.
// Snow depth is stored as one height per pixel column, which is what lets drifts be uneven.
internal sealed class Ledge
{
    public IntPtr Hwnd;
    public bool IsFloor;
    public int Left, Right, Top;                 // overlay pixels; Right is exclusive
    public float MaxH;                           // tallest the snow may get
    public float[] H = Array.Empty<float>();     // snow height per column
    public bool[] Covered = Array.Empty<bool>(); // true where another window is in front
    public int Active;                           // frames of settling still to run
    public bool Seen;
    public float SpillLeft, SpillRight;          // snow that has slid off each end
    public float SlideDebt;                      // snow left behind by a moving window, not yet turned into flakes

    // Penguin. Only window tops have one.
    public int PenguinState;                     // 0 = none; otherwise one of the Simulation.Penguin... stages
    public float PenguinPos;                     // columns from the left end of the ledge (its middle when standing, its nose when sliding)
    public int PenguinDir = 1;                   // 1 = heading right, -1 = heading left
    public float PenguinT;                       // seconds spent in the current stage
    public float PenguinCarried;                 // snow scooped up and not yet set down ahead of it
    public float PenguinSpeed;                   // how fast it is moving, in pixels per second
    public float PenguinPhase;                   // where it is in its step, so the feet keep pace with the ground
    public int PenguinFrom, PenguinTo;           // the stretch of the ledge it has to itself, first and last column
    public PenguinRig Rig = new();      // where each piece of the penguin puppet is right now
    public double PenguinNext;                   // along the bottom of a monitor: the earliest the next penguin may come unasked
    public ShakeDetector ShakeX, ShakeY;

    // Snowplow. Only floors have one.
    public bool PlowActive;
    public float PlowX;                          // where the blade meets the snow, in overlay pixels
    public int PlowDir = 1;                      // 1 = driving right, -1 = driving left
    public float PlowCarried;                    // snow scraped up and not yet set down ahead of the blade

    public int Width => Right - Left;
}

internal sealed class Simulation
{
    public const int MaxFlakes = 6000;
    public const int SpriteCount = 8;

    // Tuning values. These are first guesses and are the numbers to adjust once it is running.
    const float DepositRate = 0.6f;     // how much each landed flake adds to a drift (higher = builds faster)
    const float Slope = 0.5f;           // steepest a drift may be before it slumps
    const float Smoothing = 0.04f;      // how quickly small bumps even out (0 = never)
    const float LandChance = 0.6f;      // share of flakes that settle on windows; the rest fall past in front
    const float WindowMaxSnow = 26f;    // tallest drift on a window, in pixels at 100% scaling
    const float FloorMaxSnow = 55f;     // tallest drift on the floor
    const float CursorRadius = 9f;      // size of the hole the cursor cuts
    const float Gravity = 520f;
    const float NeverLands = 1000f;     // a "grace" time so long that the flake leaves the screen before it could land
    const float PlowSpeed = 150f;       // pixels per second at 100% scaling
    const float PlowMound = 24f;        // height of the heap pushed along in front of the blade
    const float PlowReach = 70f;        // how far ahead of the blade that heap stretches
    const float PlowResidue = 1.5f;     // thin layer of snow left behind

    public readonly Flake[] Flakes = new Flake[MaxFlakes];
    public int FlakeCount;
    public readonly List<Ledge> Ledges = new();
    public Intensity Intensity = Intensity.Medium;
    public float Scale = 1f;

    // Chosen in the settings window.
    public float WindStrength = 1f;     // multiplies the wind (1 = normal)
    public bool SnowOnWindows = true;   // false = snow only settles along the bottom of the screen
    public float DepthScale = 1f;       // multiplies how deep drifts may get (1 = normal)
    public bool AutoPlow = true;        // false = the plow only comes when sent from the menu
    public float PlowAt = 0.4f;         // the plow comes out when the floor drift averages this share of its maximum
    public bool AutoPenguin = true;     // false = penguins only come when sent from the menu

    // The stages of a penguin's visit, in order, and how long the timed ones last.
    public const int PenguinRising = 1;     // pops up out of the snow
    public const int PenguinWaddling = 2;   // takes a few slow steps
    public const int PenguinRunning = 3;    // breaks into a run, getting faster
    public const int PenguinDiving = 4;     // throws itself forward onto its belly
    public const int PenguinSliding = 5;    // slides the rest of the window, pushing the snow
    public const int PenguinGettingUp = 6;  // gets back on its feet at the far end
    public const int PenguinSpreading = 7;  // throws its flippers wide
    public const int PenguinFalling = 8;    // topples over backwards and vanishes in a puff of snow
    public const int PenguinWindingUp = 9;  // the other ending: crouches down, gathering itself
    public const int PenguinStanding = 11, PenguinThrowing = 12, PenguinHit = 13, PenguinDucking = 14;    // the snowball fight
    public const float PenguinThrowRelease = 0.3f, PenguinThrowTime = 0.62f, PenguinHitTime = 0.75f, PenguinDuckTime = 0.5f;
    public const int PenguinFlipping = 10;  // leaps, somersaults and dives head first into the snow
    public const float PenguinRiseTime = 0.45f;
    public const float PenguinDiveTime = 0.42f;
    public const float PenguinCrouchShare = 0.25f;  // share of the dive spent crouching before it leaves the ground
    public const float PenguinGetUpTime = 0.36f;
    public const float PenguinSpreadTime = 0.55f;
    public const float PenguinTopSpeed = 270f;      // pixels per second at 100% scaling
    public const float PenguinFallTime = 0.75f;
    public const float PenguinFallHold = 0.45f;     // share of the fall spent tipping over before it sinks from view
    public const float PenguinWindUpTime = 0.3f;
    public const float PenguinFlipAir = 0.72f;      // seconds from leaving the ground to coming back down to it
    public const float PenguinFlipTime = 0.92f;     // the whole leap, including going under
    const float PenguinWaddleTime = 0.7f;
    const float PenguinRunway = 560f;       // shortest clear stretch of window top worth a visit, in pixels at 100% scaling
    const float PenguinAt = 0.5f;           // a penguin comes when a window's drift averages this share of its maximum

    readonly Dictionary<IntPtr, Ledge> _byWindow = new();
    readonly List<Ledge> _gone = new();
    readonly Random _rng = new();
    Rectangle[] _screens = Array.Empty<Rectangle>();
    float[] _spawnDebt = Array.Empty<float>();
    int _width, _height;
    double _time;
    float _wind;
    float _cursorX, _cursorY;
    bool _hasCursor;

    public static float FlakeRadius(int sprite, float scale)
    {
        return (0.9f + 2.3f * sprite / (SpriteCount - 1)) * scale;
    }

    // Called at start-up and whenever the monitor layout changes. All rectangles are in overlay pixels.
    public void Configure(Rectangle[] screens, Rectangle[] workAreas, int width, int height, float scale)
    {
        Scale = scale;
        _width = width;
        _height = height;
        _screens = screens;
        _spawnDebt = new float[screens.Length];
        _hasCursor = false;

        Ledges.Clear();
        _byWindow.Clear();
        FlakeCount = 0;

        // One floor per monitor, sitting on top of the taskbar (or the screen edge if the taskbar is hidden).
        for(int i = 0; i < screens.Length; i++)
        {
            Ledge floor = new Ledge();
            floor.IsFloor = true;
            floor.Left = screens[i].Left;
            floor.Right = screens[i].Right;
            floor.Top = workAreas[i].Bottom;
            floor.MaxH = FloorMaxSnow * scale * DepthScale;
            floor.H = new float[floor.Width];
            floor.Covered = new bool[floor.Width];
            Ledges.Add(floor);
        }

        // Start with snow already in the air so the screen is not empty for the first 20 seconds.
        for(int i = 0; i < screens.Length; i++)
        {
            int count = (int)(SpawnPerSecond(screens[i]) * screens[i].Height / (75f * scale));
            for(int n = 0; n < count; n++)
                AddFalling(screens[i].Left + Rand() * screens[i].Width, screens[i].Top + Rand() * screens[i].Height);
        }
    }

    // Drops all settled snow at once. It falls away off the bottom of the screen instead of settling again.
    public void ClearSnow()
    {
        foreach(Ledge l in Ledges)
            Shed(l, 0f, NeverLands);
    }

    // Changes how deep drifts may get. Snow already above the new limit is trimmed to it.
    public void SetDepthScale(float depthScale)
    {
        DepthScale = depthScale;
        foreach(Ledge l in Ledges)
        {
            l.MaxH = (l.IsFloor ? FloorMaxSnow : WindowMaxSnow) * Scale * depthScale;
            for(int k = 0; k < l.H.Length; k++)
            {
                if(l.H[k] > l.MaxH)
                    l.H[k] = l.MaxH;
            }
        }
    }

    // Sends a penguin across the top of every window straight away.
    public void SendPenguins()
    {
        bool any = false;
        foreach(Ledge l in Ledges)
        {
            if(!l.IsFloor)
            {
                StartPenguin(l);
                any |= l.PenguinState != 0;
            }
        }

        // With no window top to run along (every window filling its screen, say), they come out along
        // the bottom of each monitor instead.
        if(any)
            return;

        foreach(Ledge l in Ledges)
        {
            if(l.IsFloor)
                StartPenguin(l);
        }
    }

    // Whether any window has a top a penguin could use.
    bool WindowTopFree()
    {
        return Ledges.Exists(l => !l.IsFloor && FindRunway(l, out _, out _));
    }

    // Whether something else is already busy on this stretch of snow.
    bool Occupied(Ledge l)
    {
        return l.PlowActive || (IguanaState != 0 && IguanaFloor == l) || Fighters.Exists(f => f.L == l);
    }

    // Sends a snowplow across the bottom of every monitor straight away.
    public void SendPlows()
    {
        foreach(Ledge l in Ledges)
        {
            if(l.IsFloor)
                StartPlow(l);
        }
    }

    public void Step(float dt, List<TrackedWindow> windows, Point origin, Point cursor)
    {
        _time += dt;
        _wind = (MathF.Sin((float)_time * 0.11f) * 16f + MathF.Sin((float)_time * 0.37f + 1.7f) * 8f) * Scale * WindStrength;

        SyncLedges(windows, origin, dt);
        Plough(cursor.X, cursor.Y, dt);
        Spawn(dt);
        MoveFlakes(dt);

        foreach(Ledge l in Ledges)
            Settle(l);

        foreach(Ledge l in Ledges)
        {
            // Window tops get penguins. The drift along the bottom of a monitor gets the snowplow, and
            // penguins too when there is no window top for them to use.
            if(l.IsFloor)
                RunPlow(l, dt);

            RunPenguin(l, dt);
        }

        RunIguana(dt);
        RunFight(dt);
    }

    // ---------------------------------------------------------------- the snowball fight

    // One penguin in a snowball fight. It has its own puppet and stands at one spot on top of a window.
    public sealed class Fighter
    {
        public Ledge L = null!;
        public float Pos;           // how far along the window it stands
        public int Dir = 1;         // which way it faces: toward the other one
        public int State;
        public float T;
        public int Thrown;
        public bool Released;
        public float Wait;
        public PenguinRig Rig = new();
    }

    public struct Snowball
    {
        public float X, Y, Vx, Vy, Age;
        public int Target;
    }

    public readonly List<Fighter> Fighters = new();
    public readonly List<Snowball> Snowballs = new();
    const int FightThrows = 5;
    const float SnowballGravity = 900f;
    double _nextFight = -1;

    // Two penguins pop up, on two different windows if there are two, otherwise at either end of one,
    // and throw snowballs at each other. Some hit and some sail past. After a few throws each they duck
    // back down again.
    public void StartSnowballFight()
    {
        if(Fighters.Count > 0)
            return;

        // Windows with a clear stretch of top to stand on, widest first.
        List<Ledge> tops = Ledges.FindAll(l => !l.IsFloor && l.PenguinState == 0 && l.Width >= (int)(140f * Scale) && ClearSpot(l, 0.5f) >= 0);
        tops.Sort((a, b) => b.Width.CompareTo(a.Width));

        if(tops.Count >= 2)
        {
            // Each stands a third of the way in from the end nearest the other.
            Ledge one = tops[0], two = tops[1];
            bool oneIsLeft = one.Left + one.Width / 2 <= two.Left + two.Width / 2;
            AddFighter(one, oneIsLeft ? 0.7f : 0.3f);
            AddFighter(two, oneIsLeft ? 0.3f : 0.7f);
        }
        else if(tops.Count == 1 && tops[0].Width >= (int)(380f * Scale))
        {
            AddFighter(tops[0], 0.1f);
            AddFighter(tops[0], 0.9f);
        }
        else
        {
            // No window top to stand on: they square up along the bottom of a monitor instead.
            List<Ledge> floors = Ledges.FindAll(l => l.IsFloor && l.PenguinState == 0 && !Occupied(l) && l.Width >= (int)(380f * Scale));
            floors.Sort((a, b) => b.Width.CompareTo(a.Width));
            if(floors.Count > 0)
            {
                AddFighter(floors[0], 0.24f);
                AddFighter(floors[0], 0.76f);
            }
        }

        if(Fighters.Count != 2 || Fighters[0].Pos < 0 || Fighters[1].Pos < 0)
        {
            Fighters.Clear();
            return;
        }

        for(int i = 0; i < 2; i++)
        {
            Fighter me = Fighters[i], other = Fighters[1 - i];
            me.Dir = other.L.Left + other.Pos >= me.L.Left + me.Pos ? 1 : -1;
            me.Wait = 0.5f + i * 0.7f;
        }
    }

    // The spot nearest to "share" of the way along a window that is not hidden behind another window, or -1.
    int ClearSpot(Ledge l, float share)
    {
        int n = l.H.Length;
        int want = Math.Clamp((int)(n * share), 0, n - 1);
        int margin = (int)(26f * Scale);
        for(int step = 0; step < n; step += 4)
        {
            foreach(int k in new[] { want + step, want - step })
            {
                if(k >= margin && k < n - margin && !l.Covered[k])
                    return k;
            }
        }

        return -1;
    }

    void AddFighter(Ledge l, float share)
    {
        Fighter f = new Fighter();
        f.L = l;
        f.Pos = ClearSpot(l, share);
        f.State = PenguinRising;
        f.Rig.Reset();
        Fighters.Add(f);
    }

    // Where a fighter's middle is on screen, for aiming at and for telling a hit.
    void FighterMiddle(Fighter f, out float x, out float y)
    {
        x = f.L.Left + f.Pos;
        y = FighterFeet(f) - 13f * PenguinArt.Size * Scale;
    }

    // How high a fighter's feet are. In deep snow it stands up in the drift, sunk in by no more than a
    // third of its height, exactly as the overlay draws it.
    float FighterFeet(Fighter f)
    {
        float depth = f.L.H[Math.Clamp((int)f.Pos, 0, f.L.H.Length - 1)];

        return f.L.Top - depth + MathF.Min(depth, PenguinArt.Height * PenguinArt.Size * Scale * 0.33f);
    }

    void RunFight(float dt)
    {
        // Left to themselves, a fight breaks out every so often, as long as penguins are allowed to come unasked.
        if(_nextFight < 0)
            _nextFight = _time + Rand(300f, 700f);

        if(Fighters.Count == 0)
        {
            if(AutoPenguin && _time >= _nextFight)
            {
                _nextFight = _time + Rand(500f, 1000f);
                StartSnowballFight();
            }

            return;
        }

        // If either window has gone, or a penguin's spot has been covered up, the fight is called off.
        foreach(Fighter f in Fighters)
        {
            int at = (int)f.Pos;
            if(!Ledges.Contains(f.L) || at < 0 || at >= f.L.H.Length || f.L.Covered[at])
            {
                Fighters.Clear();
                Snowballs.Clear();
                return;
            }
        }

        bool allDone = Snowballs.Count == 0;
        for(int i = 0; i < 2; i++)
        {
            Fighter f = Fighters[i];
            f.T += dt;
            switch(f.State)
            {
                case PenguinRising:
                    if(f.T >= PenguinRiseTime + 0.25f)
                        SetFighter(f, PenguinStanding);
                    break;

                case PenguinStanding:
                    f.Wait -= dt;
                    if(f.Thrown < FightThrows && f.Wait <= 0f)
                        SetFighter(f, PenguinThrowing);
                    break;

                case PenguinThrowing:
                    if(!f.Released && f.T >= PenguinThrowRelease + 0.04f)
                    {
                        f.Released = true;
                        f.Thrown++;
                        Throw(f, 1 - i);
                    }

                    if(f.T >= PenguinThrowTime)
                    {
                        f.Wait = Rand(0.7f, 1.7f);
                        SetFighter(f, PenguinStanding);
                    }
                    break;

                case PenguinHit:
                    if(f.T >= PenguinHitTime)
                    {
                        // Being hit makes it want to throw one straight back.
                        f.Wait = MathF.Min(f.Wait, Rand(0.15f, 0.5f));
                        SetFighter(f, PenguinStanding);
                    }
                    break;
            }

            if(f.State != PenguinStanding || f.Thrown < FightThrows)
                allDone = false;

            f.Rig.Update(f.State, f.T, 0f, 0f, dt);
        }

        // Once both have thrown their last and nothing is in the air, they go back down together.
        if(allDone)
        {
            foreach(Fighter f in Fighters)
                SetFighter(f, PenguinDucking);
        }
        else if(Fighters[0].State == PenguinDucking && Fighters[0].T >= PenguinDuckTime + 0.1f)
        {
            Fighters.Clear();
            Snowballs.Clear();
            return;
        }

        MoveSnowballs(dt);
    }

    void SetFighter(Fighter f, int state)
    {
        f.State = state;
        f.T = 0f;
        f.Released = false;
    }

    // Lobs a snowball from one fighter toward the other. About two in three are on target; the rest
    // are thrown too hard or too soft and miss.
    void Throw(Fighter from, int target)
    {
        float dots = PenguinArt.Size * Scale;
        FighterMiddle(Fighters[target], out float tx, out float ty);
        float x = from.L.Left + from.Pos + from.Dir * 7f * dots;
        float y = FighterFeet(from) - 21f * dots;

        float off = Rand() < 0.66f ? Rand(-4f, 4f) * dots : (Rand() < 0.5f ? -1f : 1f) * Rand(16f, 44f) * dots;
        tx += from.Dir * off;
        ty -= 3f * dots;

        // Thrown hard and fairly flat, so the ball stays down where the penguins are and can be followed
        // by eye. A longer throw is given a little longer in the air, which lifts it into a low arc.
        float gravity = SnowballGravity * Scale;
        float time = Math.Clamp(MathF.Abs(tx - x) / (820f * Scale), 0.3f, 0.75f);

        // It must also stay on the screen: if the arc would carry it off the top, it is thrown flatter still.
        float ceiling = 0f;
        foreach(Rectangle screen in _screens)
        {
            if(x >= screen.Left && x < screen.Right)
                ceiling = screen.Top + 14f * Scale;
        }

        float up = (ty - y) / time - 0.5f * gravity * time;
        for(int i = 0; i < 16 && time > 0.2f && up < 0f && y - up * up / (2f * gravity) < ceiling; i++)
        {
            time *= 0.9f;
            up = (ty - y) / time - 0.5f * gravity * time;
        }

        Snowball ball = default;
        ball.X = x;
        ball.Y = y;
        ball.Vx = (tx - x) / time;
        ball.Vy = up;
        ball.Target = target;
        Snowballs.Add(ball);
    }

    void MoveSnowballs(float dt)
    {
        float dots = PenguinArt.Size * Scale;
        for(int i = Snowballs.Count - 1; i >= 0; i--)
        {
            Snowball ball = Snowballs[i];
            ball.Age += dt;
            ball.Vy += SnowballGravity * Scale * dt;
            ball.X += ball.Vx * dt;
            ball.Y += ball.Vy * dt;

            Fighter target = Fighters[ball.Target];
            FighterMiddle(target, out float tx, out float ty);
            bool standing = target.State == PenguinStanding || target.State == PenguinThrowing || target.State == PenguinHit;
            bool hit = standing && MathF.Abs(ball.X - tx) < 7f * dots && MathF.Abs(ball.Y - ty) < 11f * dots;

            // A miss carries on until it is well below the window it was aimed at, or has been in the air too long.
            bool spent = ball.Age > 3f || ball.Y > target.L.Top + 6f * Scale && ball.Vy > 0f;
            if(hit || spent)
            {
                // It bursts: on a penguin, into a good splat thrown back the way the ball was going;
                // otherwise into a few flakes that carry on down.
                int flakes = hit ? 16 : 5;
                for(int n = 0; n < flakes; n++)
                {
                    if(hit)
                        AddLoose(ball.X + Rand(-4f, 4f) * dots, ball.Y + Rand(-5f, 5f) * dots, ball.Vx * Rand(-0.25f, 0.35f) + Rand(-90f, 90f) * Scale, -Rand(20f, 210f) * Scale, true, 0.3f);
                    else
                        AddLoose(ball.X, ball.Y, ball.Vx * Rand(0.2f, 0.6f), ball.Vy * Rand(0.2f, 0.5f), true, 0.1f);
                }

                if(hit && target.State != PenguinHit)
                    SetFighter(target, PenguinHit);

                Snowballs.RemoveAt(i);
                continue;
            }

            Snowballs[i] = ball;
        }
    }

    // ---------------------------------------------------------------- the iguana

    // Once in a long while an iguana drops from the top of a screen, legs and tail flailing, and lands
    // belly-first in the snow, which flies up all around it. It lies there a while as if asleep, then
    // gets up out of the hole it has made, shakes the snow off, has a look about, and walks away off
    // the edge of the screen.
    //
    // It is a puppet, like the penguin. Each stage only sets targets, and springs carry every joint
    // toward them, so nothing snaps from one pose to the next. Angles are in degrees for an iguana
    // facing right, positive tipping its nose down; distances are in its own design grid.
    public const int IguanaFalling = 1, IguanaBuried = 2, IguanaShaking = 3, IguanaLooking = 4, IguanaRunning = 5, IguanaSleeping = 6;
    const float IguanaBuriedTime = 0.7f, IguanaSleepTime = 4.5f, IguanaShakeTime = 0.9f, IguanaLookTime = 1.3f;

    public int IguanaState;
    public int IguanaDir = 1;
    public Ledge? IguanaFloor;
    public float IguanaX, IguanaY;          // the middle of its body, in screen pixels
    public float IguanaLean, IguanaHead, IguanaWide = 1f, IguanaTall = 1f;
    public readonly float[] IguanaTail = new float[3];      // each length of tail, relative to the one before
    // Where each foot is on screen: near front, far front, near back, far back. The overlay bends each
    // leg at the knee to reach from the hip to its foot, so a foot planted in the snow stays planted.
    public readonly float[] IguanaFootX = new float[4], IguanaFootY = new float[4];
    public bool IguanaBlink;

    float _iguanaT, _iguanaVy, _iguanaStride, _iguanaGround, _iguanaBlinkIn = 2f, _iguanaBlinkLeft;
    bool _iguanaFleeing;    // the snowplow is after it
    Spring _igLean, _igHead, _igRise, _igTall, _igFlail, _igGait, _igSplay;
    readonly Spring[] _igTail = new Spring[3];
    double _nextIguana = -1;

    float IguanaDots => IguanaArt.Size * Scale;

    // Drops one now, unless one is already about.
    public void DropIguana()
    {
        if(IguanaState != 0)
            return;

        List<Ledge> floors = Ledges.FindAll(l => l.IsFloor && l.Width > 0);
        if(floors.Count == 0)
            return;

        Ledge floor = floors[_rng.Next(floors.Count)];
        float top = 0f;
        foreach(Rectangle s in _screens)
        {
            if(s.Left == floor.Left)
                top = s.Top;
        }

        IguanaFloor = floor;
        IguanaX = floor.Left + Rand(0.2f, 0.8f) * floor.Width;
        _iguanaFleeing = false;

        // If the snowplow is out, it comes down well ahead of it, not on top of it or under its wheels.
        for(int tries = 0; tries < 12 && floor.PlowActive; tries++)
        {
            float gap = (IguanaX - floor.PlowX) * floor.PlowDir;
            if(gap > 260f * Scale || gap < -(PlowArt.Width + 60f) * Scale)
                break;

            IguanaX = floor.Left + Rand(0.1f, 0.9f) * floor.Width;
        }

        IguanaY = top - 30f * Scale;
        IguanaDir = Rand() < 0.5f ? -1 : 1;
        IguanaWide = 1f;
        IguanaTall = 1f;
        _iguanaVy = 0f;
        _iguanaT = 0f;
        _iguanaStride = 0f;
        _igLean.Set(-14f);
        _igHead.Set(-10f);
        _igRise.Set(0f);
        _igTall.Set(1f);
        _igFlail.Set(1f);
        _igGait.Set(0f);
        _igSplay.Set(0f);
        for(int i = 0; i < 3; i++)
            _igTail[i].Set(20f);

        IguanaState = IguanaFalling;
        PoseIguana(floor, 0f);
    }

    // The top of the snow under the iguana. Down in the hole it made, that is the average under its
    // body. Once it has climbed out it stands on the highest snow along its length, so that the rim of
    // the hole, or a hump in the drift, never hides it.
    float IguanaSurface(Ledge floor, bool onTop = false)
    {
        int n = floor.H.Length;
        int reach = (int)((onTop ? 9f : 7f) * IguanaDots);
        int middle = (int)(IguanaX - floor.Left);
        float sum = 0f, highest = 0f;
        int count = 0;
        for(int k = middle - reach; k <= middle + reach; k += 2)
        {
            float h = floor.H[Math.Clamp(k, 0, n - 1)];
            sum += h;
            highest = MathF.Max(highest, h);
            count++;
        }

        return floor.Top - (onTop ? highest : sum / count);
    }

    // Throws snow up and outward from around the iguana.
    void IguanaPuff(Ledge floor, int flakes, float spread, float force)
    {
        float surface = IguanaSurface(floor);
        for(int i = 0; i < flakes; i++)
        {
            // Mostly up, fanning out to the sides: the further out it starts, the more sideways it goes.
            float side = Rand(-1f, 1f);
            AddLoose(IguanaX + side * spread * Scale, surface - Rand(0f, 10f) * Scale, side * Rand(40f, 230f) * Scale * force, -Rand(120f, 430f) * Scale * force, true, 0.3f);
        }
    }

    void RunIguana(float dt)
    {
        // It is rare: the first comes after four to ten minutes, and then one every ten to twenty.
        if(_nextIguana < 0)
            _nextIguana = _time + Rand(240f, 600f);

        if(IguanaState == 0)
        {
            if(_time >= _nextIguana)
            {
                _nextIguana = _time + Rand(600f, 1200f);
                DropIguana();
            }

            return;
        }

        Ledge? floor = IguanaFloor;
        if(floor == null || !Ledges.Contains(floor))
        {
            IguanaState = 0;
            return;
        }

        _iguanaT += dt;
        float t = _iguanaT;
        float dots = IguanaDots;

        // The snowplow. If it is bearing down on the iguana, the iguana notices: whatever it was doing, it
        // takes off ahead of the blade as fast as it can go, turning round first if it was heading that way.
        float plowGap = float.MaxValue;
        if(floor.PlowActive)
            plowGap = (IguanaX - floor.PlowX) * floor.PlowDir;

        bool chased = plowGap > -PlowArt.Width * Scale && plowGap < 300f * Scale;
        if(chased && IguanaState != IguanaFalling)
        {
            if(IguanaState != IguanaRunning)
            {
                NextIguanaStage(IguanaRunning);
                t = 0f;
            }

            if(IguanaDir != floor.PlowDir)
            {
                // A startled hop as it spins round.
                IguanaDir = floor.PlowDir;
                _igRise.Speed += 16f;
            }

            _iguanaFleeing = true;
        }

        // What each joint is aiming for at this stage.
        float lean = 0f, head = 0f, rise = 6.3f, flail = 0f, gait = 0f, splay = 0f, tailUp = -5f;
        switch(IguanaState)
        {
            case IguanaFalling:
                // Belly down, rocking, with everything waving about.
                lean = -8f + 12f * MathF.Sin(t * 4.6f);
                head = -14f + 9f * MathF.Sin(t * 6.3f + 1f);
                flail = 1f;
                tailUp = 22f;

                _iguanaVy = MathF.Min(_iguanaVy + Gravity * Scale * dt, 600f * Scale);
                IguanaY += _iguanaVy * dt;
                if(IguanaY >= MathF.Min(IguanaSurface(floor) - 1.5f * dots, floor.Top - 4.2f * dots))
                    LandIguana(floor);
                break;

            case IguanaBuried:
                // Down in the hole it has made, legs spread, nose in the snow, tail in the air.
                lean = 9f;
                head = 16f;
                rise = 1.2f;
                splay = 1f;
                tailUp = 16f;

                // The snow keeps coming up for a moment after it hits.
                if(t < 0.16f)
                    IguanaPuff(floor, 5, 30f, 0.8f);

                if(t >= IguanaBuriedTime)
                    NextIguanaStage(IguanaSleeping);
                break;

            case IguanaSleeping:
                // It stays where it landed for a while, flat on its belly with its chin on the snow and
                // its eyes shut, breathing slowly, as a cold iguana does until it has warmed through.
                // Toward the end it stirs: the head lifts a little and the tail gives a twitch.
                bool stirring = t > IguanaSleepTime - 0.9f;
                lean = 3f;
                head = stirring ? 2f : 13f;
                rise = 2.4f;
                splay = 0.75f;
                tailUp = stirring ? 6f * MathF.Sin(t * 16f) : -7f;
                if(t >= IguanaSleepTime)
                    NextIguanaStage(IguanaShaking);
                break;

            case IguanaShaking:
                // Up onto its feet and a hard shake from nose to tail, which dies away.
                float shake = MathF.Sin(t * 40f) * 9f * MathF.Max(0f, 1f - t / IguanaShakeTime) * MathF.Min(1f, t * 6f);
                // It heaves its front end up out of the hole first, and the rest follows.
                lean = shake + (t < 0.28f ? -13f : 0f);
                head = -shake * 1.6f;
                rise = 5.2f;
                splay = 0.35f;
                tailUp = shake * 1.5f;
                if(t > 0.12f && t < 0.6f && Rand() < 40f * dt)
                    AddLoose(IguanaX + Rand(-12f, 12f) * dots, IguanaY - Rand(1f, 5f) * dots, Rand(-150f, 150f) * Scale, -Rand(40f, 170f) * Scale, true, 0.3f);

                if(t >= IguanaShakeTime)
                    NextIguanaStage(IguanaLooking);
                break;

            case IguanaLooking:
                // Head up for a look about, a slow bob of the chin, then down again ready to go.
                lean = -5f;
                head = t < 0.85f ? -30f + 7f * MathF.Sin(t * 13f) : 4f;
                if(t >= IguanaLookTime)
                    NextIguanaStage(IguanaRunning);
                break;

            default:
                // Off it trots, body swaying, until it is off the edge of the screen.
                // Fleeing, it runs flat out with its head up, well clear of the plow's own speed.
                float speed = (_iguanaFleeing ? MathF.Min(290f, 150f + t * 420f) : MathF.Min(105f, 35f + t * 110f)) * Scale;
                IguanaX += IguanaDir * speed * dt;
                _iguanaStride += speed * dt / (11f * dots);
                gait = 1f;
                lean = 2.2f * MathF.Sin(_iguanaStride * MathF.Tau * 2f);
                head = 4f * MathF.Sin(_iguanaStride * MathF.Tau + 1.2f) - (_iguanaFleeing ? 14f : 0f);
                rise = 6.3f + 0.35f * MathF.Abs(MathF.Sin(_iguanaStride * MathF.Tau));
                if(Rand() < 12f * dt)
                    AddLoose(IguanaX - IguanaDir * Rand(4f, 16f) * dots, IguanaY + Rand(1f, 3f) * dots, -IguanaDir * Rand(20f, 90f) * Scale, -Rand(40f, 120f) * Scale, true, 0.2f);

                if(IguanaX < floor.Left - 40f * dots || IguanaX > floor.Right + 40f * dots)
                {
                    IguanaState = 0;
                    return;
                }
                break;
        }

        _igLean.Step(lean, 160f, 17f, dt);
        _igHead.Step(head, 190f, 19f, dt);
        _igRise.Step(rise, 110f, 15f, dt);
        _igTall.Step(1f, 260f, 13f, dt);
        _igFlail.Step(flail, 60f, 13f, dt);
        _igGait.Step(gait, 40f, 11f, dt);
        _igSplay.Step(splay, 90f, 15f, dt);

        // Each length of tail follows the one before it a little late, which is what makes it whip and sway.
        for(int i = 0; i < 3; i++)
        {
            float wave = _igFlail.Value * 20f * MathF.Sin(t * 9f - i * 1f) + _igGait.Value * 13f * MathF.Sin(_iguanaStride * MathF.Tau - 0.6f - i * 1.1f);
            _igTail[i].Step(tailUp * (i == 0 ? 1f : 0.6f) + wave, 120f - i * 25f, 12f - i * 2f, dt);
        }

        // Once it is down, it rides on the snow: its feet sink in a little way and its body follows the drift.
        if(IguanaState != IguanaFalling)
        {
            float surface = IguanaSurface(floor, IguanaState != IguanaBuried);
            _iguanaGround += (surface - _iguanaGround) * MathF.Min(1f, 7f * dt);
            IguanaY = _iguanaGround - _igRise.Value * dots;

            // Where the snow is thin it stands on the bar along the bottom of the screen, never down behind it.
            IguanaY = MathF.Min(IguanaY, floor.Top - Math.Clamp(4.1f + (_igRise.Value - 1.2f) * 0.75f, 4.1f, 7.6f) * dots);
        }

        // It blinks now and then, and screws its eyes shut while it is face down in the snow.
        _iguanaBlinkIn -= dt;
        if(_iguanaBlinkIn <= 0f)
        {
            _iguanaBlinkLeft = 0.14f;
            _iguanaBlinkIn = Rand(1.4f, 3.6f);
        }

        _iguanaBlinkLeft -= dt;
        IguanaBlink = _iguanaBlinkLeft > 0f || IguanaState == IguanaBuried || (IguanaState == IguanaSleeping && _iguanaT < IguanaSleepTime - 0.7f);

        PoseIguana(floor, t);
    }

    // Copies the springs out to the angles the overlay draws from, and works out where each foot is.
    void PoseIguana(Ledge floor, float t)
    {
        float dots = IguanaDots;
        IguanaLean = _igLean.Value;
        IguanaHead = _igHead.Value;

        // Its sides rise and fall a little as it breathes.
        // Asleep, the breaths are slower and deeper.
        float breath = IguanaState == IguanaFalling ? 0f : IguanaState == IguanaSleeping ? 0.07f * MathF.Sin((float)_time * 1.9f) : 0.03f * MathF.Sin((float)_time * 3.1f);
        IguanaTall = Math.Clamp(_igTall.Value + breath, 0.6f, 1.3f);
        IguanaWide = 1f + (1f - IguanaTall) * 0.6f;
        for(int i = 0; i < 3; i++)
            IguanaTail[i] = _igTail[i].Value;

        float radians = IguanaLean * MathF.PI / 180f;
        float cos = MathF.Cos(radians), sin = MathF.Sin(radians);

        // On the ground its feet rest a little way down in the snow, but never below the bottom of the screen's drift.
        float soles = MathF.Min(_iguanaGround + 1.4f * dots, floor.Top);
        float inAir = Math.Clamp(_igFlail.Value, 0f, 1f);
        float trot = Math.Clamp(_igGait.Value, 0f, 1f);

        for(int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            float hipX = front ? IguanaArt.FrontHipX : IguanaArt.BackHipX;
            float hipScreenX = IguanaX + IguanaDir * (hipX * IguanaWide * cos - IguanaArt.HipY * IguanaTall * sin) * dots;
            float hipScreenY = IguanaY + (hipX * IguanaWide * sin + IguanaArt.HipY * IguanaTall * cos) * dots;

            // Falling: each leg paddles at the air in its own time, hanging from the body.
            float px = (front ? 1.6f : -1f) + 2.6f * MathF.Sin(t * 12f + i * 1.9f), py = 5f + 1.3f * MathF.Cos(t * 10f + i * 2.3f);
            float airX = hipScreenX + IguanaDir * (px * cos - py * sin) * dots;
            float airY = hipScreenY + (px * sin + py * cos) * dots;

            // Standing: feet set a little apart, further apart the more it is sprawled.
            float standing = (front ? 1.4f : -0.8f) + _igSplay.Value * (front ? 3.6f : -3.6f) + (i % 2 == 1 ? 0.9f : 0f);

            // Trotting: the legs at opposite corners move together, as a lizard's do. A foot is set down
            // ahead of the hip and stays exactly where it is on the snow while the body travels over it;
            // then it lifts and swings forward to be set down again.
            float beat = _iguanaStride + (i == 0 || i == 3 ? 0f : 0.5f);
            beat -= MathF.Floor(beat);
            float reach, lift = 0f;
            if(beat < 0.6f)
                reach = 3.3f - 6.6f * beat / 0.6f;
            else
            {
                float swing = (beat - 0.6f) / 0.4f;
                reach = -3.3f + 6.6f * (swing * swing * (3f - 2f * swing));
                lift = MathF.Sin(swing * MathF.PI) * 2.4f;
            }

            float along = standing + trot * (reach + (front ? 0.6f : -0.2f) - standing);
            float groundX = hipScreenX + IguanaDir * along * dots;
            float groundY = soles - trot * lift * dots;

            IguanaFootX[i] = groundX + (airX - groundX) * inAir;
            IguanaFootY[i] = groundY + (airY - groundY) * inAir;

            // Once it is down, no foot goes lower than the bottom of the drift, even while its legs are still settling.
            if(IguanaState != IguanaFalling)
                IguanaFootY[i] = MathF.Min(IguanaFootY[i], floor.Top);
        }
    }

    void NextIguanaStage(int stage)
    {
        IguanaState = stage;
        _iguanaT = 0f;
    }

    // The moment it hits. It punches a hole in the drift, and the snow that was there goes up in the air.
    void LandIguana(Ledge floor)
    {
        int n = floor.H.Length;
        int middle = (int)(IguanaX - floor.Left);
        int reach = (int)(17f * IguanaDots);
        float moved = 0f;
        for(int k = middle - reach; k <= middle + reach; k++)
        {
            if(k < 0 || k >= n)
                continue;

            float across = (k - middle) / (float)reach;
            float taken = floor.H[k] * 0.6f * (1f - across * across);
            floor.H[k] -= taken;
            moved += taken;
        }

        floor.Active = 60;

        // The deeper the snow it fell into, the bigger the burst.
        int flakes = Math.Clamp(30 + (int)(moved / (9f * Scale * Scale)), 40, 150);
        IguanaPuff(floor, flakes, 26f, 1f);

        // From here its height is measured from the snow. Starting that measure at exactly where it is
        // now, and still moving downward, carries the fall smoothly on into the hole.
        _iguanaGround = IguanaSurface(floor);
        _igRise.Set((_iguanaGround - IguanaY) / IguanaDots);
        _igRise.Speed = -14f;
        _igTall.Set(1f);
        _igTall.Speed = -5f;        // it squashes as it lands, then springs back
        NextIguanaStage(IguanaBuried);
    }

    // ---------------------------------------------------------------- flakes

    float Rand()
    {
        return (float)_rng.NextDouble();
    }

    float Rand(float min, float max)
    {
        return min + (max - min) * Rand();
    }

    float SpawnPerSecond(Rectangle screen)
    {
        float density = Intensity == Intensity.Light ? 7f : Intensity == Intensity.Heavy ? 32f : 16f;

        return density * (screen.Width / Scale) / 1000f;
    }

    void AddFalling(float x, float y)
    {
        if(FlakeCount >= MaxFlakes)
            return;

        // Squaring the random number makes small flakes much more common than big ones.
        float u = Rand();
        int sprite = Math.Min(SpriteCount - 1, (int)(u * u * SpriteCount));
        float size = sprite / (float)(SpriteCount - 1);

        Flake f = default;
        f.X = x;
        f.Y = y;
        f.Term = (38f + 60f * size + Rand(0f, 14f)) * Scale;
        f.Vy = f.Term;
        f.Phase = Rand(0f, MathF.Tau);
        f.Sway = Rand(0.6f, 1.4f);
        f.Sprite = (byte)sprite;
        f.Alpha = (byte)Rand(130f, 255f);
        f.Lands = Rand() < LandChance;
        Flakes[FlakeCount++] = f;
    }

    // A flake knocked off a drift: it starts with a shove, then gravity takes over.
    void AddLoose(float x, float y, float vx, float vy, bool lands, float grace = 0.15f, IntPtr skip = default)
    {
        if(FlakeCount >= MaxFlakes)
            return;

        int sprite = _rng.Next(1, 5);

        Flake f = default;
        f.X = x;
        f.Y = y;
        f.Vx = vx;
        f.Vy = vy;
        f.Term = Rand(110f, 190f) * Scale;
        f.Phase = Rand(0f, MathF.Tau);
        f.Sway = Rand(0.3f, 0.8f);
        f.Grace = grace;
        f.Skip = skip;
        f.Sprite = (byte)sprite;
        f.Alpha = (byte)Rand(190f, 255f);
        f.Lands = lands;
        Flakes[FlakeCount++] = f;
    }

    void Spawn(float dt)
    {
        for(int i = 0; i < _screens.Length; i++)
        {
            _spawnDebt[i] += SpawnPerSecond(_screens[i]) * dt;
            while(_spawnDebt[i] >= 1f)
            {
                _spawnDebt[i] -= 1f;
                AddFalling(_screens[i].Left + Rand() * _screens[i].Width, _screens[i].Top - 8f);
            }
        }
    }

    void MoveFlakes(float dt)
    {
        float t = (float)_time;
        float ease = MathF.Min(1f, 2.5f * dt);

        // Backwards, so a flake can be removed by dropping the last one into its slot.
        for(int i = FlakeCount - 1; i >= 0; i--)
        {
            ref Flake f = ref Flakes[i];
            float y0 = f.Y;

            f.Vy += Gravity * Scale * dt;
            if(f.Vy > f.Term)
                f.Vy = f.Term;

            float drift = (_wind + MathF.Sin(f.Phase + t * 1.3f) * 14f * Scale) * f.Sway;
            f.Vx += (drift - f.Vx) * ease;
            f.Turn += f.TurnRate * dt;

            f.X += f.Vx * dt;
            f.Y += f.Vy * dt;

            bool remove = false;
            if(f.Fading)
            {
                int alpha = f.Alpha - (int)((f.FadeRate > 0f ? f.FadeRate : 280f) * dt) - 1;
                if(alpha <= 8)
                    remove = true;
                else
                    f.Alpha = (byte)alpha;
            }
            else if(f.Grace > 0f)
                f.Grace -= dt;
            else if(f.Vy > 0f && TryLand(ref f, y0))
                remove = true;

            if(f.Y > _height + 20 || f.X < -60 || f.X > _width + 60)
                remove = true;

            if(remove)
                Flakes[i] = Flakes[--FlakeCount];
        }
    }

    // True if the flake crossed the snow surface of a ledge this frame, in which case it joins the drift.
    bool TryLand(ref Flake f, float y0)
    {
        int x = (int)f.X;
        Ledge? best = null;
        float bestSurface = float.MaxValue;

        foreach(Ledge l in Ledges)
        {
            if(!l.IsFloor && (!f.Lands || l.Hwnd == f.Skip))
                continue;
            if(x < l.Left || x >= l.Right)
                continue;

            int k = x - l.Left;
            if(l.Covered[k])
                continue;

            float surface = l.Top - l.H[k];
            if(y0 <= surface + 1f && f.Y >= surface && surface < bestSurface)
            {
                best = l;
                bestSurface = surface;
            }
        }

        if(best == null)
            return false;

        float radius = FlakeRadius(f.Sprite, Scale);
        Deposit(best, x - best.Left, MathF.PI * radius * radius);

        return true;
    }

    // ---------------------------------------------------------------- drifts

    // Adds a landed flake to the drift as a small mound a few columns wide.
    void Deposit(Ledge l, int k, float area)
    {
        int reach = Math.Max(3, (int)(5f * Scale));
        float total = (reach + 1) * (reach + 1);   // sum of the weights below
        float amount = area * DepositRate / total;

        for(int d = -reach; d <= reach; d++)
        {
            int j = k + d;
            if(j < 0 || j >= l.H.Length)
                continue;

            float h = l.H[j] + amount * (reach + 1 - Math.Abs(d));
            l.H[j] = h > l.MaxH ? l.MaxH : h;
        }

        l.Active = 40;
    }

    // Lets steep drifts slump sideways, the way a real pile does, and lets snow slide off the ends of a window.
    void Settle(Ledge l)
    {
        if(l.Active <= 0)
            return;

        l.Active--;

        float[] h = l.H;
        int n = h.Length;
        bool moved = false;

        for(int i = 0; i < n - 1; i++)
        {
            float d = h[i] - h[i + 1];
            if(d > Slope)
            {
                float m = (d - Slope) * 0.3f;
                h[i] -= m;
                h[i + 1] += m;
                moved = true;
            }
            else if(d < -Slope)
            {
                float m = (-d - Slope) * 0.3f;
                h[i] += m;
                h[i + 1] -= m;
                moved = true;
            }
        }

        // Blur away pixel-sized spikes so the surface looks like soft snow, not a saw blade.
        float previous = n > 0 ? h[0] : 0f;
        for(int i = 1; i < n - 1; i++)
        {
            float current = h[i];
            h[i] = current + Smoothing * (previous + h[i + 1] - 2f * current);
            previous = current;
        }

        if(!l.IsFloor && n > 0)
        {
            if(h[0] > Slope)
            {
                float m = (h[0] - Slope) * 0.3f;
                h[0] -= m;
                l.SpillLeft += m;
                moved = true;
            }

            if(h[n - 1] > Slope)
            {
                float m = (h[n - 1] - Slope) * 0.3f;
                h[n - 1] -= m;
                l.SpillRight += m;
                moved = true;
            }

            // Enough snow has slid off an end to be worth showing as a falling flake.
            float flake = 9f * Scale * Scale;
            if(l.SpillLeft >= flake)
            {
                l.SpillLeft -= flake;
                if(!l.Covered[0])
                    AddLoose(l.Left - 1, l.Top - 1, Rand(-25f, 0f) * Scale, 0f, true, 0.15f, l.Hwnd);
            }

            if(l.SpillRight >= flake)
            {
                l.SpillRight -= flake;
                if(!l.Covered[n - 1])
                    AddLoose(l.Right, l.Top - 1, Rand(0f, 25f) * Scale, 0f, true, 0.15f, l.Hwnd);
            }
        }

        if(moved && l.Active < 10)
            l.Active = 10;
    }

    // Turns everything visible on a ledge into falling flakes. Used for a shake, and when a window closes.
    // The flakes can settle on other windows underneath, but never back on the one they came from.
    void Shed(Ledge l, float vx, float grace = 0.15f)
    {
        float mass = 0f;
        for(int k = 0; k < l.H.Length; k++)
        {
            if(!l.Covered[k])
                mass += l.H[k];
        }

        // Cap the number of flakes so a deep drift does not flood the screen.
        float perFlake = MathF.Max(9f * Scale * Scale, mass / 500f);
        float debt = Rand(0f, perFlake);

        for(int k = 0; k < l.H.Length; k++)
        {
            float h = l.H[k];
            l.H[k] = 0f;
            if(h <= 0f || l.Covered[k])
                continue;

            debt += h;
            while(debt >= perFlake)
            {
                debt -= perFlake;
                AddLoose(l.Left + k, l.Top - Rand() * h, vx + Rand(-50f, 50f) * Scale, Rand(-50f, 20f) * Scale, true, grace, l.Hwnd);
            }
        }

        l.SpillLeft = 0f;
        l.SpillRight = 0f;
    }

    // A window has moved sideways. Its snow is not stuck to it: the drift stays where it was on the
    // screen while the window slides out from under it, and whatever is left with nothing beneath it falls.
    void Slide(Ledge l, int dx)
    {
        int n = l.H.Length;
        if(Math.Abs(dx) >= n)
        {
            Shed(l, 0f);
            return;
        }

        if(dx > 0)
        {
            for(int k = 0; k < dx; k++)
                LeaveBehind(l, k);

            Array.Copy(l.H, dx, l.H, 0, n - dx);
            Array.Clear(l.H, n - dx, dx);
        }
        else
        {
            int m = -dx;
            for(int k = n - m; k < n; k++)
                LeaveBehind(l, k);

            Array.Copy(l.H, 0, l.H, m, n - m);
            Array.Clear(l.H, 0, m);
        }

        l.Active = 40;
    }

    // Turns one column of a drift into falling flakes, at the spot on the screen where it was resting.
    void LeaveBehind(Ledge l, int k)
    {
        float h = l.H[k];
        if(h <= 0f || l.Covered[k])
            return;

        float flake = 9f * Scale * Scale;
        l.SlideDebt += h;
        while(l.SlideDebt >= flake)
        {
            l.SlideDebt -= flake;
            AddLoose(l.Left + k, l.Top - Rand() * h, Rand(-15f, 15f) * Scale, Rand(-10f, 30f) * Scale, true, 0.05f, l.Hwnd);
        }
    }

    // ---------------------------------------------------------------- snowplow

    void StartPlow(Ledge l)
    {
        // The plow waits for any penguins on its stretch to finish first.
        if(l.PlowActive || l.PenguinState != 0 || Fighters.Exists(f => f.L == l))
            return;

        l.PlowActive = true;
        l.PlowCarried = 0f;
        l.PlowX = l.PlowDir > 0 ? l.Left - 2f : l.Right + 2f;
    }

    void RunPlow(Ledge l, float dt)
    {
        if(!l.PlowActive)
        {
            if(!AutoPlow)
                return;

            // Time to plow once the drift along the bottom of this monitor is deep enough on average.
            float total = 0f;
            foreach(float h in l.H)
                total += h;

            if(total / l.Width >= PlowAt * l.MaxH)
                StartPlow(l);

            return;
        }

        int dir = l.PlowDir;
        float length = PlowArt.Width * Scale;
        l.PlowX += dir * PlowSpeed * Scale * dt;

        // Finished once the whole truck has driven off the far edge. The next run goes the other way.
        if(dir > 0 ? l.PlowX - length > l.Right : l.PlowX + length < l.Left)
        {
            l.PlowActive = false;
            l.PlowDir = -dir;
            l.PlowCarried = 0f;
            return;
        }

        // Scrape everything from the blade back to the tail of the truck down to a thin layer.
        float residue = PlowResidue * Scale;
        int blade = (int)l.PlowX - l.Left;
        int tail = blade - dir * (int)length;
        int from = Math.Max(0, Math.Min(blade, tail));
        int to = Math.Min(l.H.Length - 1, Math.Max(blade, tail));
        for(int k = from; k <= to; k++)
        {
            if(l.H[k] > residue)
            {
                l.PlowCarried += l.H[k] - residue;
                l.H[k] = residue;
            }
        }

        // Set the scraped snow down just ahead of the blade as a wedge-shaped heap, which the blade
        // then scrapes up again next frame. The effect is a heap that travels along in front of the plow.
        float mound = PlowMound * Scale;
        l.PlowCarried = BuildHeap(l, blade, dir, (int)(PlowReach * Scale), mound, l.PlowCarried);

        // Whatever does not fit in the heap is thrown up and forward as spray, and is gone.
        float flake = 9f * Scale * Scale;
        for(int n = 0; n < 4 && l.PlowCarried >= flake; n++)
        {
            l.PlowCarried -= flake;
            AddSpray(l.PlowX + dir * Rand(0f, 6f) * Scale, l.Top - mound * Rand(0.5f, 1.1f), dir);
        }

        if(l.PlowCarried > 40f * flake)
            l.PlowCarried = 40f * flake;

        l.Active = 40;
    }

    // The outline of a heap of pushed snow. "along" runs from 0 at the pusher to 1 at the far tip.
    // It is a rounded mound that banks up just ahead of the pusher and rolls off steeply at the front,
    // with lumps that shift as it travels, so it reads as loose snow being shoved and not a solid ramp.
    float HeapShape(float along, int column)
    {
        float mound = MathF.Pow(MathF.Cos(along * MathF.PI / 2f), 0.7f);
        float bank = 0.84f + 0.16f * MathF.Sin(MathF.Min(1f, along / 0.45f) * MathF.PI);
        float t = (float)_time;
        float lumps = 1f + 0.16f * MathF.Sin(column * 0.31f / Scale + t * 7f) + 0.09f * MathF.Sin(column * 0.83f / Scale - t * 11f);

        return mound * bank * lumps;
    }

    // Builds the biggest heap ahead of a pusher (the plow's blade or the penguin) that the
    // snow it is carrying allows, up to the given height. Returns how much snow is left over.
    float BuildHeap(Ledge l, int front, int dir, int reach, float mound, float carried)
    {
        float low = 0f, high = mound;
        for(int i = 0; i < 12; i++)
        {
            float mid = (low + high) / 2f;
            if(HeapNeeds(l, front, dir, reach, mound, mid, false) <= carried)
                low = mid;
            else
                high = mid;
        }

        return MathF.Max(0f, carried - HeapNeeds(l, front, dir, reach, mound, low, true));
    }

    // How much snow it takes to build a heap of the given height ahead of the blade, on top of what is
    // already lying there. With "build" set, it also puts that snow in place.
    float HeapNeeds(Ledge l, int blade, int dir, int reach, float mound, float height, bool build)
    {
        float needed = 0f;
        float length = height * reach / mound;
        for(int j = 0; j < length; j++)
        {
            int k = blade + dir * (j + 1);
            if(k < 0 || k >= l.H.Length)
                break;

            float target = height * HeapShape(j / length, k);
            if(l.H[k] < target)
            {
                needed += target - l.H[k];
                if(build)
                    l.H[k] = target;
            }
        }

        return needed;
    }

    // Throws off ice from a scraper's blade. (x, y) is the middle of the blade's edge, (dirX, dirY) the
    // way it is being pushed, "half" half the blade's width and "speed" how fast it is moving.
    //
    // The ice peels off along the whole edge and is thrown ahead of the blade, harder the faster the
    // scraper is going. It comes in three kinds that behave differently:
    //   - powder: a fine puff that hangs by the blade for a moment and is gone;
    //   - shavings: slivers and curls that tumble and flutter down;
    //   - chips: a few heavier pieces that spin fast and drop quickly.
    // Shavings and chips fall all the way down the screen and pile up along the bottom, as snow does.
    public void Shavings(float x, float y, int count, float dirX, float dirY, float half, float speed)
    {
        float nx = -dirY, ny = dirX;

        // Ice does not come off evenly. At any moment most of it is breaking away from one patch of the
        // blade, and that patch wanders about as the scraper moves.
        float now = (float)_time;
        float patch = MathF.Sin(now * 2.3f) * 0.6f + MathF.Sin(now * 5.9f + 1.7f) * 0.3f;
        for(int i = 0; i < count && FlakeCount < MaxFlakes; i++)
        {
            // Where along the edge it comes off, and a direction fanned out either side of straight ahead.
            float side = Rand() < 0.65f ? Math.Clamp(patch + Rand(-0.3f, 0.3f), -1f, 1f) : Rand(-1f, 1f);
            float fan = Rand(-0.75f, 0.75f) + side * 0.3f + patch * 0.25f;
            float cos = MathF.Cos(fan), sin = MathF.Sin(fan);
            float outX = dirX * cos - dirY * sin, outY = dirX * sin + dirY * cos;
            float kind = Rand();

            Flake f = default;
            f.X = x + nx * side * half + dirX * Rand(0f, 5f) * Scale;
            f.Y = y + ny * side * half + dirY * Rand(0f, 5f) * Scale;
            f.Phase = Rand(0f, MathF.Tau);

            if(kind < 0.4f)
            {
                float puff = 0.12f * speed + Rand(15f, 70f) * Scale;
                f.Vx = outX * puff;
                f.Vy = outY * puff - Rand(0f, 30f) * Scale;
                f.Term = Rand(45f, 85f) * Scale;
                f.Sway = 0.8f;
                f.Sprite = (byte)_rng.Next(0, 2);
                f.Alpha = (byte)Rand(90f, 150f);
                f.Fading = true;
                f.FadeRate = 170f;
                f.Ice = true;
            }
            else
            {
                bool chip = kind > 0.9f;
                float fling = (chip ? 0.45f : 0.3f) * speed + Rand(50f, 190f) * Scale;
                f.Vx = outX * fling;
                f.Vy = outY * fling - Rand(20f, 110f) * Scale;
                f.Term = (chip ? Rand(380f, 520f) : Rand(190f, 330f)) * Scale;
                f.Sway = chip ? 0.15f : 1.3f;
                f.Shape = (byte)(chip ? _rng.Next(ShardArt.Shavings + 1, ShardArt.Shavings + 3) : _rng.Next(1, ShardArt.Shavings + 1));
                f.Turn = Rand(0f, 360f);
                f.TurnRate = (chip ? Rand(420f, 900f) : Rand(160f, 560f)) * (Rand() < 0.5f ? -1f : 1f);
                f.Sprite = (byte)(chip ? 4 : 2);     // how much it adds to the pile when it lands
                f.Alpha = 240;
                f.Grace = 0.25f;
            }

            Flakes[FlakeCount++] = f;
        }
    }

    void AddSpray(float x, float y, int dir)
    {
        if(FlakeCount >= MaxFlakes)
            return;

        Flake f = default;
        f.X = x;
        f.Y = y;
        f.Vx = dir * Rand(120f, 380f) * Scale;
        f.Vy = -Rand(80f, 230f) * Scale;
        f.Term = Rand(150f, 220f) * Scale;
        f.Phase = Rand(0f, MathF.Tau);
        f.Sway = 0.2f;
        f.Sprite = (byte)_rng.Next(1, 5);
        f.Alpha = (byte)Rand(200f, 255f);
        f.Fading = true;
        Flakes[FlakeCount++] = f;
    }

    // ---------------------------------------------------------------- penguin

    void StartPenguin(Ledge l)
    {
        if(l.PenguinState != 0 || Occupied(l) || !FindRunway(l, out int from, out int to))
            return;

        float inset = 22f * Scale;
        l.PenguinState = PenguinRising;
        l.PenguinT = 0f;
        l.PenguinCarried = 0f;
        l.PenguinSpeed = 0f;
        l.PenguinPhase = 0f;
        l.PenguinFrom = from;
        l.PenguinTo = to;
        l.PenguinPos = l.PenguinDir > 0 ? from + inset : to - inset;
        l.Rig.Reset();
    }

    // Finds the penguin's runway: the longest stretch of the window top with no other window in front
    // of it. It needs room to walk, run, dive and still have a decent slide, so a stretch shorter than
    // that is not worth a visit, and false is returned.
    bool FindRunway(Ledge l, out int from, out int to)
    {
        from = 0;
        to = -1;
        int start = -1;
        int n = l.H.Length;

        for(int k = 0; k <= n; k++)
        {
            bool open = k < n && !l.Covered[k];
            if(open && start < 0)
                start = k;
            else if(!open && start >= 0)
            {
                if(k - start > to - from + 1)
                {
                    from = start;
                    to = k - 1;
                }

                start = -1;
            }
        }

        return to - from + 1 >= (int)(PenguinRunway * Scale);
    }

    void RunPenguin(Ledge l, float dt)
    {
        int n = l.H.Length;
        if(n == 0)
            return;

        if(l.PenguinState == 0)
        {
            if(!AutoPenguin || !FindRunway(l, out int from, out int to))
                return;

            // Along the bottom of a monitor a penguin only turns up when there is no window top free,
            // and then only every few minutes. It clears most of the drift as it goes, much as the
            // snowplow would, so it comes when the drift is about half as deep as the plow waits for.
            if(l.IsFloor)
            {
                if(_time < l.PenguinNext || Occupied(l) || WindowTopFree())
                    return;

                float deep = 0f;
                foreach(float h in l.H)
                    deep += h;

                if(deep / l.Width >= 0.45f * PlowAt * l.MaxH)
                {
                    l.PenguinNext = _time + Rand(240f, 480f);
                    StartPenguin(l);
                }

                return;
            }

            // Time for a visit once the drift along the runway is deep enough on average.
            float total = 0f;
            for(int k = from; k <= to; k++)
                total += l.H[k];

            if(total / (to - from + 1) >= PenguinAt * l.MaxH)
                StartPenguin(l);

            return;
        }

        // If the window has been made narrower mid-visit, the runway shrinks with it.
        l.PenguinTo = Math.Min(l.PenguinTo, n - 1);
        l.PenguinFrom = Math.Min(l.PenguinFrom, l.PenguinTo);

        int dir = l.PenguinDir;
        float body = PenguinArt.SlideWidth * PenguinArt.Size * Scale;
        float reach = body * 0.6f;      // how far ahead of its feet its nose ends up once it is lying down
        float end = dir > 0 ? l.PenguinTo - 14f * Scale : l.PenguinFrom + 14f * Scale;
        l.PenguinT += dt;

        switch(l.PenguinState)
        {
            case PenguinRising:
                if(l.PenguinT >= PenguinRiseTime)
                    NextPenguinStage(l, PenguinWaddling);
                break;

            case PenguinWaddling:
                l.PenguinSpeed = 38f * Scale;
                StepPenguin(l, dt, 11f);
                KickSnow(l);
                if(l.PenguinT >= PenguinWaddleTime)
                    NextPenguinStage(l, PenguinRunning);
                break;

            case PenguinRunning:
                // Picks up speed, then dives once it is going flat out or is running out of window.
                l.PenguinSpeed = MathF.Min(PenguinTopSpeed * Scale, l.PenguinSpeed + 300f * Scale * dt);

                // Its steps lengthen as it speeds up, so its feet quicken without becoming a blur.
                StepPenguin(l, dt, 26f + 22f * l.PenguinSpeed / (PenguinTopSpeed * Scale));
                KickSnow(l);
                if(l.PenguinSpeed >= PenguinTopSpeed * Scale || (end - l.PenguinPos) * dir < reach + 110f * Scale)
                    NextPenguinStage(l, PenguinDiving);
                break;

            case PenguinDiving:
                StepPenguin(l, dt, 48f);
                KickSnow(l);
                if(l.PenguinT >= PenguinDiveTime)
                {
                    // Landed on its belly: from here on the position is the tip of its nose.
                    l.PenguinPos += dir * reach;
                    NextPenguinStage(l, PenguinSliding);
                }
                break;

            case PenguinSliding:
                // The snow it is pushing slows it down as it goes.
                l.PenguinSpeed = MathF.Max(150f * Scale, l.PenguinSpeed - 60f * Scale * dt);
                l.PenguinPos += dir * l.PenguinSpeed * dt;
                bool arrived = dir > 0 ? l.PenguinPos >= end : l.PenguinPos <= end;
                if(arrived)
                    l.PenguinPos = end;

                PushSnow(l, body, arrived);
                if(arrived)
                {
                    l.PenguinPos -= dir * reach;
                    NextPenguinStage(l, PenguinGettingUp);
                }
                break;

            case PenguinGettingUp:
                // It finishes one of two ways, picked at random: flippers wide and over backwards,
                // or a leap and a somersault into a head-first dive.
                if(l.PenguinT >= PenguinGetUpTime)
                    NextPenguinStage(l, _rng.Next(2) == 0 ? PenguinSpreading : PenguinWindingUp);
                break;

            case PenguinSpreading:
                if(l.PenguinT >= PenguinSpreadTime)
                    NextPenguinStage(l, PenguinFalling);
                break;

            case PenguinFalling:
                // The snow flies up from the moment its back hits, so the splash covers it as it sinks,
                // instead of it fading away first and the puff coming afterwards.
                if(l.PenguinT >= PenguinFallTime * PenguinFallHold)
                    Splash(l, 5);

                if(l.PenguinT >= PenguinFallTime)
                    EndPenguinVisit(l);
                break;

            case PenguinWindingUp:
                if(l.PenguinT >= PenguinWindUpTime)
                    NextPenguinStage(l, PenguinFlipping);
                break;

            default:
                // Snow flies from the moment its head goes in, and more as the rest of it follows.
                if(l.PenguinT >= 0.62f)
                    Splash(l, 8);

                if(l.PenguinT >= PenguinFlipTime)
                    EndPenguinVisit(l);
                break;
        }

        l.PenguinPos = Math.Clamp(l.PenguinPos, 0f, n - 1);

        // Move the puppet's joints for this frame.
        if(l.PenguinState != 0)
            l.Rig.Update(l.PenguinState, l.PenguinT, l.PenguinPhase, l.PenguinSpeed / (PenguinTopSpeed * Scale), dt);
    }

    // On its feet, the penguin kicks the snow out from behind it as it goes, so the stretch it walks and
    // runs over is cleared as well as the stretch it slides over. It stays standing on the snow just ahead.
    void KickSnow(Ledge l)
    {
        int n = l.H.Length;
        int dir = l.PenguinDir;
        int heel = (int)(l.PenguinPos - dir * 6f * Scale);
        int from = dir > 0 ? l.PenguinFrom : Math.Clamp(heel, 0, n - 1);
        int to = dir > 0 ? Math.Clamp(heel, 0, n - 1) : l.PenguinTo;
        float residue = 1f * Scale;
        float flake = 9f * Scale * Scale;

        for(int k = from; k <= to; k++)
        {
            if(l.H[k] > residue)
            {
                l.PenguinCarried += l.H[k] - residue;
                l.H[k] = residue;
            }
        }

        bool hidden = l.Covered[Math.Clamp(heel, 0, n - 1)];
        for(int i = 0; i < 5 && l.PenguinCarried >= flake; i++)
        {
            l.PenguinCarried -= flake;
            if(!hidden)
                AddLoose(l.Left + heel - dir * Rand(0f, 10f) * Scale, l.Top - Rand(2f, 10f) * Scale, -dir * Rand(30f, 150f) * Scale, -Rand(50f, 170f) * Scale, true, 0.15f, l.Hwnd);
        }

        if(l.PenguinCarried > 60f * flake)
            l.PenguinCarried = 60f * flake;

        l.Active = 40;
    }

    // Moves the penguin on its feet. "stride" is the ground covered by one full step cycle, which keeps
    // the feet in time with how fast it is going instead of sliding over the snow.
    void StepPenguin(Ledge l, float dt, float stride)
    {
        float distance = l.PenguinSpeed * dt;
        l.PenguinPos += l.PenguinDir * distance;
        l.PenguinPhase += MathF.Tau * distance / (stride * PenguinArt.Size * Scale);
    }

    // Gone. The next visit runs the other way.
    static void EndPenguinVisit(Ledge l)
    {
        l.PenguinState = 0;
        l.PenguinDir = -l.PenguinDir;
    }

    // Throws up a few flakes of snow around the penguin, unless another window is hiding it.
    void Splash(Ledge l, int flakes)
    {
        int at = Math.Clamp((int)l.PenguinPos, 0, l.H.Length - 1);
        if(l.Covered[at])
            return;

        for(int i = 0; i < flakes; i++)
            AddLoose(l.Left + l.PenguinPos - l.PenguinDir * Rand(-6f, 24f) * Scale, l.Top - Rand(0f, 12f) * Scale, Rand(-120f, 120f) * Scale, -Rand(70f, 260f) * Scale, true, 0.15f, l.Hwnd);
    }

    static void NextPenguinStage(Ledge l, int stage)
    {
        l.PenguinState = stage;
        l.PenguinT = 0f;
    }

    // The sliding penguin scoops up the snow under it, pushes a small heap along in front, and flings
    // whatever will not fit off the window. At the far end the heap goes over the edge.
    void PushSnow(Ledge l, float body, bool atEnd)
    {
        int n = l.H.Length;
        int dir = l.PenguinDir;
        int front = (int)l.PenguinPos;
        int tail = front - dir * (int)body;
        float residue = 1f * Scale;
        float flake = 9f * Scale * Scale;

        int from = Math.Max(0, Math.Min(front, tail));
        int to = Math.Min(n - 1, Math.Max(front, tail));
        for(int k = from; k <= to; k++)
        {
            if(l.H[k] > residue)
            {
                l.PenguinCarried += l.H[k] - residue;
                l.H[k] = residue;
            }
        }

        if(atEnd)
        {
            // Everything still ahead of it on its runway, plus what it is carrying, goes over the end.
            for(int k = front + dir; k >= l.PenguinFrom && k <= l.PenguinTo; k += dir)
            {
                l.PenguinCarried += l.H[k];
                l.H[k] = 0f;
            }
        }
        else
        {
            l.PenguinCarried = BuildHeap(l, front, dir, (int)(44f * Scale), 15f * Scale, l.PenguinCarried);

            // Loose snow tumbles off the front of the heap and is run over again.
            if(l.PenguinCarried >= flake && Rand() < 0.6f)
            {
                l.PenguinCarried -= flake;
                AddLoose(l.Left + front + dir * Rand(8f, 40f) * Scale, l.Top - Rand(6f, 16f) * Scale, dir * Rand(60f, 190f) * Scale, -Rand(30f, 110f) * Scale, true, 0.05f);
            }
        }

        // Flung snow falls in front of this window and can settle on one underneath.
        int limit = atEnd ? 60 : 6;
        float x = l.Left + l.PenguinPos;
        bool hidden = l.Covered[Math.Clamp(front, 0, n - 1)];
        for(int i = 0; i < limit && l.PenguinCarried >= flake; i++)
        {
            l.PenguinCarried -= flake;
            if(!hidden)
            {
                // At the end of the run the snow goes forward, over the edge of the window.
                if(atEnd)
                    AddLoose(x + dir * Rand(0f, 10f) * Scale, l.Top - Rand(3f, 15f) * Scale, dir * Rand(40f, 170f) * Scale, -Rand(50f, 170f) * Scale, true, 0.15f, l.Hwnd);
                else if(Rand() < 0.75f)
                {
                    // While sliding it ploughs through the snow: the heap at its chest bursts upward, and
                    // because the penguin keeps going, the snow comes down behind it, having passed over
                    // its head. Some of that settles back on the window as a light dusting; the rest
                    // drops past the front of the window.
                    bool settles = Rand() < 0.35f;
                    AddLoose(x + dir * Rand(2f, 16f) * Scale, l.Top - Rand(8f, 18f) * Scale, dir * Rand(-30f, 70f) * Scale, -Rand(130f, 235f) * Scale, true, settles ? 0.4f : 0.15f, settles ? default : l.Hwnd);
                    if(settles)
                        Flakes[FlakeCount - 1].Sprite = 1;
                }
                else
                    AddLoose(x - dir * body * Rand(0.5f, 1.1f), l.Top - Rand(3f, 12f) * Scale, -dir * Rand(10f, 90f) * Scale, -Rand(60f, 190f) * Scale, true, 0.15f, l.Hwnd);
            }
        }

        if(atEnd || l.PenguinCarried > 60f * flake)
            l.PenguinCarried = atEnd ? 0f : 60f * flake;

        l.Active = 40;
    }

    // ---------------------------------------------------------------- windows

    void SyncLedges(List<TrackedWindow> windows, Point origin, float dt)
    {
        foreach(Ledge l in Ledges)
            l.Seen = l.IsFloor;

        // Windows 11 rounds window corners, so the drift stops a little short of each end.
        int inset = (int)(7f * Scale);
        float maxH = WindowMaxSnow * Scale * DepthScale;

        for(int z = 0; z < windows.Count; z++)
        {
            TrackedWindow w = windows[z];
            if(!w.LedgeCandidate || !SnowOnWindows)
                continue;

            int left = w.Rect.Left - origin.X + inset;
            int right = w.Rect.Right - origin.X - inset;
            int top = w.Rect.Top - origin.Y;
            if(right - left < 40 || !HasHeadroom((left + right) / 2, top))
                continue;

            if(!_byWindow.TryGetValue(w.Hwnd, out Ledge? l))
            {
                l = new Ledge();
                l.Hwnd = w.Hwnd;
                l.MaxH = maxH;
                l.Left = left;
                l.Right = right;
                l.Top = top;
                l.H = new float[right - left];
                l.Covered = new bool[right - left];
                _byWindow[w.Hwnd] = l;
                Ledges.Add(l);
            }
            else
            {
                int dx = left - l.Left;
                int dy = top - l.Top;

                if(right - left != l.Width)
                {
                    // The window was resized: keep the snow that still fits.
                    float[] h = new float[right - left];
                    Array.Copy(l.H, h, Math.Min(h.Length, l.H.Length));
                    l.H = h;
                    l.Covered = new bool[h.Length];
                    l.Active = 40;
                }
                else if(dx != 0)
                    Slide(l, dx);

                // Moving up or down carries the drift along. A quick back-and-forth shake drops all of it.
                float swing = 10f * Scale;
                bool shaken = l.ShakeX.Update(dx, _time, swing);
                shaken |= l.ShakeY.Update(dy, _time, swing);
                if(shaken)
                    Shed(l, dt > 0f ? Math.Clamp(dx / dt * 0.25f, -400f * Scale, 400f * Scale) : 0f);

                l.Left = left;
                l.Right = right;
                l.Top = top;
            }

            l.Seen = true;

            // Mark the columns hidden behind any window that is in front of this one.
            Array.Clear(l.Covered);
            for(int j = 0; j < z; j++)
            {
                RECT r = windows[j].Rect;
                int rTop = r.Top - origin.Y;
                int rBottom = r.Bottom - origin.Y;
                if(rTop >= top || rBottom <= top - maxH)
                    continue;

                int from = Math.Max(left, r.Left - origin.X) - left;
                int to = Math.Min(right, r.Right - origin.X) - left;
                for(int k = from; k < to; k++)
                    l.Covered[k] = true;
            }
        }

        // Windows that closed, minimised or maximised drop their snow.
        _gone.Clear();
        foreach(Ledge l in Ledges)
        {
            if(!l.Seen)
                _gone.Add(l);
        }

        foreach(Ledge l in _gone)
        {
            Shed(l, 0f);
            Ledges.Remove(l);
            _byWindow.Remove(l.Hwnd);
        }
    }

    // A window pushed against the top of its monitor has no room above it for snow.
    bool HasHeadroom(int x, int top)
    {
        foreach(Rectangle s in _screens)
        {
            if(x >= s.Left && x < s.Right && top > s.Top && top <= s.Bottom)
                return top - s.Top >= (int)(8f * Scale);
        }

        return false;
    }

    // ---------------------------------------------------------------- cursor

    // Cuts a cursor-sized hole through any drift the cursor moves through.
    void Plough(int x, int y, float dt)
    {
        if(!_hasCursor)
        {
            _cursorX = x;
            _cursorY = y;
            _hasCursor = true;
            return;
        }

        float dx = x - _cursorX;
        float dy = y - _cursorY;
        float distance = MathF.Sqrt(dx * dx + dy * dy);

        // A cursor sitting still does nothing, so snow can settle around it.
        if(distance < 0.5f || dt <= 0f)
            return;

        float radius = CursorRadius * Scale;
        float limit = 1500f * Scale;
        float vx = Math.Clamp(dx / dt, -limit, limit);
        float vy = Math.Clamp(dy / dt, -limit, limit);

        // A fast cursor can jump a long way in one frame, so carve along the whole path it took.
        int steps = Math.Clamp((int)(distance / radius) + 1, 1, 24);
        for(int s = 1; s <= steps; s++)
        {
            float px = _cursorX + dx * s / steps;
            float py = _cursorY + dy * s / steps;
            foreach(Ledge l in Ledges)
                Carve(l, px, py, radius, vx, vy);
        }

        _cursorX = x;
        _cursorY = y;
    }

    void Carve(Ledge l, float cx, float cy, float radius, float vx, float vy)
    {
        // Snow sits above the edge, so the cursor has to be above the edge to touch it.
        if(cy > l.Top + 1 || cy < l.Top - l.MaxH - radius)
            return;

        int from = Math.Max(l.Left, (int)(cx - radius));
        int to = Math.Min(l.Right - 1, (int)(cx + radius));
        float removed = 0f;

        for(int x = from; x <= to; x++)
        {
            int k = x - l.Left;
            float h = l.H[k];
            if(h <= 0f || l.Covered[k])
                continue;

            float off = x - cx;
            float half = MathF.Sqrt(MathF.Max(0f, radius * radius - off * off));

            // Everything from the bottom of the cursor's circle upward comes away.
            float keep = Math.Clamp(l.Top - (cy + half), 0f, h);
            if(keep < h)
            {
                removed += h - keep;
                l.H[k] = keep;
            }
        }

        if(removed <= 0f)
            return;

        l.Active = 40;

        // Snow knocked off a window falls away in front of it and can settle on a window underneath.
        // On the floor it lands again nearby, so it ends up pushed aside.
        int count = Math.Min(12, (int)(removed / (9f * Scale * Scale)) + 1);
        for(int i = 0; i < count; i++)
        {
            AddLoose(
                cx + Rand(-radius, radius),
                cy - Rand(0f, radius),
                vx * 0.3f + Rand(-60f, 60f) * Scale,
                MathF.Min(0f, vy * 0.2f) - Rand(30f, 140f) * Scale,
                true,
                0.15f,
                l.Hwnd);
        }
    }
}
