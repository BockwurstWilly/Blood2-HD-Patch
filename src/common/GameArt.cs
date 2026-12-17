using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Blood2HD
{
    /// <summary>
    /// Original artwork, read at run / install time from the player's own game - none of it is part of this project:
    /// the "blood II / THE CHOSEN" lettering from the start picture (BLOOD2.REZ: INTERFACE\MAINMENUS\SPLASH.PCX,
    /// 640 × 480) and Caleb's face from the 1998 launcher (BLOOD2.EXE, bitmap GAME2, 320 × 240) for the HD icon.
    /// </summary>
    static class GameArt
    {
        public const string IconFile = "blood2-hd.ico";

        // ------------------------------------------------------------------ lettering

        // the lettering in SPLASH.PCX (640 × 480): "blood II" small on top, "THE CHOSEN" below
        static readonly Rectangle LogoRect = new Rectangle(8, 22, 606, 208);

        /// <summary>The game's lettering with the background keyed out (alpha), or null when the picture is missing.</summary>
        public static Bitmap Logo(string gameDir)
        {
            try
            {
                using (var splash = ReadRezPcx(Path.Combine(gameDir, "BLOOD2.REZ"), "INTERFACE", "MAINMENUS", "SPLASH"))
                {
                    if (splash == null || splash.Width != 640 || splash.Height != 480) return null;
                    return KeyLogo(splash);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        // below the lettering SPLASH.PCX shows a heap of skulls and bones: the pale background behind the blades
        static readonly Rectangle BackdropRect = new Rectangle(0, 236, 640, 180);   // above the publisher logos at the bottom

        /// <summary>The skulls of the start picture for the pale blade background, or null when the picture is missing.</summary>
        public static Bitmap Backdrop(string gameDir)
        {
            try
            {
                using (var splash = ReadRezPcx(Path.Combine(gameDir, "BLOOD2.REZ"), "INTERFACE", "MAINMENUS", "SPLASH"))
                {
                    if (splash == null || splash.Width != 640 || splash.Height != 480) return null;
                    return splash.Clone(BackdropRect, PixelFormat.Format32bppArgb);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The background scaled to cover w × h pixels, nearly without colour, brightened (the picture is dark) and faint,
        /// drawn over the blade colour. Premultiplied 32 bpp at 96 dpi: draws fastest, and always with explicit rectangles.
        /// </summary>
        public static Bitmap PaleBackdrop(Image art, int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96, 96);
            using (var g = Graphics.FromImage(bmp))
            using (var ia = new ImageAttributes())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                // 85 % grey, 15 % of the original colour, 1.7 x brighter, 16 % opacity
                const float k = 0.15f, gain = 1.7f, a = 0.16f;
                float r = 0.299f * (1 - k) * gain, gg = 0.587f * (1 - k) * gain, b = 0.114f * (1 - k) * gain, kk = k * gain;
                ia.SetColorMatrix(new ColorMatrix(new[]
                {
                    new[] { r + kk, r, r, 0f, 0f },
                    new[] { gg, gg + kk, gg, 0f, 0f },
                    new[] { b, b, b + kk, 0f, 0f },
                    new[] { 0f, 0f, 0f, a, 0f },
                    new[] { 0f, 0f, 0f, 0f, 1f },
                }));
                ia.SetWrapMode(WrapMode.TileFlipXY);
                float sc = Math.Max(w / (float)art.Width, h / (float)art.Height);
                float sw = w / sc, sh = h / sc;
                g.DrawImage(art, new Rectangle(0, 0, w, h), (art.Width - sw) / 2, (art.Height - sh) / 2, sw, sh, GraphicsUnit.Pixel, ia);
            }
            return bmp;
        }

        static float Smooth(float x, float a, float b)
        {
            float t = Math.Min(1f, Math.Max(0f, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>The glowing orange letters stay, the dark skulls behind them go (alpha from warmth and brightness).</summary>
        static Bitmap KeyLogo(Bitmap splash)
        {
            var r0 = LogoRect;
            var bmp = new Bitmap(r0.Width, r0.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.DrawImage(splash, new Rectangle(0, 0, r0.Width, r0.Height), r0, GraphicsUnit.Pixel);
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var px = new byte[data.Stride * bmp.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        int i = y * data.Stride + x * 4;
                        float b = px[i], gg = px[i + 1], r = px[i + 2];
                        float warm = r - b, lum = 0.3f * r + 0.59f * gg + 0.11f * b;
                        float a = Math.Max(Smooth(r, 95, 170) * Smooth(warm, 22, 60), Smooth(lum, 120, 190));
                        // the small "blood II" on top is a darker red; beside it the picture shows only skulls
                        if (y < 52) a = x > 200 && x < 420 ? Math.Max(a, Smooth(r, 60, 120) * Smooth(warm, 15, 45)) : 0;
                        px[i + 3] = (byte)Math.Round(255 * a);
                    }
                Marshal.Copy(px, 0, data.Scan0, px.Length);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        // ------------------------------------------------------------------ LithTech REZ archive

        /// <summary>
        /// Reads one PCX picture from a REZ archive (LithTech 1, "RezMgr Version 1"): header of 127 text bytes, then
        /// the root directory's position and size; entries are directories (type 1) or resources (name + 4-char type).
        /// </summary>
        public static Bitmap ReadRezPcx(string rez, params string[] path)
        {
            if (!File.Exists(rez)) return null;
            using (var f = new FileStream(rez, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var r = new BinaryReader(f))
            {
                f.Position = 127;
                r.ReadUInt32();                     // format version
                uint pos = r.ReadUInt32(), size = r.ReadUInt32();
                for (int level = 0; level < path.Length; level++)
                {
                    bool last = level == path.Length - 1;
                    if (size > 16 * 1024 * 1024 || pos + size > f.Length) return null;
                    f.Position = pos;
                    var dir = r.ReadBytes((int)size);
                    bool found = false;
                    int o = 0;
                    while (o + 4 <= dir.Length && !found)
                    {
                        uint type = BitConverter.ToUInt32(dir, o); o += 4;
                        uint p = BitConverter.ToUInt32(dir, o), s = BitConverter.ToUInt32(dir, o + 4);
                        string name;
                        if (type == 1)
                        {
                            o += 12;
                            name = CString(dir, ref o);
                            if (!last && name.Equals(path[level], StringComparison.OrdinalIgnoreCase)) { pos = p; size = s; found = true; }
                        }
                        else
                        {
                            o += 16;
                            var ext = new StringBuilder();
                            for (int k = 3; k >= 0; k--) if (dir[o + k] != 0) ext.Append((char)dir[o + k]);
                            o += 4;
                            uint keys = BitConverter.ToUInt32(dir, o); o += 4;
                            name = CString(dir, ref o);
                            CString(dir, ref o);    // comment
                            o += 4 * (int)keys;
                            if (last && name.Equals(path[level], StringComparison.OrdinalIgnoreCase) &&
                                ext.ToString().Trim().Equals("PCX", StringComparison.OrdinalIgnoreCase))
                            {
                                if (s > 8 * 1024 * 1024 || p + s > f.Length) return null;
                                f.Position = p;
                                return DecodePcx(r.ReadBytes((int)s));
                            }
                        }
                    }
                    if (!found) return null;
                }
            }
            return null;
        }

        static string CString(byte[] b, ref int o)
        {
            int e = Array.IndexOf(b, (byte)0, o);
            if (e < 0) e = b.Length;
            var s = Encoding.GetEncoding(1252).GetString(b, o, e - o);
            o = e + 1;
            return s;
        }

        /// <summary>PCX, 8 bit: one plane with a 256-colour palette at the end, or three planes (RGB).</summary>
        public static Bitmap DecodePcx(byte[] d)
        {
            if (d.Length < 128 || d[0] != 10 || d[3] != 8) return null;
            int w = BitConverter.ToUInt16(d, 8) - BitConverter.ToUInt16(d, 4) + 1;
            int h = BitConverter.ToUInt16(d, 10) - BitConverter.ToUInt16(d, 6) + 1;
            int planes = d[65], bpl = BitConverter.ToUInt16(d, 66);
            if (w <= 0 || h <= 0 || w > 4096 || h > 4096 || (planes != 1 && planes != 3) || bpl < w) return null;
            var raw = new byte[bpl * planes * h];
            int i = 128, n = 0;
            while (n < raw.Length && i < d.Length)
            {
                int c = d[i++];
                if (c >= 0xC0)
                {
                    int run = c & 0x3F;
                    byte v = i < d.Length ? d[i++] : (byte)0;
                    while (run-- > 0 && n < raw.Length) raw[n++] = v;
                }
                else raw[n++] = (byte)c;
            }
            if (planes == 1 && (d.Length < 769 || d[d.Length - 769] != 12)) return null;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[w * 4];
                int pal = d.Length - 768;
                for (int y = 0; y < h; y++)
                {
                    int line = y * bpl * planes;
                    for (int x = 0; x < w; x++)
                    {
                        byte r, g, b;
                        if (planes == 3) { r = raw[line + x]; g = raw[line + bpl + x]; b = raw[line + 2 * bpl + x]; }
                        else { int k = pal + raw[line + x] * 3; r = d[k]; g = d[k + 1]; b = d[k + 2]; }
                        row[x * 4] = b; row[x * 4 + 1] = g; row[x * 4 + 2] = r; row[x * 4 + 3] = 255;
                    }
                    Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
                }
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        // ------------------------------------------------------------------ the 1998 launcher's pictures

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindResource(IntPtr h, string name, IntPtr type);
        [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr h, IntPtr res);
        [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr data);
        [DllImport("kernel32.dll")] static extern uint SizeofResource(IntPtr h, IntPtr res);

        /// <summary>A bitmap resource (RT_BITMAP) of an EXE, read as data (the file is never run), or null.</summary>
        public static Bitmap ExeBitmap(string exe, string name)
        {
            if (!File.Exists(exe)) return null;
            const uint AsDatafile = 0x2, AsImageResource = 0x20;
            var h = LoadLibraryEx(exe, IntPtr.Zero, AsDatafile | AsImageResource);
            if (h == IntPtr.Zero) h = LoadLibraryEx(exe, IntPtr.Zero, AsDatafile);
            if (h == IntPtr.Zero) return null;
            try
            {
                var res = FindResource(h, name, new IntPtr(2));
                if (res == IntPtr.Zero) return null;
                int size = (int)SizeofResource(h, res);
                var ptr = LockResource(LoadResource(h, res));
                if (ptr == IntPtr.Zero || size < 40) return null;
                var dib = new byte[size];
                Marshal.Copy(ptr, dib, 0, size);
                // a DIB without the file header: add it (offset = header + colour table)
                int hdr = BitConverter.ToInt32(dib, 0), bpp = BitConverter.ToUInt16(dib, 14), used = BitConverter.ToInt32(dib, 32);
                int colours = bpp <= 8 ? (used == 0 ? 1 << bpp : used) : 0;
                using (var ms = new MemoryStream())
                using (var w = new BinaryWriter(ms))
                {
                    w.Write((byte)'B'); w.Write((byte)'M'); w.Write(14 + size); w.Write(0); w.Write(14 + hdr + colours * 4);
                    w.Write(dib);
                    ms.Position = 0;
                    using (var b = new Bitmap(ms)) return new Bitmap(b);   // copy: the stream closes
                }
            }
            catch (Exception)
            {
                return null;
            }
            finally { FreeLibrary(h); }
        }

        /// <summary>The 1998 launcher: in the backup once the patch is installed, else still in the game folder.</summary>
        public static string OriginalLauncher(string gameDir)
        {
            var b = Path.Combine(gameDir, Game.BackupDir, Game.LauncherExe);
            return File.Exists(b) ? b : Path.Combine(gameDir, Game.LauncherExe);
        }

        // ------------------------------------------------------------------ HD icon

        static readonly int[] IconSizes = { 16, 24, 32, 48, 64, 96, 128, 256 };
        // Caleb's face in GAME2 (320 × 240), above the lettering
        static readonly Rectangle FaceRect = new Rectangle(86, 2, 148, 148);

        /// <summary>Writes _HDPatch\blood2-hd.ico from Caleb in the player's 1998 launcher. False if it is missing.</summary>
        public static bool CreateIcon(string gameDir, string icoPath)
        {
            using (var art = ExeBitmap(OriginalLauncher(gameDir), "GAME2"))
            {
                if (art == null || art.Width != 320 || art.Height != 240) return false;
                var frames = new Bitmap[IconSizes.Length];
                try
                {
                    for (int i = 0; i < IconSizes.Length; i++) frames[i] = Face(art, IconSizes[i]);
                    Directory.CreateDirectory(Path.GetDirectoryName(icoPath));
                    WriteIco(icoPath, frames);
                }
                finally
                {
                    foreach (var f in frames) if (f != null) f.Dispose();
                }
            }
            return true;
        }

        /// <summary>The face, square; from 48 px a small "HD" in the corner (drawn).</summary>
        public static Bitmap Face(Bitmap art, int n)
        {
            var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(art, new Rectangle(0, 0, n, n), FaceRect.X, FaceRect.Y, FaceRect.Width, FaceRect.Height, GraphicsUnit.Pixel, ia);
                }
                if (n >= 48) DrawHd(g, n);
            }
            return bmp;
        }

        static void DrawHd(Graphics g, int n)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            FontFamily fam;
            try { fam = new FontFamily("Palatino Linotype"); }
            catch (ArgumentException) { fam = new FontFamily(System.Drawing.Text.GenericFontFamilies.Serif); }
            using (fam)
            using (var p = new GraphicsPath())
            using (var fmt = StringFormat.GenericTypographic)
            {
                p.AddString("HD", fam, (int)FontStyle.Bold, n * 0.22f, new PointF(0, 0), fmt);
                var b = p.GetBounds();
                using (var m = new Matrix(1, 0, 0, 1, n * 0.94f - b.Right, n * 0.93f - b.Bottom)) p.Transform(m);
                using (var pen = new Pen(Color.FromArgb(220, 0, 0, 0), Math.Max(1.5f, n * 0.03f)) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, p);
                using (var br = new SolidBrush(Color.FromArgb(240, 222, 186))) g.FillPath(br, p);
            }
        }

        /// <summary>
        /// The EXEs' own icon, drawn here (no game artwork): a glowing ember ring on black like the eye of the game's
        /// menu, "HD" in bone white. build.ps1 writes it with tools\MakeIcon.cs.
        /// </summary>
        public static Bitmap DrawnIcon(int n)
        {
            var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float r = n * 0.16f;
                using (var plate = BladeRound(new RectangleF(n * 0.02f, n * 0.02f, n * 0.96f, n * 0.96f), r))
                {
                    using (var bg = new SolidBrush(Color.FromArgb(14, 9, 7))) g.FillPath(bg, plate);
                    using (var pg = new PathGradientBrush(plate))
                    {
                        pg.CenterPoint = new PointF(n * 0.5f, n * 0.5f);
                        pg.CenterColor = Color.FromArgb(150, 120, 40, 8);
                        pg.SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) };
                        g.FillPath(pg, plate);
                    }
                    using (var edge = new Pen(Color.FromArgb(120, 196, 120, 70), Math.Max(1f, n * 0.012f))) g.DrawPath(edge, plate);
                }
                // ember ring
                float cx = n * 0.5f, cy = n * 0.5f, rr = n * 0.31f;
                for (int i = 6; i >= 1; i--)
                    using (var glow = new Pen(Color.FromArgb(28, 255, 120, 30), n * 0.02f * i))
                        g.DrawEllipse(glow, cx - rr, cy - rr, rr * 2, rr * 2);
                using (var ring = new Pen(Color.FromArgb(255, 238, 150, 70), Math.Max(1.2f, n * 0.035f)))
                    g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2, rr * 2);
                using (var core = new Pen(Color.FromArgb(255, 255, 236, 200), Math.Max(0.6f, n * 0.012f)))
                    g.DrawEllipse(core, cx - rr, cy - rr, rr * 2, rr * 2);
                if (n >= 24)
                {
                    FontFamily fam;
                    try { fam = new FontFamily("Palatino Linotype"); }
                    catch (ArgumentException) { fam = new FontFamily(System.Drawing.Text.GenericFontFamilies.Serif); }
                    using (fam)
                    using (var p = new GraphicsPath())
                    using (var fmt = StringFormat.GenericTypographic)
                    {
                        p.AddString("HD", fam, (int)FontStyle.Bold, n * 0.30f, new PointF(0, 0), fmt);
                        var b = p.GetBounds();
                        using (var m = new Matrix(1, 0, 0, 1, cx - b.X - b.Width / 2, cy - b.Y - b.Height / 2)) p.Transform(m);
                        using (var br = new SolidBrush(Color.FromArgb(240, 222, 186))) g.FillPath(br, p);
                    }
                }
            }
            return bmp;
        }

        static GraphicsPath BladeRound(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ------------------------------------------------------------------ ICO writer

        /// <summary>ICO with 32-bit BMP entries, 256 px as PNG (as Windows expects).</summary>
        public static void WriteIco(string path, Bitmap[] imgs)
        {
            var blobs = new byte[imgs.Length][];
            for (int i = 0; i < imgs.Length; i++)
                blobs[i] = imgs[i].Width >= 256 ? Png(imgs[i]) : Dib(imgs[i]);
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, Encoding.ASCII, true))
                {
                    w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)imgs.Length);
                    int off = 6 + 16 * imgs.Length;
                    for (int i = 0; i < imgs.Length; i++)
                    {
                        int s = imgs[i].Width;
                        w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                        w.Write((byte)0); w.Write((byte)0);
                        w.Write((ushort)1); w.Write((ushort)32);
                        w.Write(blobs[i].Length); w.Write(off);
                        off += blobs[i].Length;
                    }
                    foreach (var b in blobs) w.Write(b);
                }
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        static byte[] Png(Bitmap b) { using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); } }

        static byte[] Dib(Bitmap b)
        {
            int s = b.Width;
            int maskRow = ((s + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(40); w.Write(s); w.Write(s * 2); w.Write((ushort)1); w.Write((ushort)32);
                w.Write(0); w.Write(s * s * 4 + maskRow * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = s - 1; y >= 0; y--)
                    for (int x = 0; x < s; x++)
                    {
                        var c = b.GetPixel(x, y);
                        w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
                    }
                for (int y = s - 1; y >= 0; y--)
                {
                    var row = new byte[maskRow];
                    for (int x = 0; x < s; x++)
                        if (b.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                    w.Write(row);
                }
                return ms.ToArray();
            }
        }

        public static void WriteIco(string path, Func<int, Bitmap> draw)
        {
            var frames = new Bitmap[IconSizes.Length];
            try
            {
                for (int i = 0; i < IconSizes.Length; i++) frames[i] = draw(IconSizes[i]);
                WriteIco(path, frames);
            }
            finally
            {
                foreach (var f in frames) if (f != null) f.Dispose();
            }
        }
    }
}
