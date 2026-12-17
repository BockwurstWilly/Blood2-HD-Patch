using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Blood2HD
{
    /// <summary>One settings line. Values live in PatchSettings / autoexec.cfg, so the Start page and the detail pages share them.</summary>
    sealed class Row
    {
        public string Label;
        public RowKind Kind;
        public Func<string> Value;
        public Func<bool> IsOn;
        public Action<int> Change;
        public Action Activate;
        public Func<bool> Enabled;             // null = always; locked rows are drawn without arrows and ignore input
        public bool Locked { get { return Enabled != null && !Enabled(); } }
    }

    sealed class Page
    {
        public string Title, Name;
        public Color C0, C1, C2;               // blade colour: centre, middle, rim
        public readonly List<Row> Rows = new List<Row>();
        public string Side;                    // "start" | "info" | null
        public Func<string> Note;              // small text above the footer
        public Func<Color> NoteColor;
        public int Scroll;
    }

    /// <summary>
    /// HD launcher in the "blades" style: every page is a curved blade, the others are stacked as silver strips with a
    /// tab at the window edges, LB/RB slide them. Everything is drawn here (no child controls). Colours: the near-black
    /// and ember of the game's own menu, one shade per page; the header shows the game's lettering, cut out of the
    /// player's BLOOD2.REZ at start.
    /// </summary>
    sealed class LauncherForm : Form
    {
        // Layout (unscaled, 16:9)
        const int W = 1024, H = 576, S = 36, C = 11, TB = 11, TabTop = 80, TabBot = 400;
        const int HeadH = 72, FootH = 74, RowsTop = 92, RowH = 40, RowGap = 6, SideGap = 20, SideRows = 420;
        readonly BladeCanvas canvas = new BladeCanvas
        {
            W = W, H = H, S = S, C = C, TB = TB, TabTop = TabTop, TabBot = TabBot, HeadH = HeadH, FootH = FootH,
            Logo2a = "HD EDITION  ·  ", Logo2b = "v" + Version.Text,
        };

        readonly string dir;
        readonly PatchSettings s;
        readonly GameCheck check;
        readonly AutoExec cfg;
        readonly Pads pads = new Pads();
        readonly MenuSounds sounds = new MenuSounds();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        readonly List<Page> pages = new List<Page>();
        readonly string uninstSetup;
        readonly string startLanguage;
        string language;
        readonly int startSens;
        int sens;
        Image labsLogo;
        Bitmap backdrop, backdropPrepared;     // the skulls from the player's game, and their pale copy at the current size
        float scale = 1f;          // window DPI / 96
        float renderScale = 1f;    // scale of the surface currently drawn on (window or /snapshot bitmap)

        int cur, focus;
        float[] edgeX;                         // animated left-edge x of the active / right-hand blades
        PadKind activePadKind = PadKind.None;
        bool snapshotMode;
        string statusMessage;
        DateTime statusUntil = DateTime.MinValue;
        ushort prevButtons;
        int prevAxisY, prevAxisX;
        DateTime nextRepeat = DateTime.MinValue;
        GameAction capture;                    // key binding waiting for a key

        UpdateInfo pendingUpdate;
        string updateText;
        bool updateBusy, updateChecked;

        sealed class Hit { public RectangleF R; public Action OnClick; public Action<MouseEventArgs> OnPoint; public string Tip; public bool Hand = true; }
        readonly List<Hit> hits = new List<Hit>();
        string shownTip;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        // mouse speed: the axis scale of autoexec.cfg, shown as 1..60 (x 0.0002)
        const double SensStep = 0.0002;

        public LauncherForm(string dir)
        {
            this.dir = dir;
            check = Game.Check(dir);
            s = PatchSettings.Load(dir);
            cfg = AutoExec.Load(dir);
            sounds.Enabled = s.Sounds;
            startLanguage = language = T.Language;
            startSens = sens = cfg.Exists ? Math.Max(1, Math.Min(60, (int)Math.Round(cfg.MouseScale / SensStep))) : 10;
            uninstSetup = Path.Combine(dir, Game.PatchDir, Game.SetupExe);
            updateText = s.UpdateCheck ? T.Get("i_upd_checking") : T.Get("btn_check_upd");

            Text = T.Get("title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = BladeCanvas.BgSilver;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            scale = BladeDpi.WindowDpi(this) / 96f;
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));

            var appIcon = BladeDpi.AppIcon(Path.Combine(dir, Game.PatchDir, GameArt.IconFile));
            if (appIcon != null) Icon = appIcon;
            labsLogo = Theme.Res("bockwurstwilly.png");
            canvas.LogoImage = GameArt.Logo(dir);
            backdrop = GameArt.Backdrop(dir);

            BuildPages();
            edgeX = new float[pages.Count];
            for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i);

            padTimer.Tick += OnPadTick;
            padTimer.Start();
            animTimer.Tick += OnAnimTick;
            Shown += (o, e) => MaybeAutoCheckUpdate();
        }

        // ------------------------------------------------------------------ DPI

        /// <summary>The handle already exists (DPI query in the constructor): centre again at the final size.</summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterToScreen();
        }

        protected override void WndProc(ref Message m)
        {
            float sc = BladeDpi.HandleDpiChanged(this, ref m);
            if (sc > 0)
            {
                scale = sc;
                ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
                Invalidate();
                return;
            }
            base.WndProc(ref m);
        }

        // ------------------------------------------------------------------ pages

        Row Toggle(string key, Func<bool> get, Action<bool> set)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Toggle, IsOn = get,
                Value = () => get() ? T.Get("on") : T.Get("off"),
                Change = d => set(!get()),
            };
        }

        Row Choice(string key, Func<string[]> items, Func<int> get, Action<int> set)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Choice,
                Value = () => { var it = items(); return it[Math.Max(0, Math.Min(it.Length - 1, get()))]; },
                Change = d => { int n = items().Length; set(((get() + d) % n + n) % n); },
            };
        }

        Row Choice(string key, string[] items, Func<int> get, Action<int> set)
        {
            return Choice(key, () => items, get, set);
        }

        Row Number(string key, int min, int max, int step, Func<int> get, Action<int> set, Func<int, string> fmt)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Number,
                Value = () => fmt(get()),
                Change = d => set(Math.Max(min, Math.Min(max, get() + d * step))),
            };
        }

        Row Act(string key, Func<string> value, Action act)
        {
            return new Row { Label = T.Get(key), Kind = RowKind.Action, Value = value, Activate = act };
        }

        Row Info(string key, Func<string> value)
        {
            return new Row { Label = T.Get(key), Kind = RowKind.Info, Value = value };
        }

        Page NewPage(string key, string name, int c0, int c1, int c2)
        {
            var p = new Page { Title = T.Get(key), Name = name, C0 = BladeCanvas.Rgb(c0), C1 = BladeCanvas.Rgb(c1), C2 = BladeCanvas.Rgb(c2) };
            pages.Add(p);
            return p;
        }

        // value lists in the order of the settings' ids
        static readonly string[] Modes = { "fullscreen", "windowed" };
        static readonly int[] MsaaValues = { 0, 2, 4, 8 };
        static readonly int[] AnisoValues = { 0, 4, 8, 16 };
        static readonly string[] SoundIds = { "eax", "ds3d", "miles2d", "none" };
        static readonly string[] HrtfIds = { "auto", "true", "false" };
        static readonly string[] Languages = { "auto", "de", "en" };

        static int IndexOf<TV>(TV[] list, TV v) { return Math.Max(0, Array.IndexOf(list, v)); }

        string[] ResolutionItems()
        {
            var list = PatchSettings.GameResolutions(s.Widescreen);
            string recommended = s.Widescreen && list.Length > 0 ? list[0] : "640x480";
            return list.Select(r =>
            {
                var wh = PatchSettings.ParseResolution(r);
                var text = T.Get(s.Widescreen ? "gfx_res_wide" : "gfx_res_43", wh[0], wh[1]);
                return r == recommended ? T.Get("gfx_res_rec", text) : text;
            }).ToArray();
        }

        Row WideRow()
        {
            if (!PatchSettings.WidescreenPossible())
                return Info("gfx_wide_row", () => T.Get("gfx_wide_na"));
            return Toggle("gfx_wide_row", () => s.Widescreen, v => { s.Widescreen = v; s.Normalize(); });
        }

        Row SoundRow()
        {
            return Choice("au_3d", new[] { T.Get("au_eax"), T.Get("au_ds3d"), T.Get("au_miles2d"), T.Get("au_none") },
                () => IndexOf(SoundIds, s.Sound), v => s.Sound = SoundIds[v]);
        }

        Row NightmaresRow()
        {
            if (!check.Nightmares) return Info("ga_nightmares", () => T.Get("off"));
            return Toggle("ga_nightmares", () => s.Nightmares, v => s.Nightmares = v);
        }

        /// <summary>Modern (WASD) / Original (1998) / Custom: which template the bindings match; changing it applies one.</summary>
        Row LayoutRow(string key = "keys_layout")
        {
            var names = new[] { T.Get("keys_modern"), T.Get("keys_original"), T.Get("keys_custom") };
            if (!cfg.Exists) return Info(key, () => T.Get("mo_sens_na"));
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Choice,
                Value = () => names[CurrentLayout()],
                Change = d =>
                {
                    int next = CurrentLayout() == 0 ? 1 : 0;
                    cfg.Apply(next == 0 ? AutoExec.ModernLayout() : AutoExec.OriginalLayout());
                },
            };
        }

        int CurrentLayout()
        {
            Func<Dictionary<string, GameKey>, bool> matches = l => l.All(kv =>
            {
                var k = cfg.Get(AutoExec.Action(kv.Key));
                return k.HasValue && k.Value.Equals(kv.Value);
            });
            if (matches(AutoExec.ModernLayout())) return 0;
            if (matches(AutoExec.OriginalLayout())) return 1;
            return 2;
        }

        void BuildPages()
        {
            Func<int, string> deg = v => T.Get("gfx_fov_val", v);

            // ember family of the game's menu: one shade per page, Info the calmest
            var start = NewPage("nav_start", "home", 0x7a3410, 0x2e1206, 0x0c0503);
            start.Side = "start";
            start.Rows.Add(WideRow());
            start.Rows.Add(Toggle("mo_wrapper", () => s.InputWrapper, v => s.InputWrapper = v));
            start.Rows.Add(SoundRow());
            start.Rows.Add(LayoutRow("keys_title"));
            start.Rows.Add(NightmaresRow());
            start.Rows.Add(Toggle("ga_logos", () => s.SkipLogos, v => s.SkipLogos = v));

            var gfx = NewPage("nav_gfx", "graphics", 0x74280f, 0x2b0f06, 0x0b0402);
            gfx.Rows.Add(Choice("gfx_mode", new[] { T.Get("gfx_mode_fs"), T.Get("gfx_mode_win") }, () => IndexOf(Modes, s.Mode), v => s.Mode = Modes[v]));
            gfx.Rows.Add(WideRow());
            gfx.Rows.Add(Choice("gfx_gameres", ResolutionItems,
                () => Math.Max(0, Array.IndexOf(PatchSettings.GameResolutions(s.Widescreen), s.GameResolution)),
                v => { s.GameResolution = PatchSettings.GameResolutions(s.Widescreen)[v]; s.Normalize(); }));
            gfx.Rows.Add(new Row
            {
                Label = T.Get("gfx_fov"),
                Kind = RowKind.Number,
                Value = () => !s.Widescreen ? T.Get("gfx_fov_off")
                    : PatchSettings.IsWide(s.GameResolution) ? T.Get("gfx_fov_wide", s.Fov, (int)Math.Round(PatchSettings.VisibleFov(s.Fov, s.GameResolution)))
                    : deg(s.Fov),
                Change = d => s.Fov = Math.Max(PatchSettings.FovMin, Math.Min(PatchSettings.FovMax, s.Fov + d)),
                Enabled = () => s.Widescreen,
            });
            gfx.Rows.Add(Choice("gfx_aa", new[] { T.Get("gfx_off"), "2x MSAA", "4x MSAA", "8x MSAA" }, () => IndexOf(MsaaValues, s.Msaa), v => s.Msaa = MsaaValues[v]));
            gfx.Rows.Add(Choice("gfx_af", new[] { T.Get("gfx_af_app"), T.Get("gfx_af_x", 4), T.Get("gfx_af_x", 8), T.Get("gfx_af_x", 16) },
                () => IndexOf(AnisoValues, s.Anisotropy <= 1 ? 0 : s.Anisotropy), v => s.Anisotropy = AnisoValues[v]));
            gfx.Rows.Add(Toggle("gfx_vsync", () => s.VSync, v => s.VSync = v));
            gfx.Rows.Add(Info("gfx_fps", () => T.Get("gfx_fps_fixed")));
            gfx.Rows.Add(Act("gfx_cpl_row", () => T.Get("gfx_cpl"), OpenVoodooCpl));
            gfx.Note = () => s.Widescreen ? T.Get("gfx_fov_hint") : null;
            gfx.NoteColor = () => Color.FromArgb(200, 255, 255, 255);

            var snd = NewPage("nav_audio", "sound", 0x6a2016, 0x280b07, 0x0b0303);
            snd.Rows.Add(SoundRow());
            snd.Rows.Add(Choice("au_hrtf", new[] { T.Get("au_hrtf_auto"), T.Get("au_hrtf_on"), T.Get("au_hrtf_off") }, () => IndexOf(HrtfIds, s.Hrtf), v => s.Hrtf = HrtfIds[v]));
            var spk = Speakers.Config();
            snd.Rows.Add(Info("au_windows", () => spk == null ? T.Get("spk_unknown") : T.Get(spk)));
            snd.Rows.Add(Act("au_open", () => T.Get("act_open"), () => { try { Process.Start("control.exe", "mmsys.cpl"); } catch (Exception) { } }));
            snd.Note = () => T.Get("au_volume");
            snd.NoteColor = () => Color.FromArgb(200, 255, 255, 255);

            var mouse = NewPage("nav_mouse", "mouse", 0x7a4218, 0x2e1809, 0x0c0603);
            mouse.Rows.Add(Toggle("mo_wrapper", () => s.InputWrapper, v => s.InputWrapper = v));
            if (cfg.Exists)
            {
                mouse.Rows.Add(Number("mo_sens", 1, 60, 1, () => sens, v => sens = v, v => v.ToString(Inv)));
                mouse.Rows.Add(Toggle("mo_invert", () => cfg.InvertMouse, v => cfg.InvertMouse = v));
            }
            else
            {
                mouse.Rows.Add(Info("mo_sens", () => T.Get("mo_sens_na")));
                mouse.Rows.Add(Info("mo_invert", () => T.Get("mo_sens_na")));
            }

            var bind = NewPage("nav_bind", "bindings", 0x66200e, 0x260b05, 0x0a0302);
            bind.Rows.Add(LayoutRow());
            if (cfg.Exists)
                foreach (var a in AutoExec.Actions)
                {
                    var act = a;
                    bind.Rows.Add(new Row
                    {
                        Label = act.Name, Kind = RowKind.Action,
                        Value = () => capture == act ? T.Get("keys_capture") : (cfg.KeyText(act) ?? T.Get("keys_none")),
                        Activate = () => { capture = capture == act ? null : act; },
                    });
                }
            else
            {
                bind.Note = () => T.Get("keys_nofile");
                bind.NoteColor = () => Color.FromArgb(255, 255, 196, 170);
            }

            var game = NewPage("nav_game", "game", 0x621a10, 0x250906, 0x0a0202);
            game.Rows.Add(NightmaresRow());
            game.Rows.Add(Toggle("ga_logos", () => s.SkipLogos, v => s.SkipLogos = v));
            game.Rows.Add(Choice("ga_lang", new[] { T.Get("lang_auto"), "Deutsch", "English" }, () => IndexOf(Languages, language), v => language = Languages[v]));

            var info = NewPage("nav_info", "info", 0x34302e, 0x1c1918, 0x0b0a09);
            info.Side = "info";
            info.Rows.Add(Toggle("i_upd_auto", () => s.UpdateCheck, v => s.UpdateCheck = v));
            info.Rows.Add(Act("i_upd_row", () => updateText, OnUpdateAction));
            info.Rows.Add(Toggle("s_sounds", () => s.Sounds, v => { s.Sounds = v; sounds.Enabled = v; }));
            info.Rows.Add(Act("info_open", () => T.Get("act_open"), () =>
            {
                try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch (Exception) { }
            }));
            info.Rows.Add(Act("info_readme", () => T.Get("act_open"), () =>
            {
                var r = Path.Combine(dir, Game.PatchDir, "README.txt");
                if (File.Exists(r)) try { Process.Start("notepad.exe", "\"" + r + "\""); } catch (Exception) { }
            }));
            if (File.Exists(uninstSetup))
                info.Rows.Add(Act("info_uninstall", () => T.Get("act_remove"), () =>
                {
                    // the uninstaller replaces this launcher with the original: start it, then get out of its way
                    Process.Start(new ProcessStartInfo(uninstSetup, "/uninstall") { WorkingDirectory = dir, UseShellExecute = false });
                    Close();
                }));
            info.Note = () => T.Get("i_patch") + "  ·  " + T.Get("i_license") + "  ·  " + T.Get("i_game", GameState()) + "\n" + T.Get("i_thirdparty");
            info.NoteColor = () => check.Ok ? Color.FromArgb(200, 255, 255, 255) : Color.FromArgb(255, 255, 196, 170);
        }

        string GameState()
        {
            return !check.Ok ? T.Get("info_problems") + " " + string.Join(" | ", check.Problems)
                : check.Version + (check.Tested ? "" : " – " + T.Get("info_untested"));
        }

        // ------------------------------------------------------------------ blade layout

        float TargetEdge(int i)
        {
            int n = pages.Count;
            return i == cur ? cur * S - 3 : i > cur ? W - (n - i) * S : (i + 1) * S;
        }

        // ------------------------------------------------------------------ painting

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            renderScale = scale;
            BladeDpi.Paint(e, this, scale, ref backBuffer, Render);
        }

        Bitmap backBuffer;

        void Render(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new SolidBrush(BladeCanvas.BgSilver)) g.FillRectangle(bg, 0, 0, W, H);

            DrawActive(g);
            for (int i = cur - 1; i >= 0; i--) DrawStrip(g, i, true);
            for (int i = cur + 1; i < pages.Count; i++) DrawStrip(g, i, false);
        }

        void DrawStrip(Graphics g, int i, bool left)
        {
            float edge = left ? (i + 1) * S : edgeX[i];
            int idx = i;
            RectangleF r;
            if (sliding && !snapshotMode && !slideCacheOff) r = DrawStripCached(g, i, left, edge);
            else r = canvas.DrawStrip(g, pages[i].Title, left, edge, i);
            hits.Add(new Hit { R = r, OnClick = () => SelectPage(idx) });
        }

        // While sliding the strips are drawn from prepared pictures too: a strip only shifts sideways with its edge, so one
        // picture of its visible band per strip and side is enough (gradients and rotated text cost several ms at 200 %).
        readonly Dictionary<int, Bitmap> stripCache = new Dictionary<int, Bitmap>();
        float stripScale;

        /// <summary>Quiet time: prepare one missing strip picture (all strips, both sides), so no slide starts with a hitch.</summary>
        void PrepareOneStrip()
        {
            for (int i = 0; i < pages.Count; i++)
                foreach (var left in new[] { true, false })
                    if (!stripCache.ContainsKey(i * 2 + (left ? 1 : 0))) { StripPicture(i, left); return; }
        }

        RectangleF DrawStripCached(Graphics g, int i, bool left, float edge)
        {
            float m = C + TB + 6;
            float e0 = left ? S + m : m;   // the edge inside the picture; the band starts at 0
            var bmp = StripPicture(i, left);
            int pw = bmp.Width, ph = bmp.Height;
            // whole device pixels, so the strip stays sharp while it moves
            float x = (float)Math.Round((edge - e0) * renderScale) / renderScale;
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.DrawImage(bmp, new RectangleF(x, 0, pw / renderScale, H), new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            g.Restore(st);
            return left ? new RectangleF(i * S, 0, S + TB, H) : new RectangleF(edge - TB, 0, S + TB, H);
        }

        Bitmap StripPicture(int i, bool left)
        {
            float m = C + TB + 6, bandW = S + 2 * m;
            float e0 = left ? S + m : m;
            int pw = (int)Math.Ceiling(bandW * renderScale), ph = (int)Math.Round(H * renderScale);
            if (stripScale != renderScale)
            {
                foreach (var b in stripCache.Values) b.Dispose();
                stripCache.Clear();
                stripScale = renderScale;
            }
            int key = i * 2 + (left ? 1 : 0);
            Bitmap bmp;
            if (!stripCache.TryGetValue(key, out bmp))
            {
                // a new bitmap carries the screen DPI: set 96 and always draw it with explicit rectangles
                bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                bmp.SetResolution(96, 96);
                using (var sg = Graphics.FromImage(bmp))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    sg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    sg.ScaleTransform(renderScale, renderScale);
                    canvas.DrawStrip(sg, pages[i].Title, left, e0, i);
                }
                stripCache[key] = bmp;
            }
            return bmp;
        }

        // While a blade slides its content does not change, it only moves: it is drawn once into this bitmap (at its
        // final place, real pixel size) and then just shifted. A full render at 200 % takes far longer than the 15 ms
        // animation step, which made the sliding stutter. After the slide the blade is drawn normally again. The
        // neighbours' pictures are prepared ahead in idle time, so the first frame of a slide has no hitch either.
        bool sliding;
        bool slideCacheOff;   // /bench only: measure the old full render per frame
        readonly Dictionary<int, Bitmap> slideCache = new Dictionary<int, Bitmap>();
        float slideScale;
        DateTime lastChange = DateTime.UtcNow;

        /// <summary>Something on the pages changed (value, focus, status, controller): prepared pictures are outdated.</summary>
        void DropSlideCache()
        {
            lastChange = DateTime.UtcNow;
            foreach (var b in slideCache.Values) b.Dispose();
            slideCache.Clear();
        }

        /// <summary>Draws page i (focus on its first row, as after LB/RB) at its final place into a bitmap at real pixel size.</summary>
        Bitmap BuildSlideCache(int i)
        {
            int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
            int keepCur = cur, keepFocus = focus;
            var keepHits = new List<Hit>(hits);
            var bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96, 96);
            try
            {
                cur = i;
                if (i != keepCur) focus = 0;
                using (var cg = Graphics.FromImage(bmp))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    cg.ScaleTransform(renderScale, renderScale);
                    DrawActiveAt(cg, TargetEdge(i));
                }
            }
            finally
            {
                cur = keepCur;
                focus = keepFocus;
                hits.Clear();
                hits.AddRange(keepHits);
            }
            return bmp;
        }

        /// <summary>Quiet time (0.4 s without changes): prepare the pictures of the pages next to the current one.</summary>
        void PrepareNeighbours()
        {
            if (sliding || snapshotMode || IsDisposed || !Visible || Opacity == 0 || Form.ActiveForm != this || capture != null) return;
            if ((DateTime.UtcNow - lastChange).TotalMilliseconds < 400) return;
            if (slideScale != scale) { DropSlideCache(); slideScale = scale; }
            float keep = renderScale;
            renderScale = scale;
            foreach (var i in new[] { cur + 1, cur - 1 })
            {
                if (i < 0 || i >= pages.Count || slideCache.ContainsKey(i)) continue;
                slideCache[i] = BuildSlideCache(i);
                renderScale = keep;
                return;   // one per call, the window stays responsive
            }
            PrepareOneStrip();
            renderScale = keep;
        }

        void DrawActive(Graphics g)
        {
            float target = TargetEdge(cur);
            if (sliding && !snapshotMode && !slideCacheOff && edgeX[cur] >= target)
            {
                int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
                if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
                Bitmap cache;
                if (!slideCache.TryGetValue(cur, out cache) || cache.Width != pw || cache.Height != ph)
                    slideCache[cur] = cache = BuildSlideCache(cur);
                // whole device pixels, so the picture stays sharp while it moves. No clip path needed: the picture already
                // has the blade's shape (transparent outside), shifted by dx it matches the shape at the current edge.
                float dx = (float)Math.Round((edgeX[cur] - target) * renderScale) / renderScale;
                var st = g.Save();
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                // only the blade's part of the picture (left of it everything is transparent)
                int sx = Math.Max(0, (int)Math.Floor((target - C - TB - 2) * renderScale));
                float lx = sx / renderScale;
                g.DrawImage(cache, new RectangleF(lx + dx, 0, W - lx, H), new RectangleF(sx, 0, pw - sx, ph), GraphicsUnit.Pixel);
                g.Restore(st);
                return;
            }
            DrawActiveAt(g, edgeX[cur]);
        }

        /// <summary>
        /// The skulls from the player's own game, pale and nearly without colour, behind the blade's content. Prepared once
        /// for the whole window at the surface's pixel size and drawn 1:1 (the clip is the blade).
        /// </summary>
        void DrawBackdrop(Graphics g)
        {
            if (backdrop == null) return;
            int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
            if (backdropPrepared == null || backdropPrepared.Width != pw || backdropPrepared.Height != ph)
            {
                if (backdropPrepared != null) backdropPrepared.Dispose();
                backdropPrepared = GameArt.PaleBackdrop(backdrop, pw, ph);
            }
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.DrawImage(backdropPrepared, new RectangleF(0, 0, W, H), new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            g.Restore(st);
        }

        void DrawActiveAt(Graphics g, float edge)
        {
            var p = pages[cur];
            using (var shape = canvas.RightShape(edge))
            {
                var saved = g.Save();
                g.SetClip(shape);
                canvas.FillBlade(g, edge, p.C0, p.C1, p.C2, 340, 620, 420);
                DrawBackdrop(g);

                float cl = edge + 3 + TB + 28;
                float cw = (W - (pages.Count - 1 - cur) * S - TB - 26) - (cur * S + TB + 28);
                bool status = !string.IsNullOrEmpty(statusMessage);
                var hints = new List<BladeHint>
                {
                    new BladeHint { Glyphs = new[] { "lb", "rb" }, Text = T.Get("pad_page"), Act = () => SelectPage(cur < pages.Count - 1 ? cur + 1 : 0) },
                    new BladeHint { Glyphs = new[] { "y" }, Text = T.Get("pad_apply"), Act = SaveAndApply },
                    new BladeHint { Glyphs = new[] { "b" }, Text = T.Get("pad_close"), Act = CloseWithSound },
                    new BladeHint { Glyphs = new[] { "a" }, Text = T.Get("pad_select"), Act = () => ActivateFocused() },
                };
                canvas.DrawHeadAndFoot(g, edge, cl, cw, p.Title, status ? statusMessage : T.Get("motto"), status, hints, GlyphKind(),
                    (r, act) => hits.Add(new Hit { R = r, OnClick = act }));
                DrawRows(g, p, cl, cw);
                if (p.Side == "start") DrawStartSide(g, cl + SideRows + SideGap, cl + cw);
                if (p.Side == "info") DrawInfoSide(g, cl + SideRows + SideGap, cl + cw);
                g.Restore(saved);
            }
        }

        void DrawRows(Graphics g, Page p, float cl, float cw)
        {
            float listW = p.Side != null ? SideRows : cw;
            float limit = H - FootH - 12;
            if (p.Side == "start") limit = H - 84 - 16 - 12;
            float noteTop = NoteTop(g, p, cw);
            if (noteTop > 0) limit = Math.Min(limit, noteTop - 12);
            float avail = limit - RowsTop;
            int n = p.Rows.Count;
            float total = n * (RowH + RowGap) - RowGap;
            bool scroll = total > avail;
            if (!scroll) p.Scroll = 0;
            float rowW = scroll ? listW - 12 : listW;

            wheelPage = null;
            if (!scroll)
            {
                for (int i = 0; i < n; i++)
                {
                    var r = new RectangleF(cl, RowsTop + i * (RowH + RowGap), rowW, RowH);
                    var pill = DrawRow(g, p, i, r);
                    AddRowHits(p, i, r, pill);
                }
            }
            else
            {
                // keep the focused row out of the fade zone
                const int M = 26;
                float fTop = focus * (RowH + RowGap), fBot = fTop + RowH;
                if (fTop - M < p.Scroll) p.Scroll = (int)Math.Max(0, fTop - M);
                if (fBot + M > p.Scroll + avail) p.Scroll = (int)(fBot + M - avail);
                p.Scroll = (int)Math.Max(0, Math.Min(total - avail, p.Scroll));

                int pad = 4;
                var pills = new RectangleF[n];
                // the list is drawn into a bitmap at the real screen resolution (stays sharp at 150 / 200 %)
                float rs = renderScale;
                float bw = rowW + pad * 2, bh = avail + pad * 2;
                using (var bmp = new Bitmap((int)Math.Ceiling(bw * rs), (int)Math.Ceiling(bh * rs), PixelFormat.Format32bppPArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var bg = Graphics.FromImage(bmp))
                    {
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        bg.ScaleTransform(rs, rs);
                        bg.TranslateTransform(pad, pad - p.Scroll);
                        for (int i = 0; i < n; i++)
                            pills[i] = DrawRow(bg, p, i, new RectangleF(0, i * (RowH + RowGap), rowW, RowH));
                    }
                    BladeCanvas.FadeEdges(bmp, rs, pad, p.Scroll > 1, p.Scroll + avail < total - 1);
                    g.DrawImage(bmp, new RectangleF(cl - pad, RowsTop - pad, bw, bh));
                }
                for (int i = 0; i < n; i++)
                {
                    float y = RowsTop + i * (RowH + RowGap) - p.Scroll;
                    float top = Math.Max(RowsTop, y), bot = Math.Min(y + RowH, RowsTop + avail);
                    if (bot - top < 4) continue;
                    var pill = pills[i];
                    pill.Offset(cl, RowsTop - p.Scroll);
                    AddRowHits(p, i, new RectangleF(cl, top, rowW, bot - top), pill);
                }
                float tx = cl + listW - 6;
                using (var track = new SolidBrush(Color.FromArgb(46, 0, 0, 0)))
                using (var thumb = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
                {
                    BladeCanvas.FillRound(g, track, new RectangleF(tx, RowsTop, 6, avail), 3);
                    float th = Math.Max(30, avail * avail / total);
                    float ty = RowsTop + (avail - th) * p.Scroll / (total - avail);
                    BladeCanvas.FillRound(g, thumb, new RectangleF(tx, ty, 6, th), 3);
                }
                wheelPage = p;
            }

            if (noteTop > 0)
            {
                using (var line = new Pen(Color.FromArgb(41, 255, 255, 255)))
                    g.DrawLine(line, cl, noteTop, cl + cw, noteTop);
                var nf = Theme.Display(9f, FontStyle.Regular);
                using (var nb = new SolidBrush(p.NoteColor()))
                    g.DrawString(p.Note(), nf, nb, new RectangleF(cl, noteTop + 7, cw, H - FootH - noteTop));
            }

            if (p.Side == "start") DrawStatusLine(g, cl, cw);
        }

        Page wheelPage;

        float NoteTop(Graphics g, Page p, float cw)
        {
            if (p.Note == null) return 0;
            var text = p.Note();
            if (string.IsNullOrEmpty(text)) return 0;
            var sz = g.MeasureString(text, Theme.Display(9f, FontStyle.Regular), (int)cw);
            return H - FootH - 14 - sz.Height - 8;
        }

        RectangleF DrawRow(Graphics g, Page p, int i, RectangleF r)
        {
            var row = p.Rows[i];
            return BladeCanvas.DrawRow(g, r, row.Label, row.Value != null ? row.Value() : "", row.Locked ? RowKind.Info : row.Kind,
                row.Kind == RowKind.Toggle && row.IsOn(), i == focus);
        }

        /// <summary>Click on a row: focus it and act; on the left half of a value pill step back instead.</summary>
        void AddRowHits(Page p, int i, RectangleF r, RectangleF pill)
        {
            int idx = i;
            var row = p.Rows[idx];
            hits.Add(new Hit
            {
                R = r,
                Hand = row.Kind != RowKind.Info,
                OnPoint = ev =>
                {
                    if (focus != idx) { focus = idx; capture = null; sounds.Play("move"); }
                    float px = ev.X / scale, py = ev.Y / scale;
                    bool stepper = row.Kind == RowKind.Choice || row.Kind == RowKind.Number;
                    if (stepper && pill.Contains(px, py) && px < pill.Left + pill.Width / 2) ChangeFocused(-1);
                    else if (row.Kind != RowKind.Info) ActivateFocused();
                    Invalidate();
                },
            });
        }

        void DrawStatusLine(Graphics g, float cl, float cw)
        {
            string dir = snapshotMode ? Game.SampleDir : this.dir;
            var f = Theme.Display(9f, FontStyle.Regular);
            float y = H - 84 - 16;
            var dim = Color.FromArgb(168, 255, 255, 255);
            var ok = Color.FromArgb(204, 140, 210, 110);
            var warnC = Color.FromArgb(230, 255, 150, 90);

            string warning = Warning();
            string state = warning ?? (check.Tested ? T.Get("info_tested").TrimEnd('.') : T.Get("info_untested").TrimEnd('.'));
            string ver = pendingUpdate != null ? T.Get("i_upd_avail", pendingUpdate.Version)
                : updateChecked ? T.Get("st_latest") : T.Get("st_version", Version.Text);
            string found = T.Get("st_found");

            float wFound = g.MeasureString(found + " ", f).Width;
            float wState = 13 + g.MeasureString(state, f).Width;
            float wVer = 13 + g.MeasureString(ver, f).Width;
            float gap = 22;
            float pathW = cw - (13 + wFound) - wState - wVer - gap * 2;

            float x = cl;
            BladeCanvas.DrawDot(g, x, y, ok);
            using (var b = new SolidBrush(dim)) g.DrawString(found, f, b, x + 13, y);
            x += 13 + wFound;
            // game folder: shortened in the middle, full path as tooltip
            var flags = TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            var pathSize = TextRenderer.MeasureText(g, dir, f, new Size(4000, 30), flags);
            float pw = Math.Min(pathW, pathSize.Width / (g.DpiX / 96f) + 2);
            var rect = new RectangleF(x, y, Math.Max(20, pw), 18);
            using (var pb = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath })
                g.DrawString(dir, f, pb, rect, fmt);
            hits.Add(new Hit { R = rect, Hand = false, Tip = T.Get("st_folder") + " " + dir });
            x += rect.Width + gap;

            BladeCanvas.DrawDot(g, x, y, warning != null || !check.Tested ? warnC : ok);
            using (var b = new SolidBrush(dim)) g.DrawString(state, f, b, x + 13, y);
            if (warning != null) hits.Add(new Hit { R = new RectangleF(x, y - 2, wState, 20), OnClick = () => SelectPage(pages.Count - 1) });
            x += wState + gap;
            BladeCanvas.DrawDot(g, x, y, pendingUpdate != null ? Color.FromArgb(220, BladeCanvas.Accent) : ok);
            using (var b = new SolidBrush(dim)) g.DrawString(ver, f, b, x + 13, y);
            if (pendingUpdate != null)
                hits.Add(new Hit { R = new RectangleF(x, y - 2, wVer, 20), OnClick = () => SelectPage(pages.Count - 1) });
        }

        /// <summary>A problem with the installation, shown in the status line until it is fixed; null if all is well.</summary>
        string Warning()
        {
            if (!check.Ok) return T.Get("st_problem");
            if (!File.Exists(Path.Combine(dir, "DDraw.dll")) || !File.Exists(Path.Combine(dir, "dsound.dll"))) return T.Get("st_notinstalled");
            return null;
        }

        void DrawStartSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 52);
            BladeCanvas.DrawBigButton(g, r, "start", T.Get("btn_play"), GlyphKind());
            hits.Add(new Hit { R = r, OnClick = PlayNow });
        }

        void DrawInfoSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 66);
            BladeCanvas.DrawGlass(g, r, 10);
            var logo = new RectangleF(r.Left + 9, r.Top + 9, 48, 48);
            if (labsLogo != null)
            {
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(logo);
                    var st = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(labsLogo, logo);
                    g.Restore(st);
                }
            }
            var tr = new RectangleF(logo.Right + 8, r.Top + 13, r.Right - logo.Right - 16, 20);
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                using (var b = new SolidBrush(Color.White)) g.DrawString("BockwurstWilly Labs", Theme.Display(10.5f, FontStyle.Regular), b, tr, fmt);
                using (var b = new SolidBrush(BladeCanvas.Rgb(0xf0deba))) g.DrawString("bockwurstwilly.github.io", Theme.Display(9f, FontStyle.Regular), b,
                    new RectangleF(tr.X, tr.Y + 21, tr.Width, 18), fmt);
            }
            hits.Add(new Hit { R = r, OnClick = () => Updater.OpenPage("https://bockwurstwilly.github.io/"), Tip = "https://bockwurstwilly.github.io/" });
        }

        // ------------------------------------------------------------------ navigation

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(pages.Count - 1, idx));
            if (idx == cur) return;
            int old = cur;
            Bitmap leaving;
            if (slideCache.TryGetValue(old, out leaving)) { leaving.Dispose(); slideCache.Remove(old); }   // its focus row is reset
            cur = idx;
            focus = 0;
            capture = null;
            for (int i = 0; i < pages.Count; i++)
            {
                if (i < cur) edgeX[i] = TargetEdge(i);
                else if (i == cur && old > cur) edgeX[i] = TargetEdge(i);
            }
            sounds.Play("page");
            lastChange = DateTime.UtcNow;
            if (snapshotMode) { for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i); }
            else { sliding = true; animTimer.Start(); }
            Invalidate();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            for (int i = 0; i < pages.Count; i++)
            {
                float t = TargetEdge(i);
                float d = t - edgeX[i];
                if (Math.Abs(d) < 0.6f) edgeX[i] = t;
                else { edgeX[i] += d * 0.3f; moving = true; }
            }
            if (!moving) { animTimer.Stop(); sliding = false; }
            Invalidate();
        }

        void MoveFocus(int d)
        {
            capture = null;
            int n = pages[cur].Rows.Count;
            if (n == 0) return;
            int nf = Math.Max(0, Math.Min(n - 1, focus + d));
            if (nf != focus) { focus = nf; sounds.Play("move"); Invalidate(); }
        }

        void ChangeFocused(int d)
        {
            DropSlideCache();
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Change == null || row.Locked) return;
            row.Change(d);
            sounds.Play(row.Kind == RowKind.Toggle ? "toggle" : "value");
            Invalidate();
        }

        void ActivateFocused()
        {
            DropSlideCache();
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Locked) return;
            if (row.Activate != null) { sounds.Play("select"); row.Activate(); }
            else ChangeFocused(+1);
            Invalidate();
        }

        void CloseWithSound()
        {
            sounds.Play("back");
            Thread.Sleep(120);
            Close();
        }

        // ------------------------------------------------------------------ key capture (Belegung)

        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        /// <summary>DirectInput key code (set-1 scan code, extended keys with bit 7) of a key message.</summary>
        static int ToDik(Keys vk, bool extended, int scan)
        {
            switch (vk)
            {
                case Keys.ShiftKey: return (GetAsyncKeyState(0xA1) & 0x8000) != 0 ? 0x36 : 0x2A;
                case Keys.ControlKey: return (GetAsyncKeyState(0xA3) & 0x8000) != 0 ? 0x9D : 0x1D;
                case Keys.Menu: return (GetAsyncKeyState(0xA5) & 0x8000) != 0 ? 0xB8 : 0x38;
            }
            if (scan == 0) scan = (int)MapVirtualKey((uint)vk, 0);
            if (scan == 0 || scan > 0x7F) return 0;
            return scan | (extended ? 0x80 : 0);
        }

        void Assign(GameKey k)
        {
            var a = capture;
            capture = null;
            DropSlideCache();
            if (a == null) return;
            cfg.Assign(a, k);
            sounds.Play("toggle");
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
            lastChange = DateTime.UtcNow;
            if (capture != null && (msg.Msg == WM_KEYDOWN || msg.Msg == WM_SYSKEYDOWN))
            {
                var vk = keyData & Keys.KeyCode;
                if (vk == Keys.Escape) { capture = null; sounds.Play("back"); Invalidate(); return true; }
                int dik = ToDik(vk, ((long)msg.LParam & (1 << 24)) != 0, (int)(((long)msg.LParam >> 16) & 0xFF));
                if (dik > 0) Assign(GameKey.Key(dik));
                return true;
            }
            switch (keyData)
            {
                case Keys.Up: MoveFocus(-1); return true;
                case Keys.Down: MoveFocus(+1); return true;
                case Keys.Left: ChangeFocused(-1); return true;
                case Keys.Right: ChangeFocused(+1); return true;
                case Keys.Enter:
                case Keys.Space: ActivateFocused(); return true;
                case Keys.PageUp:
                case Keys.Q: SelectPage(cur - 1); return true;
                case Keys.PageDown:
                case Keys.E: SelectPage(cur + 1); return true;
                case Keys.Escape: CloseWithSound(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Hit HitAt(Point pt)
        {
            var p = new PointF(pt.X / scale, pt.Y / scale);
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].R.Contains(p) && (hits[i].OnClick != null || hits[i].OnPoint != null || hits[i].Tip != null))
                    return hits[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (capture != null)
            {
                switch (e.Button)
                {
                    case MouseButtons.Left: Assign(GameKey.Button(GameKey.MouseLeft)); return;
                    case MouseButtons.Right: Assign(GameKey.Button(GameKey.MouseRight)); return;
                    case MouseButtons.Middle: Assign(GameKey.Button(GameKey.MouseMiddle)); return;
                    case MouseButtons.XButton1: Assign(GameKey.Button(GameKey.Mouse4)); return;
                }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);
            if (h == null) return;
            if (h.OnPoint != null) h.OnPoint(e);
            else if (h.OnClick != null) h.OnClick();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            Cursor = h != null && h.Hand && (h.OnClick != null || h.OnPoint != null) ? Cursors.Hand : Cursors.Default;
            string t = h != null ? h.Tip : null;
            if (t != shownTip)
            {
                shownTip = t;
                if (t == null) tip.Hide(this);
                else tip.Show(t, this, e.X + 12, e.Y + 22, 6000);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (wheelPage == null || wheelPage != pages[cur]) return;
            MoveFocus(e.Delta > 0 ? -1 : 1);
        }

        // ------------------------------------------------------------------ controller

        void OnPadTick(object sender, EventArgs e)
        {
            if (statusMessage != null && DateTime.UtcNow >= statusUntil)
            {
                statusMessage = null;
                DropSlideCache();
                Invalidate();
            }

            var st = pads.Poll();
            if (pads.Kind != activePadKind)
            {
                activePadKind = pads.Kind;
                DropSlideCache();
                Invalidate();
            }
            if (Form.ActiveForm != this || capture != null)
            {
                prevButtons = st.Buttons;
                return;
            }

            ushort pressed = (ushort)(st.Buttons & ~prevButtons);
            prevButtons = st.Buttons;

            int ay = st.Has(Pads.DPadUp) || st.LY > 16000 ? -1 : (st.Has(Pads.DPadDown) || st.LY < -16000 ? 1 : 0);
            int ax = st.Has(Pads.DPadLeft) || st.LX < -16000 ? -1 : (st.Has(Pads.DPadRight) || st.LX > 16000 ? 1 : 0);
            bool moveY = (ay != 0 && ay != prevAxisY) || (ay != 0 && DateTime.UtcNow >= nextRepeat);
            bool moveX = (ax != 0 && ax != prevAxisX) || (ax != 0 && DateTime.UtcNow >= nextRepeat);
            if (ay != prevAxisY || ax != prevAxisX) nextRepeat = DateTime.UtcNow.AddMilliseconds(400);
            else if (moveY || moveX) nextRepeat = DateTime.UtcNow.AddMilliseconds(110);
            prevAxisY = ay;
            prevAxisX = ax;

            if ((pressed & Pads.LB) != 0) SelectPage(cur - 1);
            if ((pressed & Pads.RB) != 0) SelectPage(cur + 1);
            if ((pressed & Pads.Y) != 0) SaveAndApply();
            if ((pressed & Pads.B) != 0) { CloseWithSound(); return; }
            if ((pressed & Pads.Start) != 0) { PlayNow(); return; }
            if (moveY) MoveFocus(ay);
            if (moveX) ChangeFocused(ax);
            if ((pressed & Pads.A) != 0) ActivateFocused();
            if (pressed != 0 || moveX || moveY) lastChange = DateTime.UtcNow;
            PrepareNeighbours();
        }

        PadKind GlyphKind()
        {
            return activePadKind != PadKind.None ? activePadKind : PadKind.Xbox;
        }

        // ------------------------------------------------------------------ actions

        void ShowStatus(string msg)
        {
            DropSlideCache();
            statusMessage = msg;
            statusUntil = DateTime.UtcNow.AddSeconds(4);
            Invalidate();
        }

        bool SaveAll()
        {
            if (Game.IsRunning())
            {
                MessageBox.Show(this, T.Get("err_running"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            try
            {
                s.Normalize();
                s.Save();
                if (cfg.Exists)
                {
                    // only write the speed when it was changed: the game's own slider keeps its exact value otherwise
                    if (sens != startSens) cfg.MouseScale = sens * SensStep;
                    cfg.Save();
                }
                T.SaveLanguage(dir, language);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, T.Get("err_save", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        void SaveAndApply()
        {
            if (!SaveAll()) return;
            sounds.Play("apply");
            // the window is built in one language: a new one takes a restart
            if (language != startLanguage) { Application.Restart(); return; }
            ShowStatus(T.Get("st_saved"));
        }

        void OpenVoodooCpl()
        {
            var exe = Path.Combine(dir, "dgVoodooCpl.exe");
            if (File.Exists(exe) && SaveAll())
                try { Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = dir }); } catch (Exception) { }
        }

        public void PlayNow()
        {
            if (!SaveAll()) return;
            try
            {
                if (Opacity > 0) { sounds.Play("play"); Thread.Sleep(350); }
                // The game needs the foreground at startup. Let it take it, and only hide and close once its window
                // is in front - going away earlier hands the focus to whatever window was before.
                NativeMethods.AllowSetForegroundWindow(-1);
                string fovLog;
                var game = GameStart.Run(dir, s, out fovLog);
                try { File.WriteAllText(Path.Combine(dir, Game.PatchDir, "launch.log"), DateTime.Now.ToString("s") + "  " + s.GameResolution + "  " + fovLog + Environment.NewLine); }
                catch (Exception) { }
                Enabled = false;
                var until = DateTime.Now.AddSeconds(20);
                while (game != null && !game.HasExited && DateTime.Now < until)
                {
                    game.Refresh();
                    if (game.MainWindowHandle != IntPtr.Zero)
                    {
                        NativeMethods.SetForegroundWindow(game.MainWindowHandle);
                        break;
                    }
                    Application.DoEvents();
                    Thread.Sleep(100);
                }
                Close();
            }
            catch (Exception ex)
            {
                Enabled = true;
                MessageBox.Show(this, T.Get("err_start", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>Update rule: look for updates each time the launcher starts (if enabled), never in /snapshot.</summary>
        void MaybeAutoCheckUpdate()
        {
            if (!s.UpdateCheck || snapshotMode || Opacity == 0) return;
            CheckUpdatesAsync(true);
        }

        void OnUpdateAction()
        {
            if (updateBusy) return;
            if (pendingUpdate != null)
            {
                if (!Updater.CanInstall(dir))
                {
                    Updater.OpenPage(pendingUpdate.PageUrl);
                    return;
                }
                if (Game.IsRunning())
                {
                    MessageBox.Show(this, T.Get("err_running"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (MessageBox.Show(this, T.Get("upd_confirm", pendingUpdate.Version), Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                var info = pendingUpdate;
                updateBusy = true;
                DropSlideCache();
                updateText = T.Get("i_upd_downloading");
                Invalidate();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var setup = Updater.Download(info);
                        RunOnUi(() =>
                        {
                            SaveAll();
                            Updater.StartSetup(setup, dir, T.Language);
                            Close();
                        });
                    }
                    catch (Exception ex)
                    {
                        RunOnUi(() =>
                        {
                            updateBusy = false;
                            updateText = T.Get("i_upd_err");
                            Invalidate();
                            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                });
                return;
            }
            CheckUpdatesAsync(false);
        }

        void RunOnUi(Action a)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(a);
            }
            catch (InvalidOperationException) { }
        }

        void CheckUpdatesAsync(bool silent)
        {
            updateBusy = true;
            DropSlideCache();
            updateText = T.Get("i_upd_checking");
            Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var info = Updater.Check();
                    RunOnUi(() =>
                    {
                        DropSlideCache();
                        updateBusy = false;
                        updateChecked = true;
                        pendingUpdate = info;
                        if (info != null)
                        {
                            updateText = Updater.CanInstall(dir) ? T.Get("btn_install_upd", info.Version) : T.Get("btn_open_rel");
                            ShowStatus(T.Get("i_upd_avail", info.Version));
                        }
                        else updateText = T.Get("i_upd_latest", Version.Text);
                        Invalidate();
                    });
                }
                catch (Exception)
                {
                    RunOnUi(() =>
                    {
                        updateBusy = false;
                        DropSlideCache();
                        updateText = silent ? T.Get("btn_check_upd") : T.Get("i_upd_err");
                        Invalidate();
                    });
                }
            });
        }

        /// <summary>Test switch /update: check and install the latest release without a window. 0 = started, 2 = none, 1 = error.</summary>
        public static int UpdateSilently(string dir)
        {
            var log = Path.Combine(Path.GetTempPath(), "Blood2HD_Update.log");
            try
            {
                var info = Updater.Check();
                if (info == null) { File.WriteAllText(log, "no update"); return 2; }
                if (!Updater.CanInstall(dir)) { File.WriteAllText(log, "not installed: " + dir); return 1; }
                var setup = Updater.Download(info);
                Updater.StartSetup(setup, dir, T.Language);
                File.WriteAllText(log, "started " + setup + " for " + info.Version);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, ex.ToString());
                return 1;
            }
        }

        // ------------------------------------------------------------------ /bench

        /// <summary>
        /// Test switch: slides through every page like LB/RB and back, renders each animation frame off screen at the
        /// given scale (as the window would) and returns the time per frame. The window timer runs every 15 ms.
        /// </summary>
        public string Bench(float sc, bool cached)
        {
            renderScale = sc;
            sounds.Enabled = false;
            padTimer.Stop();
            slideCacheOff = !cached;
            DropSlideCache();
            var times = new List<double>();
            var sw = new Stopwatch();
            int start = cur;
            using (var bmp = new Bitmap((int)Math.Round(W * sc), (int)Math.Round(H * sc), PixelFormat.Format32bppPArgb))
            {
                bmp.SetResolution(96, 96);
                var order = Enumerable.Range(1, pages.Count - 1).Concat(Enumerable.Range(0, pages.Count - 1).Reverse()).ToList();
                foreach (var target in order)
                {
                    int old = cur;
                    if (cached)
                    {
                        // what the quiet-time handler does while the user looks at a page (not timed)
                        if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
                        foreach (var i in new[] { old + 1, old - 1 })
                            if (i >= 0 && i < pages.Count && !slideCache.ContainsKey(i)) slideCache[i] = BuildSlideCache(i);
                        for (int k = 0; k < pages.Count * 2; k++) PrepareOneStrip();
                    }
                    Bitmap leaving;
                    if (slideCache.TryGetValue(old, out leaving)) { leaving.Dispose(); slideCache.Remove(old); }
                    cur = target;
                    focus = 0;
                    for (int i = 0; i < pages.Count; i++)
                        if (i < cur || (i == cur && old > cur)) edgeX[i] = TargetEdge(i);
                    sliding = true;
                    for (int frame = 0; frame < 60; frame++)
                    {
                        bool moving = false;
                        for (int i = 0; i < pages.Count; i++)
                        {
                            float d = TargetEdge(i) - edgeX[i];
                            if (Math.Abs(d) < 0.6f) edgeX[i] = TargetEdge(i); else { edgeX[i] += d * 0.3f; moving = true; }
                        }
                        sw.Restart();
                        using (var g = Graphics.FromImage(bmp))
                        {
                            hits.Clear();
                            g.ScaleTransform(sc, sc);
                            Render(g);
                        }
                        sw.Stop();
                        times.Add(sw.Elapsed.TotalMilliseconds);
                        if (!moving) { sliding = false; break; }
                    }
                }
            }
            slideCacheOff = false;
            DropSlideCache();
            cur = start;
            for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i);
            times.Sort();
            return string.Format(CultureInfo.InvariantCulture,
                "scale {0}, {1}: {2} frames, median {3:0.0} ms, 90 % {4:0.0} ms, max {5:0.0} ms (timer 15 ms)",
                sc, cached ? "prepared pictures" : "full render (old)", times.Count, times[times.Count / 2], times[times.Count * 9 / 10], times[times.Count - 1]);
        }

        // ------------------------------------------------------------------ /snapshot

        /// <summary>Scale for /snapshot (1 = 100 %, 2 = 200 %); set by /scale=.</summary>
        public float SnapshotScale = 1f;

        /// <summary>Renders every page as PNG (window content only, no Windows frame) in controller view.</summary>
        public void Snapshot(string folder)
        {
            renderScale = SnapshotScale;
            Directory.CreateDirectory(folder);
            snapshotMode = true;
            sounds.Enabled = false;
            activePadKind = PadKind.Xbox;
            updateChecked = true;
            updateText = T.Get("i_upd_latest", Version.Text);
            for (int i = 0; i < pages.Count; i++)
            {
                cur = i;
                for (int k = 0; k < pages.Count; k++) edgeX[k] = TargetEdge(k);
                focus = pages[i].Rows.Count > 1 ? 1 : 0;
                using (var bmp = new Bitmap((int)Math.Round(W * renderScale), (int)Math.Round(H * renderScale), PixelFormat.Format32bppArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        hits.Clear();
                        g.ScaleTransform(renderScale, renderScale);
                        Render(g);
                    }
                    bmp.Save(Path.Combine(folder, "launcher_" + pages[i].Name + ".png"), ImageFormat.Png);
                }
            }
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                padTimer.Stop(); padTimer.Dispose();
                animTimer.Stop(); animTimer.Dispose();
                pads.Dispose();
                sounds.Dispose();
                tip.Dispose();
                if (labsLogo != null) labsLogo.Dispose();
                if (canvas.LogoImage != null) canvas.LogoImage.Dispose();
                if (backdrop != null) backdrop.Dispose();
                if (backdropPrepared != null) backdropPrepared.Dispose();
                DropSlideCache();
                foreach (var b in stripCache.Values) b.Dispose();
                stripCache.Clear();
                if (backBuffer != null) backBuffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
