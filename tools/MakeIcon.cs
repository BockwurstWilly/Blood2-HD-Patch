using System;
using System.Drawing.Imaging;
using System.IO;

namespace Blood2HD
{
    /// <summary>
    /// Build helper: MakeIcon.exe &lt;out.ico&gt; writes the EXEs' drawn icon (GameArt.DrawnIcon, no game artwork).
    /// With &lt;gameDir&gt; &lt;previewDir&gt; it also writes what the launcher and setup take from that game (lettering,
    /// HD icon) for a look - into a folder outside the repository.
    /// </summary>
    static class MakeIcon
    {
        static int Main(string[] args)
        {
            if (args.Length < 1) return 2;
            GameArt.WriteIco(args[0], GameArt.DrawnIcon);
            if (args.Length >= 3)
            {
                Directory.CreateDirectory(args[2]);
                using (var logo = GameArt.Logo(args[1]))
                {
                    if (logo == null) { Console.WriteLine("no lettering"); return 1; }
                    logo.Save(Path.Combine(args[2], "logo.png"), ImageFormat.Png);
                }
                if (!GameArt.CreateIcon(args[1], Path.Combine(args[2], GameArt.IconFile))) { Console.WriteLine("no launcher art"); return 1; }
                using (var art = GameArt.ExeBitmap(GameArt.OriginalLauncher(args[1]), "GAME2"))
                using (var f = GameArt.Face(art, 256)) f.Save(Path.Combine(args[2], "icon256.png"), ImageFormat.Png);
                using (var d = GameArt.DrawnIcon(256)) d.Save(Path.Combine(args[2], "drawn256.png"), ImageFormat.Png);
            }
            return 0;
        }
    }
}
