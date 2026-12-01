namespace SnowDrift;

// A value that chases a target the way something on a spring would: it speeds up, overshoots a little
// and settles. Running the puppet's joints through these is what makes one movement melt into the next,
// and gives loose parts like the flippers their lag and wobble.
internal struct Spring
{
    public float Value, Speed;

    // "stiffness" is how hard it pulls toward the target, "drag" how quickly the wobble dies away.
    public void Step(float target, float stiffness, float drag, float dt)
    {
        Speed += (stiffness * (target - Value) - drag * Speed) * dt;
        Value += Speed * dt;
    }

    public void Set(float value)
    {
        Value = value;
        Speed = 0f;
    }
}

// Works out, every frame, where each piece of the penguin puppet is and how it is turned.
// All distances are in the design grid's units and all angles in degrees, for a penguin facing right
// (x forward, y down, positive angles tipping forward). The overlay turns these into pixels.
//
// Nothing here switches abruptly. Each stage of the visit only sets targets: where a joint should
// settle, and how strong each rhythmic movement (rocking, paddling, wagging) should be. Springs carry
// the joints and those strengths toward their targets, so every change is eased in and out.
internal sealed class PenguinRig
{
    // ---- what the overlay reads
    public float Lean;                  // how far the body is tipped about its hips
    public float HipX, HipY;            // where the hips are, measured from the spot on the ground beneath it
    public float Wide, Tall;            // squash and stretch of the body (1 = normal)
    public float Head;                  // how the head is turned, relative to the body
    public float NearWing, FarWing;     // how each flipper is turned, relative to hanging straight down the body
    public float Tail;
    public float Foot0X, Foot0Y, Foot0Turn, Foot1X, Foot1Y, Foot1Turn;
    public float Sink;                  // 0 = fully up, 1 = sunk out of sight below the surface
    public bool Blink;

    // ---- where the joints settle
    Spring _lean, _stance, _tall, _head, _level, _near, _far, _attach, _trail;

    // ---- how strong each rhythmic movement is
    Spring _stride, _lift, _bob, _swing;        // steps: reach of the feet, how high they lift, body bounce, flipper swing
    Spring _rockWalk, _rockRun;                 // rocking from foot to foot at a walk, and the quicker rock of a run
    Spring _paddle, _windmill, _wobble, _flutter, _wag, _wagFast;

    float _clock, _nextBlink = 1.5f, _blinkLeft;
    readonly Random _rng = new();

    public void Reset()
    {
        _lean = default;
        _trail = default;
        _attach = default;
        _stride = default;
        _lift = default;
        _bob = default;
        _swing = default;
        _rockWalk = default;
        _rockRun = default;
        _paddle = default;
        _windmill = default;
        _wobble = default;
        _flutter = default;
        _wag = default;
        _wagFast = default;
        _head = default;
        _stance.Set(1f);
        _tall.Set(1f);
        _level.Set(0.7f);
        _near.Set(16f);
        _far.Set(12f);
        _blinkLeft = 0f;

        // Fill in the values the overlay reads, so it can be drawn before its first proper update.
        Update(Simulation.PenguinRising, 0f, 0f, 0f, 0f);
    }

    // "stage" and "t" are the stage of the visit and the seconds spent in it. "phase" is where it is in
    // its step, and "pace" how fast it is going as a share of its top speed.
    public void Update(int stage, float t, float phase, float pace, float dt)
    {
        _clock += dt;

        // ---- targets for this stage
        float lean = 0f, stance = 1f, tall = 1f, head = 0f, level = 0.7f, near = 16f, far = 12f, attach = 0f;
        float stride = 0f, lift = 0f, bob = 0f, swing = 0f, rockWalk = 0f, rockRun = 0f;
        float paddle = 0f, windmill = 0f, wobble = 0f, flutter = 0f, wag = 0f, wagFast = 0f;
        float air = 0f, sink = 0f, shake = 0f, spin = 0f;
        bool eyesShut = false;

        switch(stage)
        {
            case Simulation.PenguinRising:
            {
                // Pops up stretched tall, flippers out for balance, and shakes the snow off its head.
                float up = Math.Clamp(t / Simulation.PenguinRiseTime, 0f, 1f);
                sink = (1f - up) * (1f - up);
                tall = up < 0.7f ? 1.08f : 1f;
                near = 34f;
                far = 30f;
                shake = 11f * MathF.Sin(t * 34f) * MathF.Exp(-t * 4f) * (1f - up);
                break;
            }

            case Simulation.PenguinWaddling:
                lean = 1f;
                near = 14f;
                far = 10f;
                stride = 2.2f;
                lift = 1f;
                bob = 0.35f;
                swing = 10f;
                rockWalk = 6f;
                wag = 7f;
                break;

            case Simulation.PenguinRunning:
                // Everything grows with its speed: the lean, the stride, the bounce, the sweep of the flippers.
                lean = 8f + 20f * pace;
                stance = 1f - 0.065f * pace;
                level = 0.55f;
                near = 30f + 34f * pace;
                far = 26f + 30f * pace;
                stride = 2.6f + 2.2f * pace;
                lift = 1.4f + 1.6f * pace;
                bob = 0.5f + 0.6f * pace;
                swing = 17f;
                rockRun = 3f;
                wag = 5f;
                break;

            case Simulation.PenguinDiving:
            {
                float along = Math.Clamp(t / Simulation.PenguinDiveTime, 0f, 1f);
                level = 0.75f;
                if(along < Simulation.PenguinCrouchShare)
                {
                    // Gathers itself: down on its haunches, flippers drawn back.
                    lean = 22f;
                    stance = 0.92f;
                    tall = 0.84f;
                    near = 50f;
                    far = 44f;
                    stride = 1.2f;
                }
                else
                {
                    // The leap: flippers flung forward, then laid back as it comes down flat.
                    float flight = (along - Simulation.PenguinCrouchShare) / (1f - Simulation.PenguinCrouchShare);
                    lean = 34f + 54f * flight * (2f - flight);
                    tall = 1.08f - 0.08f * flight;
                    near = flight < 0.4f ? -34f : 20f;
                    far = flight < 0.4f ? -40f : 14f;
                    attach = 1f;
                    air = 7.2f * MathF.Sin(flight * MathF.PI);
                }

                break;
            }

            case Simulation.PenguinSliding:
                // Flat on its belly with its head up, flippers lying back along its body and lifting
                // in turn as it paddles. It lands with a squash that jiggles out.
                lean = 88f;
                level = 0.84f;
                tall = t < 0.09f ? 0.8f : 1f;
                near = 20f;
                far = 16f;
                attach = 1f;
                paddle = 18f;
                wobble = 2.5f;
                flutter = 14f;
                wag = 5f;
                eyesShut = t < 0.16f;
                break;

            case Simulation.PenguinGettingUp:
                // Pushes down against the ledge with its flippers first, then swings upright.
                near = t < Simulation.PenguinGetUpTime * 0.4f ? -42f : 26f;
                far = t < Simulation.PenguinGetUpTime * 0.4f ? -36f : 20f;
                stride = 0.8f;
                break;

            case Simulation.PenguinSpreading:
            {
                // Flippers flung wide, chin up, two hops and a wagging tail.
                float along = Math.Clamp(t / Simulation.PenguinSpreadTime, 0f, 1f);
                lean = -3f;
                near = 118f;
                far = -112f;
                tall = 1.03f;
                head = -9f;
                wagFast = 14f;
                if(along > 0.3f)
                    air = 2.6f * MathF.Abs(MathF.Sin((along - 0.3f) / 0.7f * MathF.Tau));

                break;
            }

            case Simulation.PenguinFalling:
            {
                // Over it goes, slowly at first, flippers windmilling, and down out of sight.
                float along = Math.Clamp(t / Simulation.PenguinFallTime, 0f, 1f);
                float tipping = Math.Clamp(along / Simulation.PenguinFallHold, 0f, 1f);
                float sinking = Math.Clamp((along - Simulation.PenguinFallHold) / (1f - Simulation.PenguinFallHold), 0f, 1f);
                lean = -88f * MathF.Pow(tipping, 1.6f);
                level = 0.3f;
                near = 124f;
                far = -118f;
                attach = 1f;
                head = 12f;
                windmill = 13f;
                sink = sinking * sinking;
                eyesShut = tipping > 0.55f;
                break;
            }

            case Simulation.PenguinWindingUp:
                // Sinks down on its haunches with its flippers drawn back, ready to spring. The head
                // stops trying to stay level, since it is about to go round with the body.
                lean = 8f;
                tall = 0.8f;
                near = 62f;
                far = 54f;
                head = -6f;
                level = 0f;
                break;

            case Simulation.PenguinStanding:
                // Waiting its turn in a snowball fight: upright, flippers a little out, tail going.
                near = 24f;
                far = 18f;
                wag = 6f;
                head = -3f;
                break;

            case Simulation.PenguinThrowing:
                if(t < Simulation.PenguinThrowRelease)
                {
                    // The wind-up: it rocks back with the throwing flipper cocked high behind it.
                    lean = -15f;
                    tall = 0.94f;
                    near = 158f;
                    far = -30f;
                    head = -6f;
                }
                else
                {
                    // And the throw: the whole body snaps forward and the flipper comes through after it.
                    lean = 17f;
                    tall = 1.06f;
                    near = -82f;
                    far = 40f;
                }

                break;

            case Simulation.PenguinHit:
                // Splat. It rocks back on its heels, flippers flailing, eyes screwed shut.
                lean = t < 0.3f ? -24f : -4f;
                near = 70f;
                far = -60f;
                head = t < 0.3f ? 14f : 0f;
                windmill = t < 0.4f ? 11f : 0f;
                shake = 9f * MathF.Sin(t * 36f) * MathF.Exp(-t * 5f);
                eyesShut = t < 0.5f;
                break;

            case Simulation.PenguinDucking:
            {
                // The fight is over: down it goes behind the window again.
                float down = Math.Clamp(t / Simulation.PenguinDuckTime, 0f, 1f);
                sink = down * down;
                near = 30f;
                far = 26f;
                break;
            }

            default:
            {
                // The leap: up it goes, tucked into a ball for one and a half turns, then it straightens
                // out, flippers stretched ahead of it, and goes in head first. It rises and falls the
                // way anything thrown does, and keeps on falling once it reaches the snow.
                air = 111f * t - 154.5f * t * t;
                float turning = Math.Clamp(t / Simulation.PenguinFlipAir, 0f, 1f);
                spin = 540f * MathF.Pow(turning, 1.15f);
                level = 0f;
                attach = 1f;
                if(turning < 0.68f)
                {
                    tall = t < 0.08f ? 1.12f : 0.9f;
                    near = 72f;
                    far = 62f;
                    head = 18f;
                }
                else
                {
                    tall = 1.08f;
                    near = 168f;
                    far = -168f;
                }

                eyesShut = turning > 0.8f;
                break;
            }
        }

        // ---- let the springs chase the targets. The body and head are firm, the flippers loose so they
        // trail behind and overshoot, and the squash is bouncy so a landing jiggles. Toppling over has to
        // keep up with the fall, while getting back up is a slower heave.
        bool falling = stage == Simulation.PenguinFalling;
        bool rising = stage == Simulation.PenguinGettingUp || stage == Simulation.PenguinSpreading;
        if(stage == Simulation.PenguinFlipping)
        {
            // A somersault is too quick for a spring to follow, so the body is simply put where it should be.
            _lean.Speed = dt > 0f ? (spin - _lean.Value) / dt : 0f;
            _lean.Value = spin;
        }
        else
            _lean.Step(lean, falling ? 520f : rising ? 140f : 230f, falling ? 40f : rising ? 20f : 23f, dt);

        _stance.Step(stance, 300f, 28f, dt);
        _tall.Step(tall, 260f, 14f, dt);
        _level.Step(level, 120f, 22f, dt);
        _head.Step(head, 260f, 27f, dt);
        _near.Step(near, 130f, 13f, dt);
        _far.Step(far, 115f, 12f, dt);
        _attach.Step(attach, 420f, 41f, dt);

        _stride.Step(stride, 160f, 25f, dt);
        _lift.Step(lift, 160f, 25f, dt);
        _bob.Step(bob, 160f, 25f, dt);
        _swing.Step(swing, 160f, 25f, dt);
        _rockWalk.Step(rockWalk, 160f, 25f, dt);
        _rockRun.Step(rockRun, 160f, 25f, dt);
        _paddle.Step(paddle, 160f, 25f, dt);
        _windmill.Step(windmill, 260f, 32f, dt);
        _wobble.Step(wobble, 160f, 25f, dt);
        _flutter.Step(flutter, 160f, 25f, dt);
        _wag.Step(wag, 160f, 25f, dt);
        _wagFast.Step(wagFast, 160f, 25f, dt);

        // ---- body: the settled tilt, plus rocking with its steps and a wobble when sliding
        float rocking = _rockWalk.Value * MathF.Sin(phase) + _rockRun.Value * MathF.Sin(2f * phase);
        float breathing = 0.012f * MathF.Sin(_clock * 2.4f);
        float bounce = _bob.Value * MathF.Abs(MathF.Sin(phase));

        Lean = _lean.Value + rocking + _wobble.Value * MathF.Sin(_clock * 9f);
        Tall = Math.Clamp(_tall.Value + breathing + 0.04f * _bob.Value * MathF.Cos(2f * phase), 0.7f, 1.2f);
        Wide = 1f / Tall;

        // How high the hips sit depends on how it is tipped: upright they are a leg's length up,
        // flat on its belly only half its thickness. This keeps it resting on the ground at any angle.
        float tip = Lean * MathF.PI / 180f;
        float upright = PenguinArt.HipHeight * Tall * MathF.Cos(tip);
        float flat = 6f * Wide * MathF.Sin(tip);
        HipX = 0f;
        HipY = -_stance.Value * MathF.Sqrt(upright * upright + flat * flat) - bounce - air;
        Sink = sink;

        // ---- head: it tries to stay level whatever the body is doing, nods a touch with each step,
        // and shakes the snow off when it first pops up
        Head = _head.Value - Math.Clamp(Lean * _level.Value, -90f, 90f) + 2.5f * MathF.Min(1f, _bob.Value) * MathF.Sin(2f * phase + 0.6f) + shake;

        // ---- flippers: they swing against each other with the steps, paddle in turn when sliding and
        // windmill when it loses its balance. They also trail behind when the body turns quickly and lift
        // when it drops, eased in through a spring of its own so it never twitches.
        _trail.Step(Math.Clamp(-_lean.Speed * 0.045f, -22f, 22f) + Math.Clamp(-_stance.Speed * 3f, -10f, 10f), 200f, 28f, dt);
        float stepSwing = _swing.Value * MathF.Sin(phase);
        float paddling = _paddle.Value * MathF.Sin(_clock * 7f);
        float flailing = _windmill.Value * MathF.Sin(_clock * 38f);
        NearWing = _near.Value + stepSwing + paddling + flailing + _trail.Value;
        FarWing = _far.Value - stepSwing - _paddle.Value * MathF.Sin(_clock * 7f + 1f) - _windmill.Value * MathF.Sin(_clock * 38f + 2f) + _trail.Value * Math.Clamp(_far.Value / 20f, -1f, 1f);

        // ---- tail: a slow wag as it goes, a quick one when it is pleased with itself, and a flick
        // whenever the body turns sharply
        Tail = _wag.Value * MathF.Sin(_clock * 11f) + _wagFast.Value * MathF.Sin(_clock * 30f) + Math.Clamp(-_lean.Speed * 0.03f, -12f, 12f);

        // ---- feet. On the ground they take turns, one swinging forward through the air while the other
        // pushes back. In the air and on its belly they go with the body. The two are blended.
        float apart = 1f - MathF.Min(1f, _stride.Value / 2.2f);     // standing still, the feet sit side by side
        float cos = MathF.Cos(tip), sin = MathF.Sin(tip);
        float joined = Math.Clamp(_attach.Value, 0f, 1f);
        float fluttering = _flutter.Value * MathF.Sin(_clock * 15f);

        for(int i = 0; i < 2; i++)
        {
            float step = phase + i * MathF.PI;
            float rest = i == 0 ? PenguinArt.BackFootX : PenguinArt.FrontFootX;
            float groundX = rest * apart + 0.3f * (1f - apart) + MathF.Sin(step) * _stride.Value;
            float groundY = -0.9f - MathF.Max(0f, MathF.Cos(step)) * _lift.Value;
            float groundTurn = 13f * MathF.Sin(step) * MathF.Min(1f, _stride.Value / 3f);

            float ox = rest * Wide;
            float oy = PenguinArt.FootY * Tall;
            float bodyX = HipX + ox * cos - oy * sin;
            float bodyY = HipY + ox * sin + oy * cos;
            float bodyTurn = Lean + (i == 0 ? fluttering : -fluttering);

            float fx = groundX + (bodyX - groundX) * joined;
            float fy = groundY + (bodyY - groundY) * joined;
            float turn = groundTurn + (bodyTurn - groundTurn) * joined;

            if(i == 0)
            {
                Foot0X = fx;
                Foot0Y = fy;
                Foot0Turn = turn;
            }
            else
            {
                Foot1X = fx;
                Foot1Y = fy;
                Foot1Turn = turn;
            }
        }

        // ---- blinking: now and then of its own accord, and whenever something makes it flinch
        _nextBlink -= dt;
        if(_nextBlink <= 0f)
        {
            _blinkLeft = 0.13f;
            _nextBlink = 1.8f + 2.6f * (float)_rng.NextDouble();
        }

        if(_blinkLeft > 0f)
            _blinkLeft -= dt;

        Blink = eyesShut || _blinkLeft > 0f;
    }
}
