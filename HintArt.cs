using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SnowDrift;

// Draws the reminder shown at the bottom of a frozen screen: a dark, see-through pill reading
// "Press esc to exit", with "esc" set in a little key cap. Unlike everything else the app draws, this
// contains lettering, so it is drawn with Windows' own drawing tools and then copied out as pixels.
internal static class HintArt
{
    // Returns the picture as pixels in the form the overlay uses, or an empty picture if it could not
    // be drawn for any reason. A missing reminder must never stop the screen from freezing.
    public static uint[] Build(float scale, out int width, out int height)
    {
        width = 0;
        height = 0;

        try
        {
            using Font font = new Font("Segoe UI", 18f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            using Font keyFont = new Font("Segoe UI", 15f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            using StringFormat tight = (StringFormat)StringFormat.GenericTypographic.Clone();

            // Measure the three pieces of text first, since the pill is sized to fit them.
            SizeF press, key, exit;
            using(Bitmap probe = new Bitmap(1, 1))
            using(Graphics measure = Graphics.FromImage(probe))
            {
                measure.TextRenderingHint = TextRenderingHint.AntiAlias;
                press = measure.MeasureString("Press", font, PointF.Empty, tight);
                key = measure.MeasureString("esc", keyFont, PointF.Empty, tight);
                exit = measure.MeasureString("to exit", font, PointF.Empty, tight);
            }

            float pad = 24f * scale, gap = 12f * scale, keyPad = 12f * scale, keyHeight = 32f * scale;
            float keyWidth = key.Width + 2f * keyPad;
            width = (int)MathF.Ceiling(pad + press.Width + gap + keyWidth + gap + exit.Width + pad);
            height = (int)MathF.Ceiling(56f * scale);
            float middle = height / 2f;

            using Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using(Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);

                using SolidBrush dark = new SolidBrush(Color.FromArgb(178, 38, 40, 46));
                using SolidBrush white = new SolidBrush(Color.White);
                using SolidBrush cap = new SolidBrush(Color.FromArgb(56, 255, 255, 255));
                using Pen rim = new Pen(Color.FromArgb(64, 255, 255, 255), scale);
                using Pen capRim = new Pen(Color.FromArgb(150, 255, 255, 255), 1.2f * scale);

                using(GraphicsPath pill = Rounded(new RectangleF(0.5f, 0.5f, width - 1f, height - 1f), height / 2f - 0.5f))
                {
                    g.FillPath(dark, pill);
                    g.DrawPath(rim, pill);
                }

                float x = pad;
                g.DrawString("Press", font, white, x, middle - press.Height / 2f, tight);
                x += press.Width + gap;

                using(GraphicsPath keyCap = Rounded(new RectangleF(x, middle - keyHeight / 2f, keyWidth, keyHeight), 7f * scale))
                {
                    g.FillPath(cap, keyCap);
                    g.DrawPath(capRim, keyCap);
                }

                g.DrawString("esc", keyFont, white, x + keyPad, middle - key.Height / 2f, tight);
                x += keyWidth + gap;
                g.DrawString("to exit", font, white, x, middle - exit.Height / 2f, tight);
            }

            // Copy the finished picture out, a row at a time.
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            int[] raw = new int[width * height];
            for(int y = 0; y < height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, raw, y * width, width);

            bitmap.UnlockBits(data);

            uint[] pixels = new uint[raw.Length];
            Buffer.BlockCopy(raw, 0, pixels, 0, raw.Length * 4);

            return pixels;
        }
        catch(Exception)
        {
            width = 0;
            height = 0;

            return Array.Empty<uint>();
        }
    }

    static GraphicsPath Rounded(RectangleF box, float radius)
    {
        float d = radius * 2f;
        GraphicsPath path = new GraphicsPath();
        path.AddArc(box.X, box.Y, d, d, 180f, 90f);
        path.AddArc(box.Right - d, box.Y, d, d, 270f, 90f);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0f, 90f);
        path.AddArc(box.X, box.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();

        return path;
    }
}
