using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Blood2HD
{
    /// <summary>
    /// The title banner of launcher and setup: rusty stone, the game's title, a tag line and the patch icon.
    /// All three pictures are the patch's own (res/), drawn at twice the size for high DPI.
    /// </summary>
    static class Banner
    {
        public static void Paint(Graphics g, Rectangle r, string tag)
        {
            g.Clear(Theme.Shade);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // the stone fills the height and is cut on the left: its sigil sits at the right edge
            var bg = Theme.Res("banner_bg.png");
            if (bg != null)
            {
                float k = (float)r.Height / bg.Height;
                float w = bg.Width * k;
                g.DrawImage(bg, r.Right - w, r.Top, w, r.Height);
            }

            // the title block is laid out for a 128-unit banner and shrinks with smaller ones
            float u = r.Height / (float)Theme.S(128);
            Func<float, int> s = v => (int)Math.Round(Theme.S(v) * u);
            int bottom = r.Top + s(12);
            var title = Theme.Res("title.png");
            if (title != null)
            {
                // drawn at 2x: 440 x 92 layout units
                var dst = new Rectangle(r.Left + s(16), r.Top + s(8), s(440), s(92));
                g.DrawImage(title, dst);
                bottom = dst.Bottom;
            }
            using (var f = new Font("Tahoma", Theme.Pt(8.25f) * Math.Max(u, 0.85f), FontStyle.Bold))
                TextRenderer.DrawText(g, tag, f, new Point(r.Left + s(24), bottom + s(2)), Theme.TextDim, TextFormatFlags.NoPrefix);

            var icon = Theme.Res("icon.png");
            if (icon != null)
            {
                int size = r.Height - s(24);
                g.DrawImage(icon, r.Right - size - s(22), r.Top + (r.Height - size) / 2, size, size);
            }
            Theme.Etch(g, r.Left, r.Bottom - 2, r.Right, r.Bottom - 2);
        }
    }
}
