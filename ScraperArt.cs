namespace SnowDrift;

// Paints the ice scraper that stands in for the pointer while the screen is frozen: a pale blue blade
// on a red handle. It is painted once, pointing to the right with the middle of the blade's edge as its
// turning point, and the overlay then turns it to face whichever way it is being pushed.
// (It is painted with the same routine as the penguin's pieces, which is why it borrows their type.)
internal static class ScraperArt
{
    // How much bigger than its design grid the scraper is drawn, and half the width of its blade in grid units.
    public const float Size = 1.3f;
    public const float BladeHalf = 13f;

    public static PenguinPart Build(float scale)
    {
        return PenguinArt.Paint(-43f, -15f, 2f, 15f, 0f, 0f, scale * Size, Sample);
    }

    // The colour of the scraper at one point of its grid, or 0 for empty space. The blade's edge runs up
    // and down through x = 0; the handle stretches away behind it toward negative x.
    static uint Sample(float x, float y)
    {
        float across = MathF.Abs(y);

        // The blade widens from where it joins the handle out to its edge.
        if(x >= -13f && x <= 0f)
        {
            float half = 8f + (x + 13f) / 13f * 5f;
            if(across <= half)
            {
                if(x >= -1.7f)
                    return PenguinArt.Rgb(38, 58, 80);        // the hard scraping edge
                if(across > half - 0.9f || x < -12.1f)
                    return PenguinArt.Rgb(70, 104, 138);      // outline
                return y < -half * 0.35f ? PenguinArt.Rgb(206, 233, 252) : PenguinArt.Rgb(170, 212, 244);
            }
        }

        // The handle, rounded at its far end, with a darker grip.
        bool shaft = x >= -36.5f && x <= -11f && across <= 4.5f;
        bool end = (x + 36.5f) * (x + 36.5f) + y * y <= 4.5f * 4.5f;
        if(shaft || end)
            return x >= -34f && x <= -23f ? PenguinArt.Rgb(160, 44, 32) : PenguinArt.Rgb(214, 72, 52);

        return 0;
    }
}
