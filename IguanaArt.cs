namespace SnowDrift;

// The pieces of the iguana puppet.
internal sealed class IguanaParts
{
    public PenguinPart Body = new(), Head = new(), Tail1 = new(), Tail2 = new(), Tail3 = new(), Leg = new(), FarLeg = new();
}

// Paints the iguana. In Key West, when a cold snap comes, iguanas drop out of the trees; they are not
// hurt, and wander off once they have gathered themselves. Ours does the same.
//
// Like the penguin it is a jointed puppet: a body, a head on a neck, a tail in three lengths and four
// legs, each painted once and then turned about its joint every frame. Everything faces right.
// (The pieces are painted with the same routine as the penguin's, which is why they borrow its type.)
internal static class IguanaArt
{
    // How much bigger than its design grid the iguana is drawn.
    public const float Size = 1.6f;

    // Where the joints are, measured from the middle of the body.
    public const float NeckX = 8f, NeckY = -0.7f;
    public const float TailX = -8.2f, TailY = 0.3f;
    public const float FrontHipX = 5.4f, BackHipX = -5.6f, HipY = 1.8f;
    public const float TailLength = 7.4f;       // from one tail joint to the next
    public const float LegLength = 6.3f;        // from hip to the sole of the foot

    public static IguanaParts Build(float scale)
    {
        float dots = scale * Size;
        IguanaParts parts = new IguanaParts();
        parts.Body = PenguinArt.Paint(-10.5f, -6.5f, 10.5f, 4.5f, 0f, 0f, dots, Body);
        parts.Head = PenguinArt.Paint(-2f, -4.2f, 8.6f, 6f, 0f, 0f, dots, Head);
        _from = 2.9f; _to = 2f;
        parts.Tail1 = PenguinArt.Paint(-8.4f, -3.4f, 1.6f, 3.4f, 0f, 0f, dots, Tail);
        _from = 2f; _to = 1.05f;
        parts.Tail2 = PenguinArt.Paint(-8.4f, -3.4f, 1.6f, 3.4f, 0f, 0f, dots, Tail);
        _from = 1.05f; _to = 0.15f;
        parts.Tail3 = PenguinArt.Paint(-8.4f, -3.4f, 1.6f, 3.4f, 0f, 0f, dots, Tail);
        _far = false;
        parts.Leg = PenguinArt.Paint(-2f, -1.8f, 4.6f, 7.6f, 0f, 0f, dots, Leg);
        _far = true;
        parts.FarLeg = PenguinArt.Paint(-2f, -1.8f, 4.6f, 7.6f, 0f, 0f, dots, Leg);

        return parts;
    }

    static float _from, _to;    // how thick the length of tail being painted is at each end
    static bool _far;           // painting a leg on the far side, which is in shadow

    static readonly uint Green = PenguinArt.Rgb(96, 172, 72);
    static readonly uint Shade = PenguinArt.Rgb(74, 146, 60);
    static readonly uint Belly = PenguinArt.Rgb(170, 210, 122);
    static readonly uint Dark = PenguinArt.Rgb(46, 104, 50);
    static readonly uint Line = PenguinArt.Rgb(28, 66, 36);

    static float Stroke(float x, float y, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float along = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
        float px = x - (ax + dx * along), py = y - (ay + dy * along);

        return MathF.Sqrt(px * px + py * py);
    }

    static uint Body(float x, float y)
    {
        float bx = x / 9.2f, by = y / 3.7f;
        if(bx * bx + by * by <= 1f)
        {
            if(y > 1.3f)
                return Belly;

            // Faint darker bands down its flanks.
            float band = (x + 9f) / 3.4f;
            band -= MathF.Floor(band);

            return band < 0.28f && y > -2.2f ? Shade : Green;
        }

        // The row of spines down its back: a saw-tooth standing on the top of the body.
        if(x >= -8.8f && x <= 8.8f)
        {
            float ridge = -3.7f * MathF.Sqrt(MathF.Max(0f, 1f - bx * bx));
            float tooth = (x + 9f) / 1.7f;
            tooth -= MathF.Floor(tooth);
            if(y <= ridge + 0.3f && y >= ridge - 2.2f * (1f - tooth))
                return Line;
        }

        return 0;
    }

    static uint Head(float x, float y)
    {
        float eye = MathF.Sqrt((x - 4.5f) * (x - 4.5f) + (y + 1.5f) * (y + 1.5f));
        if(eye <= 0.95f)
            return eye <= 0.5f ? PenguinArt.Rgb(20, 20, 24) : PenguinArt.Rgb(250, 214, 90);

        // The neck, running back into the body, then the head itself.
        bool neck = Stroke(x, y, -1f, 0.2f, 2.5f, -0.4f) <= 2.6f;
        float hx = (x - 3.9f) / 4.3f, hy = (y + 0.6f) / 2.7f;
        bool head = hx * hx + hy * hy <= 1f;
        if(head || neck)
        {
            // The line of its mouth.
            if(head && x > 4.4f && MathF.Abs(y - 0.5f - (8f - x) * 0.08f) < 0.22f)
                return Line;

            return y > 0.9f ? Belly : Green;
        }

        // The flap of skin under its chin.
        float dx = (x - 1.8f) / 2.5f, dy = (y - 1.6f) / 3.4f;
        if(y >= 1f && dx * dx + dy * dy <= 1f)
            return PenguinArt.Rgb(214, 150, 70);

        return 0;
    }

    // One length of tail, running back from its joint and narrowing as it goes, with dark bands round it.
    static uint Tail(float x, float y)
    {
        if(x > 1.2f || x < -8.2f)
            return 0;

        float along = Math.Clamp(-x / TailLength, 0f, 1f);
        float half = _from + (_to - _from) * along;

        // Rounded off at the joint end so that it turns cleanly inside the piece ahead of it.
        if(x > 0f && x * x + y * y > half * half)
            return 0;
        if(MathF.Abs(y) > half)
            return 0;

        float band = -x / 2.5f;
        band -= MathF.Floor(band);

        return band < 0.4f ? Dark : Green;
    }

    // A leg: thigh down to the knee, shin down to the ankle, and a foot with long toes.
    static uint Leg(float x, float y)
    {
        uint colour = _far ? PenguinArt.Rgb(34, 82, 40) : Dark;
        if(Stroke(x, y, 0f, 0f, 1.7f, 3f) <= 1.25f || Stroke(x, y, 1.7f, 3f, 0.3f, 5.9f) <= 0.95f)
            return colour;
        if(Stroke(x, y, 0.3f, 5.9f, 3.4f, 6.5f) <= 0.5f || Stroke(x, y, 0.3f, 5.9f, 3f, 5.5f) <= 0.4f)
            return colour;

        return 0;
    }
}
