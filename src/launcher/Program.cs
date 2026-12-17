using System;
using System.Globalization;
using System.Windows.Forms;

namespace Blood2HD
{
    /// <summary>
    /// BLOOD2.EXE (the HD launcher) [/dir=&lt;game&gt;] [/play] [/snapshot=&lt;folder&gt; [/scale=2]] [/lang=de|en] [/sounds=&lt;folder&gt;] [/update] [/bench=&lt;file&gt;]
    /// Test switches: /keys=modern|original, /launch[=&lt;logfile&gt;], /cmdline=&lt;file&gt;.
    /// </summary>
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // without this Windows renders at 96 dpi and stretches the bitmap (blurry at 150 / 200 %)
            BladeDpi.Enable();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string explicitDir = null;
            foreach (var a in args)
                if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))     // tests: a copy of the game
                    explicitDir = a.Substring(5).Trim('"');
            var dir = Game.FindInstallDir(explicitDir);
            if (dir == null)
            {
                MessageBox.Show(T.Get("err_nogame"), "Blood II - HD Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            T.LoadLanguage(dir);
            foreach (var a in args)
                if (a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase))     // tests / screenshots
                    T.SetLanguage(a.Substring(6));
            foreach (var a in args)
            {
                // /sounds=<folder>: write the synthesized menu sounds as WAV files (to listen to them)
                if (a.StartsWith("/sounds=", StringComparison.OrdinalIgnoreCase))
                {
                    MenuSounds.Export(a.Substring(8).Trim('"'));
                    return 0;
                }
                if (string.Equals(a, "/update", StringComparison.OrdinalIgnoreCase))
                    return LauncherForm.UpdateSilently(dir);
                // /keys=modern|original: apply a key layout to autoexec.cfg without opening the window (tests)
                if (a.StartsWith("/keys=", StringComparison.OrdinalIgnoreCase))
                {
                    var cfg = AutoExec.Load(dir);
                    if (!cfg.Exists)
                        return 2;
                    cfg.Apply(a.Substring(6).Equals("modern", StringComparison.OrdinalIgnoreCase) ? AutoExec.ModernLayout() : AutoExec.OriginalLayout());
                    cfg.Save();
                    return 0;
                }
                // /launch[=<logfile>]: start the game the way the Play button does, without the window (tests)
                if (a.StartsWith("/launch", StringComparison.OrdinalIgnoreCase))
                {
                    string fovLog;
                    var ps = PatchSettings.Load(dir);
                    ps.Save();
                    var game = GameStart.Run(dir, ps, out fovLog);
                    if (a.Length > 8)
                        System.IO.File.WriteAllText(a.Substring(8).Trim('"'), game.Id + Environment.NewLine + fovLog);
                    return 0;
                }
                // /cmdline=<file>: write the game's command line to a file (tests)
                if (a.StartsWith("/cmdline=", StringComparison.OrdinalIgnoreCase))
                {
                    System.IO.File.WriteAllText(a.Substring(9).Trim('"'), PatchSettings.Load(dir).CommandLine());
                    return 0;
                }
            }

            var form = new LauncherForm(dir);
            foreach (var a in args)
            {
                if (string.Equals(a, "/play", StringComparison.OrdinalIgnoreCase))
                {
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(form.PlayNow));
                }
                float sc;
                if (a.StartsWith("/scale=", StringComparison.OrdinalIgnoreCase) &&
                    float.TryParse(a.Substring(7), NumberStyles.Float, CultureInfo.InvariantCulture, out sc))
                    form.SnapshotScale = Math.Max(0.5f, Math.Min(4f, sc));
                // /bench=<file>: time per frame while the blades slide (100 % and 200 %), written to the file
                if (a.StartsWith("/bench=", StringComparison.OrdinalIgnoreCase))
                {
                    var file = a.Substring(7).Trim('"');
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(() =>
                    {
                        float big = form.SnapshotScale > 1 ? form.SnapshotScale : 2f;
                        System.IO.File.WriteAllText(file, form.Bench(1f, false) + Environment.NewLine + form.Bench(1f, true) + Environment.NewLine
                            + form.Bench(big, false) + Environment.NewLine + form.Bench(big, true) + Environment.NewLine);
                        form.Close();
                    }));
                }
                // /snapshot=<folder>: render every page invisibly to PNG files (documentation, tests)
                if (a.StartsWith("/snapshot=", StringComparison.OrdinalIgnoreCase))
                {
                    var folder = a.Substring(10).Trim('"');
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(() => form.Snapshot(folder)));
                }
            }
            Application.Run(form);
            return 0;
        }
    }
}
