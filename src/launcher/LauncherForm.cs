using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Blood2HD
{
    class LauncherForm : RetroForm
    {
        readonly string dir;
        readonly PatchSettings s;
        readonly GameCheck check;
        readonly AutoExec cfg;

        readonly Panel content = new Panel();
        readonly List<RetroButton> navButtons = new List<RetroButton>();
        readonly List<Control> pages = new List<Control>();
        readonly Label status = Theme.Label("", Theme.Small, Theme.TextDim);
        readonly Label gameState = Theme.Label("", Theme.Small, Theme.TextDim);
        readonly Timer statusTimer = new Timer { Interval = 4000 };

        // graphics
        ComboBox cbGameRes, cbMode, cbMsaa, cbAniso;
        CheckBox chkVSync, chkWide;
        // sound
        ComboBox cb3d, cbHrtf;
        // mouse & keyboard
        CheckBox chkInvert, chkWrapper;
        RetroSlider slSens, slFov;
        Label lblFov;
        Label lblSens;
        DataGridView grid;
        // game
        CheckBox chkNightmares, chkLogos;
        ComboBox cbLang;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public LauncherForm(string dir)
        {
            this.dir = dir;
            check = Game.Check(dir);
            s = PatchSettings.Load(dir);
            cfg = AutoExec.Load(dir);

            Text = "Blood II: The Chosen – HD Launcher";
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(880, 680);
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            BuildLayout();
            LoadValues();
            ShowPage(0);
            UpdateStatus();
            ApplyFrame();
            Theme.ScaleToDpi(this);
        }

        // ---- layout ------------------------------------------------------------------------------

        const int BannerH = 128, NavW = 190, BottomH = 52, StatusH = 24;
        const int ContentH = 680 - BannerH - BottomH - StatusH;

        void BuildLayout()
        {
            var head = new Panel { Bounds = new Rectangle(0, 0, ClientSize.Width, BannerH) };
            head.Paint += (o, e) => Banner.Paint(e.Graphics, head.ClientRectangle, "HD Launcher  " + Version.Text);
            Controls.Add(head);

            var nav = new Panel { Bounds = new Rectangle(0, BannerH, NavW, ContentH), BackColor = Theme.Back };
            nav.Paint += (o, e) => Theme.Etch(e.Graphics, nav.Width - 2, 0, nav.Width - 2, nav.Height);
            Controls.Add(nav);
            string[] names = { T.Get("nav_gfx"), T.Get("nav_audio"), T.Get("nav_mouse"), T.Get("nav_keys"), T.Get("nav_game"), T.Get("nav_info") };
            string[] icons = { "nav_gfx.png", "nav_snd.png", "nav_mouse.png", "nav_keys.png", "nav_game.png", "nav_info.png" };
            for (int i = 0; i < names.Length; i++)
            {
                int page = i;
                var b = Theme.Button(names[i]);
                b.Font = Theme.Bold;
                b.Image = Theme.Res(icons[i]);
                b.Bounds = new Rectangle(12, 14 + i * 50, NavW - 26, 44);
                b.Click += (o, e) => ShowPage(page);
                nav.Controls.Add(b);
                navButtons.Add(b);
            }
            var motto = Theme.Label(T.Get("motto"), Theme.Display(8.5f, FontStyle.Italic), Theme.TextDim);
            motto.MaximumSize = new Size(NavW - 28, 0);
            motto.Location = new Point(14, nav.Height - 62);
            nav.Controls.Add(motto);

            content.Bounds = new Rectangle(NavW, BannerH, ClientSize.Width - NavW, ContentH);
            content.BackColor = Theme.Panel;
            Controls.Add(content);

            pages.Add(BuildGraphicsPage());
            pages.Add(BuildAudioPage());
            pages.Add(BuildMousePage());
            pages.Add(BuildKeysPage());
            pages.Add(BuildGamePage());
            pages.Add(BuildInfoPage());
            foreach (var p in pages)
            {
                p.Bounds = content.ClientRectangle;
                p.Visible = false;
                content.Controls.Add(p);
            }

            int by = BannerH + ContentH;
            var bottom = new Panel { Bounds = new Rectangle(0, by, ClientSize.Width, BottomH), BackColor = Theme.Panel };
            bottom.Paint += (o, e) => Theme.Etch(e.Graphics, 0, 0, bottom.Width, 0);
            Controls.Add(bottom);
            bottom.Controls.Add(Theme.CreditsLabel(new Point(16, 19)));

            // the default button: Enter starts the game from anywhere but the key table
            var play = Theme.Button(T.Get("btn_play"), true);
            play.Bounds = new Rectangle(ClientSize.Width - 160, 9, 146, 34);
            play.Click += (o, e) => Play();
            var apply = Theme.Button(T.Get("btn_apply"));
            apply.Bounds = new Rectangle(ClientSize.Width - 282, 10, 114, 32);
            apply.Click += (o, e) => { if (SaveAll() && !LanguageChanged()) SetStatus(T.Get("st_saved"), Theme.Good); };
            var close = Theme.Button(T.Get("btn_close"));
            close.Bounds = new Rectangle(ClientSize.Width - 404, 10, 114, 32);
            close.Click += (o, e) => Close();
            bottom.Controls.AddRange(new Control[] { play, apply, close });

            // status bar: two sunken panes, the last message and the game build
            var bar = new Panel { Bounds = new Rectangle(0, by + BottomH, ClientSize.Width, StatusH), BackColor = Theme.Panel };
            const int stateW = 300;
            bar.Paint += (o, e) =>
            {
                Theme.Bevel(e.Graphics, new Rectangle(Theme.S(2), Theme.S(2), bar.Width - Theme.S(stateW) - Theme.S(6), bar.Height - Theme.S(4)), false);
                Theme.Bevel(e.Graphics, new Rectangle(bar.Width - Theme.S(stateW) - Theme.S(2), Theme.S(2), Theme.S(stateW), bar.Height - Theme.S(4)), false);
            };
            Controls.Add(bar);
            status.AutoSize = false;
            status.AutoEllipsis = true;
            status.Bounds = new Rectangle(8, 5, ClientSize.Width - stateW - 18, 16);
            bar.Controls.Add(status);
            gameState.AutoSize = false;
            gameState.AutoEllipsis = true;
            gameState.Bounds = new Rectangle(ClientSize.Width - stateW + 4, 5, stateW - 12, 16);
            bar.Controls.Add(gameState);
            statusTimer.Tick += (o, e) => ShowWarning();
        }

        void ShowPage(int index)
        {
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Visible = i == index;
                navButtons[i].Selected = i == index;
            }
        }

        /// <summary>A page: one group frame titled with the page's name around its rows (see EndGroup).</summary>
        Panel NewPage(string title, out int y)
        {
            var page = new Panel { BackColor = Theme.Panel };
            int groupBottom = 0;
            page.Tag = (Action<int>)(b => groupBottom = b);
            page.Paint += (o, e) =>
            {
                if (groupBottom > 0)
                    Theme.Group(e.Graphics, new Rectangle(Theme.S(GroupX), Theme.S(10), page.Width - Theme.S(2 * GroupX), Theme.S(groupBottom - 10)), title);
            };
            y = 36;
            return page;
        }

        /// <summary>Closes the page's group frame below the last row.</summary>
        static void EndGroup(Panel page, ref int y)
        {
            y += 8;
            ((Action<int>)page.Tag)(y);
            y += 6;
        }

        // every setting is one row: label left, control from ValueX; the row with the focus lights up
        const int GroupX = 14, RowX = 24, RowW = 642, RowH = 36, ValueX = 220;

        /// <summary>Height in layout units: combos and labels take theirs from the (already DPI-sized) font.</summary>
        static int LayoutHeight(Control c)
        {
            return c is ComboBox || c is Label || c is RetroCheck ? Theme.Unscaled(c.Height) : c.Height;
        }

        RowPanel NewRow(Panel page, ref int y, string label, Control control)
        {
            var row = new RowPanel { Bounds = new Rectangle(RowX, y, RowW, RowH) };
            if (label != null)
            {
                var l = Theme.Label(label);
                l.Location = new Point(14, (RowH - LayoutHeight(l)) / 2);
                row.Controls.Add(l);
            }
            if (control != null)
            {
                control.Location = new Point(ValueX, (RowH - LayoutHeight(control)) / 2);
                row.Controls.Add(control);
            }
            page.Controls.Add(row);
            y += RowH + 2;
            return row;
        }

        /// <summary>A tick box in the value column; label null leaves the left side empty.</summary>
        CheckBox Tick(Panel page, ref int y, string label, string text)
        {
            var t = Theme.Check(text);
            NewRow(page, ref y, label, t);
            return t;
        }

        // the one hint a page may have
        Label Note(Panel page, ref int y, string text)
        {
            var info = Theme.Label(text, Theme.Body, Theme.TextDim);
            info.MaximumSize = new Size(640, 0);
            info.Location = new Point(RowX, y + 2);
            page.Controls.Add(info);
            y += Theme.TextHeight(info, 640) + 10;
            return info;
        }

        RetroSlider Slider(Panel page, ref int y, string label, int min, int max, out Label value, int width = 260)
        {
            var sl = new RetroSlider { Minimum = min, Maximum = max, Width = width };
            var row = NewRow(page, ref y, label, sl);
            value = Theme.Label("", Theme.Bold, Theme.AccentLight);
            value.Location = new Point(ValueX + width + 12, (RowH - LayoutHeight(value)) / 2);
            row.Controls.Add(value);
            return sl;
        }

        static DataGridView Table(int columns, int rows, bool selectable, int nameWeight = 30, int valueWeight = 20)
        {
            var g = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AllowUserToResizeColumns = false,
                ReadOnly = true,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                ScrollBars = ScrollBars.None,
                RowHeadersVisible = false,
                ColumnHeadersVisible = false,
                BackgroundColor = Theme.Field,
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = Color.FromArgb(46, 37, 34),
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            };
            var alt = Color.FromArgb(21, 16, 15);
            g.DefaultCellStyle.BackColor = Theme.Field;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = selectable ? Theme.AccentDark : Theme.Field;
            g.DefaultCellStyle.SelectionForeColor = Color.FromArgb(255, 242, 214);
            g.AlternatingRowsDefaultCellStyle.BackColor = alt;
            g.AlternatingRowsDefaultCellStyle.SelectionBackColor = selectable ? Theme.AccentDark : alt;
            g.RowTemplate.Height = TextRenderer.MeasureText("Ag", Theme.Small).Height + Theme.S(2);
            g.DefaultCellStyle.Font = Theme.Small;
            // two entries per line: name, value, name, value
            for (int c = 0; c < columns; c++)
            {
                g.Columns.Add("c" + c, "");
                g.Columns[c].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                g.Columns[c].FillWeight = c % 2 == 0 ? nameWeight : valueWeight;
                g.Columns[c].SortMode = DataGridViewColumnSortMode.NotSortable;
                if (c % 2 == 1)
                    g.Columns[c].DefaultCellStyle.ForeColor = Theme.AccentLight;
            }
            g.Height = Theme.Unscaled(g.RowTemplate.Height) * rows + 2;
            return g;
        }

        static ComboBox Options(int width, params string[] pairs)
        {
            var cb = Theme.Combo(width);
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                cb.Items.Add(new Choice(pairs[i], pairs[i + 1]));
            return cb;
        }

        static void Select(ComboBox cb, string value)
        {
            foreach (Choice c in cb.Items)
            {
                if (string.Equals(c.Value, value, StringComparison.OrdinalIgnoreCase))
                {
                    cb.SelectedItem = c;
                    return;
                }
            }
            // value set by hand in the ini: show it rather than silently replacing it
            var custom = new Choice(value, T.Get("opt_custom", value));
            cb.Items.Add(custom);
            cb.SelectedItem = custom;
        }

        static string Value(ComboBox cb) { return ((Choice)cb.SelectedItem).Value; }

        void ShowFov()
        {
            if (slFov == null || cbGameRes.SelectedItem == null)
                return;
            // without the widescreen fix the game keeps its own field of view
            bool on = chkWide.Checked;
            slFov.Enabled = on;
            lblFov.ForeColor = on ? Theme.AccentLight : Theme.TextOff;
            var res = Value(cbGameRes);
            lblFov.Text = !on ? T.Get("gfx_fov_val", PatchSettings.FovOriginal)
                : PatchSettings.IsWide(res)
                ? T.Get("gfx_fov_wide", slFov.Value, (int)Math.Round(PatchSettings.VisibleFov(slFov.Value, res)))
                : T.Get("gfx_fov_val", slFov.Value);
        }

        /// <summary>The resolutions for the widescreen fix's state; keeps the choice when it is still offered.</summary>
        void FillResolutions(string keep)
        {
            bool wide = chkWide.Checked;
            cbGameRes.Items.Clear();
            var list = PatchSettings.GameResolutions(wide);
            // the original picture without the fix, the fewest lines (largest HUD and text) with it
            string recommended = wide ? list[0] : "640x480";
            foreach (var r in list)
            {
                var wh = PatchSettings.ParseResolution(r);
                var text = T.Get(wide ? "gfx_res_wide" : "gfx_res_43", wh[0], wh[1]);
                cbGameRes.Items.Add(new Choice(r, r == recommended ? T.Get("gfx_res_rec", text) : text));
            }
            if (keep != null && PatchSettings.IsWide(keep) == wide)
                Select(cbGameRes, keep);
            else
                Select(cbGameRes, recommended);
        }

        // ---- pages -------------------------------------------------------------------------------

        Control BuildGraphicsPage()
        {
            int y;
            var p = NewPage(T.Get("nav_gfx"), out y);
            var cur = Display.Current();
            NewRow(p, ref y, T.Get("gfx_monitor"), Theme.Label(T.Get("gfx_monitor_val", cur.Width, cur.Height), Theme.Bold, Theme.AccentLight));
            // the Hor+ fix is optional: off = the game as released, 4:3 with bars
            chkWide = Tick(p, ref y, T.Get("gfx_wide"), T.Get("gfx_wide_fix"));
            chkWide.Enabled = PatchSettings.WidescreenPossible();
            cbGameRes = Theme.Combo(320);
            NewRow(p, ref y, T.Get("gfx_gameres"), cbGameRes);
            slFov = Slider(p, ref y, T.Get("gfx_fov"), PatchSettings.FovMin, PatchSettings.FovMax, out lblFov, 200);
            slFov.ValueChanged += (o, e) => ShowFov();
            cbGameRes.SelectedIndexChanged += (o, e) => ShowFov();
            chkWide.CheckedChanged += (o, e) =>
            {
                if (cbGameRes.SelectedItem == null)
                    return;
                FillResolutions(null);
                ShowFov();
            };
            cbMode = Options(320, "fullscreen", T.Get("gfx_mode_fs"), "windowed", T.Get("gfx_mode_win"));
            NewRow(p, ref y, T.Get("gfx_mode"), cbMode);
            cbMsaa = Options(320, "0", T.Get("gfx_off"), "2", "2x MSAA", "4", "4x MSAA", "8", "8x MSAA");
            NewRow(p, ref y, T.Get("gfx_aa"), cbMsaa);
            cbAniso = Options(320, "0", T.Get("gfx_af_app"), "4", T.Get("gfx_af_x", 4), "8", T.Get("gfx_af_x", 8), "16", T.Get("gfx_af_x", 16));
            NewRow(p, ref y, T.Get("gfx_af"), cbAniso);
            // the game logic runs per frame: above 60 fps cutscenes race and cut off speech, the mouse judders
            NewRow(p, ref y, T.Get("gfx_fps"), Theme.Label(T.Get("gfx_fps_fixed"), Theme.Bold, Theme.AccentLight));
            chkVSync = Tick(p, ref y, T.Get("gfx_vsync"), T.Get("on"));
            var cpl = Theme.Button(T.Get("gfx_cpl"));
            cpl.Size = new Size(180, 30);
            cpl.Click += (o, e) =>
            {
                var exe = Path.Combine(dir, "dgVoodooCpl.exe");
                if (File.Exists(exe) && SaveAll())
                    Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = dir });
            };
            NewRow(p, ref y, T.Get("gfx_cpl_row"), cpl);
            EndGroup(p, ref y);
            // the weapon model is drawn with the same camera: a smaller FOV zooms it out of the bottom edge
            Note(p, ref y, T.Get("gfx_fov_hint"));
            return p;
        }

        Control BuildAudioPage()
        {
            int y;
            var p = NewPage(T.Get("nav_audio"), out y);
            cb3d = Options(320, "eax", T.Get("au_eax"), "ds3d", T.Get("au_ds3d"), "miles2d", T.Get("au_miles2d"), "none", T.Get("au_none"));
            NewRow(p, ref y, T.Get("au_3d"), cb3d);
            cbHrtf = Options(320, "auto", T.Get("au_hrtf_auto"), "true", T.Get("au_hrtf_on"), "false", T.Get("au_hrtf_off"));
            NewRow(p, ref y, T.Get("au_hrtf"), cbHrtf);
            // OpenAL Soft mixes for the speaker setup Windows reports
            var spk = Speakers.Config();
            var row = NewRow(p, ref y, T.Get("au_windows"), Theme.Label(spk == null ? T.Get("spk_unknown") : T.Get(spk), Theme.Bold, Theme.AccentLight));
            var open = Theme.Button(T.Get("au_open"));
            open.Bounds = new Rectangle(ValueX + 130, (RowH - 30) / 2, 190, 30);
            open.Click += (o, e) => { try { Process.Start("control.exe", "mmsys.cpl"); } catch (Exception) { } };
            row.Controls.Add(open);
            EndGroup(p, ref y);
            Note(p, ref y, T.Get("au_volume"));
            return p;
        }

        // mouse speed: the axis scale of autoexec.cfg, shown as 1..100 (x 0.0002)
        const double SensStep = 0.0002;

        Control BuildMousePage()
        {
            int y;
            var p = NewPage(T.Get("nav_mouse"), out y);
            slSens = Slider(p, ref y, T.Get("mo_sens"), 1, 60, out lblSens);
            slSens.ValueChanged += (o, e) => lblSens.Text = slSens.Value.ToString(Inv);
            slSens.Enabled = cfg.Exists;
            chkInvert = Tick(p, ref y, null, T.Get("mo_invert"));
            chkInvert.Enabled = cfg.Exists;
            chkWrapper = Tick(p, ref y, null, T.Get("mo_wrapper"));
            EndGroup(p, ref y);
            if (!cfg.Exists)
                Note(p, ref y, T.Get("keys_nofile")).ForeColor = Theme.Warn;
            return p;
        }

        Control BuildKeysPage()
        {
            int y;
            var p = NewPage(T.Get("nav_keys"), out y);
            var hint = Note(p, ref y, cfg.Exists ? T.Get("keys_hint") : T.Get("keys_nofile"));
            if (!cfg.Exists)
                hint.ForeColor = Theme.Warn;
            grid = Table(4, Half, true);
            grid.Location = new Point(RowX, y);
            grid.Width = RowW;
            grid.Enabled = cfg.Exists;
            grid.CellDoubleClick += (o, e) => EditKey(ActionAt(e.RowIndex, e.ColumnIndex));
            grid.KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Enter && grid.CurrentCell != null) { EditKey(ActionAt(grid.CurrentCell.RowIndex, grid.CurrentCell.ColumnIndex)); e.Handled = true; }
            };
            p.Controls.Add(grid);

            int by = grid.Bottom + 10;
            var edit = Theme.Button(T.Get("keys_edit"));
            edit.Bounds = new Rectangle(RowX, by, 140, 30);
            edit.Click += (o, e) => { if (grid.CurrentCell != null) EditKey(ActionAt(grid.CurrentCell.RowIndex, grid.CurrentCell.ColumnIndex)); };
            var original = Theme.Button(T.Get("keys_original"));
            original.Bounds = new Rectangle(RowX + RowW - 152, by, 152, 30);
            original.Click += (o, e) => { cfg.Apply(AutoExec.OriginalLayout()); FillKeys(); };
            var modern = Theme.Button(T.Get("keys_modern"));
            modern.Bounds = new Rectangle(original.Left - 168, by, 160, 30);
            modern.Click += (o, e) => { cfg.Apply(AutoExec.ModernLayout()); FillKeys(); };
            foreach (var b in new[] { edit, modern, original })
                b.Enabled = cfg.Exists;
            p.Controls.AddRange(new Control[] { edit, modern, original });
            y = by + 30;
            EndGroup(p, ref y);
            return p;
        }

        Control BuildGamePage()
        {
            int y;
            var p = NewPage(T.Get("nav_game"), out y);
            chkNightmares = Tick(p, ref y, null, check.Nightmares ? T.Get("ga_nightmares") : T.Get("ga_nightmares_missing"));
            chkNightmares.Enabled = check.Nightmares;
            chkLogos = Tick(p, ref y, null, T.Get("ga_logos"));
            // language: the window is rebuilt in the new language (settings are saved first)
            cbLang = Options(320, "auto", T.Get("lang_auto"), "de", "Deutsch", "en", "English");
            NewRow(p, ref y, T.Get("ga_lang"), cbLang);
            EndGroup(p, ref y);
            return p;
        }

        Control BuildInfoPage()
        {
            int y;
            var p = NewPage(T.Get("nav_info"), out y);
            // the patch's icon beside the text
            const int textX = RowX + 92, textW = RowW - 92;
            var icon = Theme.Logo(new Rectangle(RowX, y, 80, 80), Theme.Panel, "icon.png");
            if (icon != null)
                p.Controls.Add(icon);
            var head = Theme.Label(T.Get("info_line"), Theme.Bold, Theme.Text);
            head.MaximumSize = new Size(textW, 0);
            head.Location = new Point(textX, y + 2);
            p.Controls.Add(head);
            y += Theme.TextHeight(head, textW) + 12;
            var text = Theme.Label(T.Get("info_components"));
            text.MaximumSize = new Size(textW, 0);
            text.Location = new Point(textX, y);
            p.Controls.Add(text);
            y += Theme.TextHeight(text, textW) + 14;

            var open = Theme.Button(T.Get("info_open"));
            open.Bounds = new Rectangle(textX, y, 180, 30);
            open.Click += (o, e) => Process.Start("explorer.exe", "\"" + dir + "\"");
            var readme = Theme.Button(T.Get("info_readme"));
            readme.Bounds = new Rectangle(open.Right + 8, y, 150, 30);
            readme.Click += (o, e) =>
            {
                var r = Path.Combine(dir, @"_HDPatch\README.txt");
                if (File.Exists(r)) Process.Start("notepad.exe", "\"" + r + "\"");
            };
            var remove = Theme.Button(T.Get("info_uninstall"));
            remove.Bounds = new Rectangle(readme.Right + 8, y, 180, 30);
            remove.Click += (o, e) =>
            {
                // the uninstaller replaces this launcher with the original: start it, then get out of its way
                var u = Path.Combine(dir, PatchDir, "Blood2HD_Setup.exe");
                if (!File.Exists(u))
                    return;
                Process.Start(new ProcessStartInfo(u, "/uninstall") { WorkingDirectory = dir });
                Close();
            };
            p.Controls.AddRange(new Control[] { open, readme, remove });

            // small at the bottom: version, game build, folder
            var state = !check.Ok ? T.Get("info_problems") + " " + string.Join(" | ", check.Problems)
                : check.Version + (check.Tested ? "" : " – " + T.Get("info_untested"));
            var small = Theme.Label(T.Get("info_small", Version.Text, state, dir), Theme.Small, check.Ok ? Theme.TextDim : Theme.Warn);
            small.MaximumSize = new Size(RowW, 0);
            int groupEnd = ContentH - 10, smallH = Theme.TextHeight(small, RowW);
            small.Location = new Point(RowX, groupEnd - smallH - 10);
            p.Controls.Add(small);

            // BockwurstWilly Labs, centred between the buttons and the small print
            int top = open.Bottom + 10, ls = Math.Min(100, small.Top - top - 8);
            if (ls >= 56)
            {
                var logo = Theme.Logo(new Rectangle((remove.Right + open.Left - ls) / 2, top, ls, ls), Theme.Panel, "bockwurstwilly.png");
                if (logo != null)
                    p.Controls.Add(logo);
            }
            y = groupEnd - 8;
            EndGroup(p, ref y);
            return p;
        }

        const string PatchDir = "_HDPatch";

        // ---- values --------------------------------------------------------------------------------

        void LoadValues()
        {
            chkWide.Checked = s.Widescreen;
            FillResolutions(s.GameResolution);
            Select(cbMode, s.Mode);
            Select(cbMsaa, s.Msaa.ToString(Inv));
            Select(cbAniso, s.Anisotropy <= 1 ? "0" : s.Anisotropy.ToString(Inv));
            chkVSync.Checked = s.VSync;
            slFov.Value = s.Fov;
            ShowFov();

            Select(cb3d, s.Sound);
            Select(cbHrtf, s.Hrtf);

            slSens.Value = Math.Max(1, (int)Math.Round(cfg.MouseScale / SensStep));
            lblSens.Text = slSens.Value.ToString(Inv);
            chkInvert.Checked = cfg.InvertMouse;
            chkWrapper.Checked = s.InputWrapper;
            FillKeys();

            chkNightmares.Checked = s.Nightmares;
            chkLogos.Checked = s.SkipLogos;
            Select(cbLang, T.Language);
        }

        void TakeValues()
        {
            s.GameResolution = Value(cbGameRes);
            s.Mode = Value(cbMode);
            s.Msaa = int.Parse(Value(cbMsaa), Inv);
            s.Anisotropy = int.Parse(Value(cbAniso), Inv);
            s.VSync = chkVSync.Checked;
            s.Widescreen = chkWide.Checked;
            s.Fov = slFov.Value;
            s.Normalize();

            s.Sound = Value(cb3d);
            s.Hrtf = Value(cbHrtf);

            if (cfg.Exists)
            {
                // only write the speed when it was moved: the game's own slider keeps its exact value otherwise
                if (slSens.Value != Math.Max(1, (int)Math.Round(cfg.MouseScale / SensStep)))
                    cfg.MouseScale = slSens.Value * SensStep;
                cfg.InvertMouse = chkInvert.Checked;
            }

            s.InputWrapper = chkWrapper.Checked;
            s.Nightmares = chkNightmares.Checked;
            s.SkipLogos = chkLogos.Checked;
            // stored with the other settings (also when the player starts the game right away)
            try { T.SaveLanguage(dir, Value(cbLang)); } catch (Exception) { }
        }

        /// <summary>A new launcher language takes a restart: the window is built once, in one language.</summary>
        bool LanguageChanged()
        {
            if (Value(cbLang) == T.Language)
                return false;
            Application.Restart();
            return true;
        }

        int Half { get { return (AutoExec.Actions.Length + 1) / 2; } }

        int ActionAt(int row, int col)
        {
            if (row < 0 || col < 0)
                return -1;
            int i = row + (col >= 2 ? Half : 0);
            return i < AutoExec.Actions.Length ? i : -1;
        }

        void FillKeys()
        {
            var keep = grid.CurrentCell != null ? new Point(grid.CurrentCell.ColumnIndex, grid.CurrentCell.RowIndex) : Point.Empty;
            grid.Rows.Clear();
            var all = AutoExec.Actions;
            for (int r = 0; r < Half; r++)
            {
                var b = r + Half < all.Length ? all[r + Half] : null;
                grid.Rows.Add(all[r].Name, cfg.KeyText(all[r]), b != null ? b.Name : "", b != null ? cfg.KeyText(b) : "");
            }
            if (grid.Rows.Count > 0)
                grid.CurrentCell = grid.Rows[Math.Min(keep.Y, grid.Rows.Count - 1)].Cells[keep.X];
        }

        void EditKey(int index)
        {
            if (index < 0 || !cfg.Exists)
                return;
            var a = AutoExec.Actions[index];
            using (var dlg = new KeyBindDialog(a))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result.HasValue)
                {
                    cfg.Assign(a, dlg.Result.Value);
                    FillKeys();
                }
            }
        }

        // ---- actions -------------------------------------------------------------------------------

        bool SaveAll()
        {
            if (Game.IsRunning())
            {
                MessageBox.Show(this, T.Get("err_running"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            try
            {
                TakeValues();
                s.Save();
                if (cfg.Exists)
                    cfg.Save();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, T.Get("err_save", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        void Play()
        {
            if (!SaveAll())
                return;
            try
            {
                // The game needs the foreground at startup. Let it take it, and only hide and close once
                // its window is in front - going away earlier hands the focus to whatever window was before.
                NativeMethods.AllowSetForegroundWindow(-1);
                string fovLog;
                var game = GameStart.Run(dir, s, out fovLog);
                try { File.WriteAllText(Path.Combine(dir, PatchDir, "launch.log"), DateTime.Now.ToString("s") + "  " + s.GameResolution + "  " + fovLog + Environment.NewLine); }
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
                    System.Threading.Thread.Sleep(100);
                }
                Close();
            }
            catch (Exception ex)
            {
                Enabled = true;
                MessageBox.Show(this, T.Get("err_start", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // a warning about the installation stays; everything else is a short confirmation
        string warning = "";

        void UpdateStatus()
        {
            if (!check.Ok)
                warning = T.Get("st_problem");
            else if (!File.Exists(Path.Combine(dir, "DDraw.dll")) || !File.Exists(Path.Combine(dir, "dsound.dll")))
                warning = T.Get("st_notinstalled");
            else
                warning = "";
            gameState.Text = !check.Ok ? T.Get("info_untested") : check.Tested ? T.Get("info_tested") : T.Get("info_untested");
            gameState.ForeColor = check.Ok && check.Tested ? Theme.TextDim : Theme.Warn;
            ShowWarning();
        }

        void ShowWarning()
        {
            statusTimer.Stop();
            status.Text = warning;
            status.ForeColor = Theme.Warn;
        }

        void SetStatus(string text, Color color)
        {
            status.Text = text;
            status.ForeColor = color;
            statusTimer.Stop();
            statusTimer.Start();
        }

        public void Snapshot(string folder)
        {
            Directory.CreateDirectory(folder);
            string[] names = { "graphics", "sound", "mouse", "keys", "game", "about" };
            for (int i = 0; i < pages.Count; i++)
            {
                ShowPage(i);
                Refresh();
                // only the window's content, without the Windows title bar and border (screenshots for GitHub / the website)
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    var origin = PointToScreen(Point.Empty);
                    var client = new Rectangle(origin.X - Left, origin.Y - Top, ClientSize.Width, ClientSize.Height);
                    using (var c = bmp.Clone(client, bmp.PixelFormat))
                        c.Save(Path.Combine(folder, "launcher_" + names[i] + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            Close();
        }

    }

    class Choice
    {
        public readonly string Value, Label;
        public Choice(string value, string label) { Value = value; Label = label; }
        public override string ToString() { return Label; }
    }
}
