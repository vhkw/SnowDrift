namespace SnowDrift;

// Paints the iguana. In Key West, when a cold snap comes, iguanas go stiff and drop out of the trees;
// they are not hurt, and get up and wander off once they warm through. Ours does the same.
// There are three pictures: one with its legs stuck out stiff, and two of it mid-stride for running.
// It faces right, and the middle of its body is its turning point.
// (It is painted with the same routine as the penguin's pieces, which is why it borrows their type.)
internal static class IguanaArt
{
    // How much bigger than its design grid the iguana is drawn.
    public const float Size = 1.6f;

    public static PenguinPart[] Build(float scale)
    {
        float dots = scale * Size;
        PenguinPart[] parts = new PenguinPart[3];
        for(int i = 0; i < 3; i++)
        {
            _pose = i;
            parts[i] = PenguinArt.Paint(-31f, -8f, 17f, 10f, 0f, 0f, dots, Sample);
        }

        return parts;
    }

    static int _pose;   // 0 = stiff, 1 and 2 = the two halves of a running stride

    static readonly uint Green = PenguinArt.Rgb(96, 172, 72);
    static readonly uint Belly = PenguinArt.Rgb(168, 208, 120);
    static readonly uint Dark = PenguinArt.Rgb(46, 104, 50);
    static readonly uint Line = PenguinArt.Rgb(28, 66, 36);

    static float Stroke(float x, float y, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float along = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
        float px = x - (ax + dx * along), py = y - (ay + dy * along);

        return MathF.Sqrt(px * px + py * py);
    }

    // One leg: a thigh down from the body to a knee, then a shin to the foot, with toes splayed forward.
    static bool Leg(float x, float y, float hipX, float kneeX, float footX)
    {
        return Stroke(x, y, hipX, 2f, kneeX, 5.2f) <= 1.15f || Stroke(x, y, kneeX, 5.2f, footX, 8.2f) <= 0.9f
            || Stroke(x, y, footX, 8.2f, footX + 2.4f, 8.6f) <= 0.55f;
    }

    // The colour of the iguana at one point of its grid, or 0 for empty space.
    static uint Sample(float x, float y)
    {
        // Eye.
        float eye = MathF.Sqrt((x - 12.4f) * (x - 12.4f) + (y + 2.1f) * (y + 2.1f));
        if(eye <= 0.95f)
            return eye <= 0.5f ? PenguinArt.Rgb(20, 20, 24) : PenguinArt.Rgb(250, 214, 90);

        // Legs. Stiff, they stick straight out; running, the front and back pairs swing opposite ways.
        float swing = _pose == 0 ? 0f : _pose == 1 ? 2.6f : -2.6f;
        bool leg = _pose == 0
            ? Leg(x, y, 5.5f, 7f, 8.5f) || Leg(x, y, -5.5f, -6.5f, -7.5f)
            : Leg(x, y, 5.5f, 6.5f + swing, 7f + swing * 1.6f) || Leg(x, y, -5.5f, -5.5f - swing, -6f - swing * 1.6f);

        // Body, head and tail.
        float bx = x / 9.2f, by = y / 3.7f;
        bool body = bx * bx + by * by <= 1f;
        float hx = (x - 11.6f) / 4.2f, hy = (y + 1.3f) / 2.7f;
        bool head = hx * hx + hy * hy <= 1f;

        // The tail tapers away behind, drooping a little, with dark bands around it.
        bool tail = false;
        float along = -8f - x;
        if(along >= -1.5f && x >= -30f)
        {
            float middle = 0.4f + along * along * 0.007f;
            float half = MathF.Max(0.25f, 2.9f * (1f - (along + 1.5f) / 24f));
            tail = MathF.Abs(y - middle) <= half;
        }

        // The flap of skin under its chin.
        float dx = (x - 9.6f) / 2.5f, dy = (y - 1.2f) / 3.3f;
        bool dewlap = y >= 0.6f && dx * dx + dy * dy <= 1f;

        // The row of spines down its back: a saw-tooth standing on the top of the body.
        bool spines = false;
        if(x >= -9f && x <= 9.5f)
        {
            float ridge = -3.7f * MathF.Sqrt(MathF.Max(0f, 1f - bx * bx));
            float tooth = (x + 9f) / 1.7f;
            tooth -= MathF.Floor(tooth);
            spines = y <= ridge + 0.3f && y >= ridge - 2.1f * (1f - tooth);
        }

        if(body || head || tail)
        {
            // A thin dark line where the body meets empty space, picked out along the top.
            if(tail && !body && along > 2f && MathF.Floor(along / 2.6f) % 2f == 0f)
                return Dark;
            if(head && !body && y > 0.4f)
                return Belly;

            return y > 1.4f && (body || head) ? Belly : Green;
        }

        if(dewlap)
            return PenguinArt.Rgb(214, 150, 70);
        if(leg)
            return Dark;
        if(spines)
            return Line;

        return 0;
    }
}
