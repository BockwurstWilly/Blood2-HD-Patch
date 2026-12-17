using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace Blood2HD
{
    /// <summary>Fonts shared by launcher and setup (the "blades" look draws everything itself, see src\ui).</summary>
    static class Theme
    {
        public const string Credits = "Made by BockwurstWilly using generative AI";

        // Cached: fonts are used while painting, a new Font per call would leak GDI handles until the finalizer
        // runs. Never dispose a font returned from here.
        static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

        static Font Cached(string family, float size, FontStyle style)
        {
            var key = family + "|" + size.ToString(CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (cache)
            {
                Font f;
                if (!cache.TryGetValue(key, out f))
                    cache[key] = f = new Font(family, size, style, GraphicsUnit.Point);
                return f;
            }
        }

        public static Font Display(float size, FontStyle style = FontStyle.Bold) { return Cached("Segoe UI", size, style); }
        public static Font Mono(float size, FontStyle style = FontStyle.Regular) { return Cached("Consolas", size, style); }

        /// <summary>A picture embedded as res/&lt;name&gt; (the BockwurstWilly Labs logo), or null.</summary>
        public static Image Res(string name)
        {
            try
            {
                var s = typeof(Theme).Assembly.GetManifestResourceStream("res/" + name);
                return s == null ? null : Image.FromStream(s);
            }
            catch (System.Exception)
            {
                return null;
            }
        }
    }
}
