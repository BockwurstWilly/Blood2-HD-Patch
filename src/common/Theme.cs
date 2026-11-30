using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Blood2HD
{
    /// <summary>
    /// Software as it looked in 1998, dressed for the Cabal: Windows 98 bevels, group frames and tick boxes
    /// in soot, rust and dried blood. Shared by launcher and setup.
    /// </summary>
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(27, 21, 19);         // window and pages
        public static readonly Color Panel = Back;
        public static readonly Color Face = Color.FromArgb(42, 34, 32);         // button face
        public static readonly Color FaceHover = Color.FromArgb(52, 42, 39);
        public static readonly Color Light = Color.FromArgb(138, 116, 104);     // bevel highlight
        public static readonly Color Mid = Color.FromArgb(94, 78, 72);          // inner highlight, etched line
        public static readonly Color Shade = Color.FromArgb(18, 13, 12);        // inner shadow
        public static readonly Color Field = Color.FromArgb(13, 9, 9);          // lists, combo boxes, text fields
        public static readonly Color PanelLight = Field;
        public static readonly Color Border = Mid;
        public static readonly Color Text = Color.FromArgb(217, 204, 180);
        public static readonly Color TextDim = Color.FromArgb(154, 138, 118);
        public static readonly Color TextOff = Color.FromArgb(106, 92, 85);
        public static readonly Color Accent = Color.FromArgb(110, 11, 16);      // default button
        public static readonly Color AccentDark = Color.FromArgb(78, 10, 14);   // selected page, selection
        public static readonly Color AccentLight = Color.FromArgb(224, 53, 61); // values
        public static readonly Color Brass = Color.FromArgb(230, 214, 173);     // group titles
        public static readonly Color Good = Color.FromArgb(128, 184, 120);
        public static readonly Color Warn = Color.FromArgb(214, 160, 60);

        public const string Credits = "Made by BockwurstWilly using Claude";

        // the largest window (the launcher: 884 x 710 with its own title bar) has to fit the screen's work area
        const float TallestForm = 712, WidestForm = 900;

        static float Dpi()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
                return g.DpiX / 96f;
        }

        static float GetFit()
        {
            try
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                // tests: BLOOD2HD_WORKAREA=1280x690 pretends a smaller screen (in screen pixels)
                var fake = Environment.GetEnvironmentVariable("BLOOD2HD_WORKAREA");
                int fw, fh;
                var parts = (fake ?? "").Split('x');
                if (parts.Length == 2 && int.TryParse(parts[0], out fw) && int.TryParse(parts[1], out fh))
                    wa = new Rectangle(0, 0, fw, fh);
                float d = Dpi();
                float fit = Math.Min((wa.Height - 8) / (TallestForm * d), (wa.Width - 8) / (WidestForm * d));
                return Math.Max(0.7f, Math.Min(1f, fit));
            }
            catch (Exception)
            {
                return 1f;
            }
        }

        /// <summary>
        /// Below 1 on screens too small for the window at the system's scaling (a 1080p laptop at 150 %,
        /// 1366 x 768): fonts and layout both shrink by it, so everything stays in proportion.
        /// </summary>
        public static readonly float Fit = GetFit();

        // Tahoma: the face of Windows 98 dialogs, on every Windows since
        public static readonly Font Body = new Font("Tahoma", 9.75f * Fit);
        public static readonly Font Small = new Font("Tahoma", 8.25f * Fit);
        public static readonly Font Bold = new Font("Tahoma", 9.75f * Fit, FontStyle.Bold);

        /// <summary>A font size in points for this screen (see Fit).</summary>
        public static float Pt(float size) { return size * Fit; }

        /// <summary>Serif display face for dialog titles.</summary>
        public static Font Display(float size, FontStyle style = FontStyle.Bold)
        {
            size *= Fit;
            foreach (var name in new[] { "Palatino Linotype", "Book Antiqua", "Georgia" })
            {
                using (var probe = new Font(name, size, style))
                    if (probe.Name == name)
                        return new Font(name, size, style);
            }
            return new Font(FontFamily.GenericSerif, size, style);
        }

        public static Label Label(string text, Font font = null, Color? color = null)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = font ?? Body,
                ForeColor = color ?? Text,
                BackColor = Color.Transparent,
                UseMnemonic = false,
            };
        }

        public static ComboBox Combo(int width)
        {
            return new RetroCombo { Width = width };
        }

        /// <summary>Screen DPI / 96 (times Fit): layouts are written for 96 DPI and scaled once after building.</summary>
        public static readonly float Scale = Dpi() * Fit;

        /// <summary>A size measured on screen (fonts are already DPI-sized) in 96-DPI layout units.</summary>
        public static int Unscaled(int px) { return (int)Math.Ceiling(px / Scale); }

        /// <summary>
        /// Height in 96-DPI layout units of a wrapping label laid out width units wide. PreferredHeight
        /// can't be used before the layout is scaled: the font is DPI-sized already but MaximumSize isn't
        /// yet, so it wraps into too many lines (too much space at 150 % and more).
        /// </summary>
        public static int TextHeight(Label l, int width)
        {
            var sz = TextRenderer.MeasureText(l.Text, l.Font, new Size(S(width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return Unscaled(sz.Height);
        }

        /// <summary>A 96-DPI layout value in screen pixels, for painting.</summary>
        public static int S(float v) { return (int)Math.Round(v * Scale); }

        public static CheckBox Check(string text)
        {
            return new RetroCheck { Text = text, Font = Body, ForeColor = Text, BackColor = Panel };
        }

        public static RetroButton Button(string text, bool primary = false)
        {
            return new RetroButton { Text = text, Primary = primary, Font = primary ? Bold : Body };
        }

        /// <summary>
        /// Layouts are written in 96-DPI pixels. Fonts (in points) already follow the system DPI, so only
        /// bounds need scaling; done once, explicitly, after the form is built.
        /// </summary>
        public static void ScaleToDpi(Form form)
        {
            if (Math.Abs(Scale - 1f) > 0.005f)
                form.Scale(new SizeF(Scale, Scale));
        }

        static readonly Dictionary<string, Image> images = new Dictionary<string, Image>();

        /// <summary>An image embedded in the executable (res/...), or null. Loaded once, kept for the run.</summary>
        public static Image Res(string name)
        {
            Image img;
            if (images.TryGetValue(name, out img))
                return img;
            var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("res/" + name);
            img = s == null ? null : Image.FromStream(s);
            images[name] = img;
            return img;
        }

        /// <summary>An embedded image as a control, or null.</summary>
        public static Control Logo(Rectangle bounds, Color back, string name)
        {
            var img = Res(name);
            return img == null ? null : new ImageBox(img) { Bounds = bounds, BackColor = back };
        }

        public static Label CreditsLabel(Point location)
        {
            var l = Label(Credits, Small, TextDim);
            l.Location = location;
            return l;
        }

        // ---- Windows 98 edges, in screen pixels -------------------------------------------------------

        /// <summary>Two-pixel 3D edge: raised (buttons) or sunken (fields, pressed buttons).</summary>
        public static void Bevel(Graphics g, Rectangle r, bool raised)
        {
            Color outerTL = raised ? Light : Color.Black, outerBR = raised ? Color.Black : Light;
            Color innerTL = raised ? Mid : Shade, innerBR = raised ? Shade : Color.FromArgb(62, 51, 47);
            Edge(g, r, outerTL, outerBR);
            r.Inflate(-1, -1);
            Edge(g, r, innerTL, innerBR);
        }

        static void Edge(Graphics g, Rectangle r, Color tl, Color br)
        {
            using (var p = new Pen(tl))
            {
                g.DrawLine(p, r.Left, r.Top, r.Right - 1, r.Top);
                g.DrawLine(p, r.Left, r.Top, r.Left, r.Bottom - 1);
            }
            using (var p = new Pen(br))
            {
                g.DrawLine(p, r.Left, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
                g.DrawLine(p, r.Right - 1, r.Top, r.Right - 1, r.Bottom - 1);
            }
        }

        /// <summary>An etched line (dark, light below/right): separators.</summary>
        public static void Etch(Graphics g, int x0, int y0, int x1, int y1)
        {
            using (var dark = new Pen(Color.Black))
            using (var light = new Pen(Mid))
            {
                g.DrawLine(dark, x0, y0, x1, y1);
                if (y0 == y1) g.DrawLine(light, x0, y0 + 1, x1, y1 + 1);
                else g.DrawLine(light, x0 + 1, y0, x1 + 1, y1);
            }
        }

        /// <summary>A group frame with its title in the top edge (the 1998 "group box").</summary>
        public static void Group(Graphics g, Rectangle r, string title)
        {
            var ts = TextRenderer.MeasureText(title, Bold, Size.Empty, TextFormatFlags.NoPrefix);
            int top = r.Top + ts.Height / 2;
            var box = new Rectangle(r.Left, top, r.Width - 1, r.Bottom - top - 1);
            using (var dark = new Pen(Color.Black))
            using (var light = new Pen(Mid))
            {
                g.DrawRectangle(light, box.X + 1, box.Y + 1, box.Width, box.Height);
                g.DrawRectangle(dark, box);
            }
            var tr = new Rectangle(r.Left + S(10), r.Top, ts.Width + S(8), ts.Height);
            using (var b = new SolidBrush(Back))
                g.FillRectangle(b, tr);
            TextRenderer.DrawText(g, title, Bold, new Point(tr.Left + S(4), tr.Top), Brass, TextFormatFlags.NoPrefix);
        }

        /// <summary>The dotted focus rectangle of the time.</summary>
        public static void FocusRect(Graphics g, Rectangle r)
        {
            using (var p = new Pen(Text) { DashStyle = DashStyle.Dot })
                g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }
    }

    /// <summary>
    /// A window with a 1998 frame of its own: blood-red caption bar with icon, title and buttons, a raised
    /// edge around it. The form is laid out in its client area as usual; ApplyFrame then wraps it.
    /// </summary>
    class RetroForm : Form
    {
        public const int Edge = 3, CaptionH = 24;
        readonly RetroButton btnMin = new RetroButton { Glyph = RetroButton.GlyphMin, TabStop = false };
        readonly RetroButton btnClose = new RetroButton { Glyph = RetroButton.GlyphClose, TabStop = false };
        bool active = true;

        protected RetroForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        // minimize from the taskbar and Alt+Space work without a Windows frame
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x00020000 | 0x00080000;   // WS_MINIMIZEBOX | WS_SYSMENU
                return cp;
            }
        }

        /// <summary>Moves everything built so far into a body below the caption (call before ScaleToDpi).</summary>
        protected void ApplyFrame()
        {
            var body = new Panel { Bounds = new Rectangle(Edge, Edge + CaptionH, ClientSize.Width, ClientSize.Height), BackColor = BackColor };
            var list = new List<Control>();
            foreach (Control c in Controls)
                list.Add(c);
            foreach (var c in list)
            {
                Controls.Remove(c);
                body.Controls.Add(c);
            }
            ClientSize = new Size(ClientSize.Width + 2 * Edge, ClientSize.Height + 2 * Edge + CaptionH);
            Controls.Add(body);
            btnClose.Bounds = new Rectangle(ClientSize.Width - Edge - 3 - 20, Edge + 3, 20, 18);
            btnMin.Bounds = new Rectangle(btnClose.Left - 2 - 20, Edge + 3, 20, 18);
            btnClose.Click += (o, e) => Close();
            btnMin.Click += (o, e) => WindowState = FormWindowState.Minimized;
            Controls.Add(btnClose);
            Controls.Add(btnMin);
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnActivated(EventArgs e) { active = true; Invalidate(); base.OnActivated(e); }
        protected override void OnDeactivate(EventArgs e) { active = false; Invalidate(); base.OnDeactivate(e); }

        Rectangle Caption { get { return new Rectangle(Theme.S(Edge), Theme.S(Edge), ClientSize.Width - 2 * Theme.S(Edge), Theme.S(CaptionH)); } }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            // drag the window by its caption
            if (e.Button == MouseButtons.Left && Caption.Contains(e.Location))
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);   // WM_NCLBUTTONDOWN, HTCAPTION
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(BackColor))
                g.FillRectangle(b, ClientRectangle);
            Theme.Bevel(g, ClientRectangle, true);
            var cap = Caption;
            using (var b = new LinearGradientBrush(cap,
                active ? Color.FromArgb(106, 10, 16) : Color.FromArgb(60, 48, 44),
                active ? Color.FromArgb(20, 2, 3) : Color.FromArgb(28, 22, 20), LinearGradientMode.Horizontal))
                g.FillRectangle(b, cap);
            int x = cap.Left + Theme.S(4);
            var icon = Theme.Res("icon.png");
            if (icon != null)
            {
                int s = Theme.S(16);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, x, cap.Top + (cap.Height - s) / 2, s, s);
                x += s + Theme.S(6);
            }
            TextRenderer.DrawText(g, Text, Theme.Bold, new Rectangle(x, cap.Top, cap.Width - x - Theme.S(50), cap.Height),
                active ? Color.FromArgb(255, 242, 214) : Theme.TextDim, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>A Windows 98 push button: raised, sunken while pressed, dotted focus, optional icon.</summary>
    class RetroButton : Control
    {
        public const int GlyphNone = 0, GlyphMin = 1, GlyphClose = 2;
        bool hover, down;
        bool selected;
        public bool Primary;
        public int Glyph;
        public Image Image { get; set; }

        /// <summary>Stays pressed in (the selected page in the launcher's navigation).</summary>
        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        public RetroButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            Size = new Size(120, 32);
            ForeColor = Theme.Text;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
                OnClick(EventArgs.Empty);
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            bool sunk = down || selected;
            Color face = selected ? Theme.AccentDark : Primary && Enabled ? Theme.Accent : hover && Enabled ? Theme.FaceHover : Theme.Face;
            using (var b = new SolidBrush(face))
                g.FillRectangle(b, r);
            if (Primary)
            {
                // the default button: an extra black frame around the bevel
                using (var p = new Pen(Color.Black))
                    g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                r.Inflate(-1, -1);
            }
            Theme.Bevel(g, r, !sunk);
            int shift = sunk ? 1 : 0;
            var inner = new Rectangle(r.X + 2 + shift, r.Y + 2 + shift, r.Width - 4, r.Height - 4);
            Color fore = !Enabled ? Theme.TextOff : selected || Primary ? Color.FromArgb(255, 242, 214) : Theme.Text;

            if (Glyph != GlyphNone)
            {
                PaintGlyph(g, inner, fore);
                return;
            }
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            var tr = inner;
            if (Image != null)
            {
                int s = Theme.S(24);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Image, inner.Left + Theme.S(8), inner.Top + (inner.Height - s) / 2, s, s);
                tr = new Rectangle(inner.Left + Theme.S(8) + s + Theme.S(10), inner.Top, inner.Right - inner.Left - s - Theme.S(18), inner.Height);
            }
            else
            {
                flags |= TextFormatFlags.HorizontalCenter;
            }
            TextRenderer.DrawText(g, Text, Font, tr, fore, flags);
            if (Focused && ShowFocusCues)
                Theme.FocusRect(g, new Rectangle(inner.X + 2, inner.Y + 2, inner.Width - 4, inner.Height - 4));
        }

        void PaintGlyph(Graphics g, Rectangle r, Color c)
        {
            int u = Math.Max(1, Theme.S(1));
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
            using (var b = new SolidBrush(c))
            {
                if (Glyph == GlyphMin)
                {
                    g.FillRectangle(b, cx - 3 * u, cy + 2 * u, 6 * u, 2 * u);
                    return;
                }
                using (var p = new Pen(c, 2 * u))
                {
                    g.DrawLine(p, cx - 3 * u, cy - 3 * u, cx + 3 * u, cy + 3 * u);
                    g.DrawLine(p, cx + 3 * u, cy - 3 * u, cx - 3 * u, cy + 3 * u);
                }
            }
        }
    }

    /// <summary>Image scaled with high-quality bicubic filtering (PictureBox scales crudely). The image is shared, not owned.</summary>
    class ImageBox : Control
    {
        readonly Image image;

        public ImageBox(Image image)
        {
            this.image = image;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(BackColor))
                g.FillRectangle(b, ClientRectangle);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float scale = Math.Min((float)Width / image.Width, (float)Height / image.Height);
            float w = image.Width * scale, h = image.Height * scale;
            g.DrawImage(image, (Width - w) / 2, (Height - h) / 2, w, h);
        }
    }

    /// <summary>The 1998 tick box: a sunken field with a bone-coloured tick.</summary>
    class RetroCheck : CheckBox
    {
        public RetroCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            AutoSize = false;
            Cursor = Cursors.Hand;
        }

        int Box { get { return Math.Max(13, Font.Height - Theme.S(2)); } }

        protected override void OnParentChanged(EventArgs e) { if (Parent != null) BackColor = Parent.BackColor; base.OnParentChanged(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        // the size follows the (already DPI-sized) font; DPI scaling must only move the box
        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            base.ScaleControl(factor, specified & BoundsSpecified.Location);
        }

        protected override void OnTextChanged(EventArgs e) { FitSize(); base.OnTextChanged(e); }
        protected override void OnFontChanged(EventArgs e) { FitSize(); base.OnFontChanged(e); }

        void FitSize()
        {
            var t = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix);
            Size = new Size(Box + 10 + t.Width + 6, Math.Max(Box, t.Height) + 6);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(BackColor))
                g.FillRectangle(bg, ClientRectangle);
            int y = (Height - Box) / 2;
            var r = new Rectangle(1, y, Box, Box);
            using (var b = new SolidBrush(Enabled ? Theme.Field : Theme.Face))
                g.FillRectangle(b, r);
            Theme.Bevel(g, r, false);
            if (Checked)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = new Pen(Enabled ? Theme.Text : Theme.TextOff, Math.Max(2f, Box / 7f)))
                {
                    g.DrawLines(p, new[]
                    {
                        new PointF(r.Left + r.Width * 0.24f, r.Top + r.Height * 0.50f),
                        new PointF(r.Left + r.Width * 0.43f, r.Top + r.Height * 0.70f),
                        new PointF(r.Left + r.Width * 0.78f, r.Top + r.Height * 0.30f),
                    });
                }
                g.SmoothingMode = SmoothingMode.Default;
            }
            var ts = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix);
            var tp = new Point(Box + 10, (Height - ts.Height) / 2);
            TextRenderer.DrawText(g, Text, Font, tp, Enabled ? ForeColor : Theme.TextOff, TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues)
                Theme.FocusRect(g, new Rectangle(tp.X - 2, tp.Y - 1, ts.Width + 4, ts.Height + 2));
        }
    }

    /// <summary>
    /// Drop-down list in a sunken field with a raised arrow button. The items are drawn by hand (with visual
    /// styles a DropDownList stays white), the edge and the button are painted over the stock ones.
    /// </summary>
    class RetroCombo : ComboBox
    {
        public RetroCombo()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Field;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = Theme.Body.Height + 8;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool face = (e.State & DrawItemState.ComboBoxEdit) != 0;
            bool sel = (e.State & DrawItemState.Selected) != 0 && !face;
            using (var b = new SolidBrush(sel ? Theme.AccentDark : Theme.Field))
                e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font,
                    new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height),
                    Enabled ? (sel ? Color.FromArgb(255, 242, 214) : Theme.Text) : Theme.TextOff,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            base.OnDrawItem(e);
        }

        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F)   // WM_PAINT: our edge and button over the flat stock ones
                using (var g = CreateGraphics())
                    PaintFrame(g);
            else if (m.Msg == 0x0317 && m.WParam != IntPtr.Zero)   // WM_PRINT (DrawToBitmap, /snapshot)
                using (var g = Graphics.FromHdc(m.WParam))
                    PaintFrame(g);
        }

        void PaintFrame(Graphics g)
        {
            var r = new Rectangle(0, 0, Width, Height);
            using (var p = new Pen(Theme.Field, 2))
                g.DrawRectangle(p, 1, 1, Width - 2, Height - 2);
            Theme.Bevel(g, r, false);
            int bw = SystemInformation.VerticalScrollBarWidth;
            var btn = new Rectangle(Width - 2 - bw, 2, bw, Height - 4);
            using (var b = new SolidBrush(Theme.Face))
                g.FillRectangle(b, btn);
            Theme.Bevel(g, btn, !DroppedDown);
            int cx = btn.Left + btn.Width / 2 + (DroppedDown ? 1 : 0), cy = btn.Top + btn.Height / 2 + (DroppedDown ? 1 : 0);
            int a = Math.Max(3, Theme.S(4));
            using (var b = new SolidBrush(Enabled ? Theme.Text : Theme.TextOff))
                g.FillPolygon(b, new[] { new Point(cx - a, cy - a / 2), new Point(cx + a + 1, cy - a / 2), new Point(cx, cy + a / 2 + 1) });
            if (Focused && ShowFocusCues)
                Theme.FocusRect(g, new Rectangle(4, 4, btn.Left - 6, Height - 8));
        }
    }

    /// <summary>
    /// One settings row (label left, control right). The row with the focus is marked with a red bar; the
    /// controls inside take over its background.
    /// </summary>
    class RowPanel : Panel
    {
        public static readonly Color Lit = Color.FromArgb(36, 28, 26);
        bool lit;

        public RowPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Theme.Panel;
        }

        protected override void OnEnter(EventArgs e) { SetLit(true); base.OnEnter(e); }
        protected override void OnLeave(EventArgs e) { SetLit(false); base.OnLeave(e); }

        void SetLit(bool on)
        {
            lit = on;
            BackColor = on ? Lit : Theme.Panel;
            foreach (Control c in Controls)
                if (c is RetroSlider || c is RetroCheck)
                    c.BackColor = BackColor;
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var b = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(b, ClientRectangle);
            if (lit)
                using (var b = new SolidBrush(Theme.AccentLight))
                    e.Graphics.FillRectangle(b, 0, 0, Theme.S(3), Height);
        }
    }

    /// <summary>The 1998 track bar: a sunken groove and a raised thumb.</summary>
    class RetroSlider : Control
    {
        int value, minimum, maximum = 100;
        bool dragging;
        public event EventHandler ValueChanged;

        public RetroSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            Size = new Size(260, 28);
            BackColor = Theme.Panel;
            TabStop = true;
        }

        public int Minimum { get { return minimum; } set { minimum = value; Value = this.value; } }
        public int Maximum { get { return maximum; } set { maximum = value; Value = this.value; } }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(minimum, Math.Min(maximum, value));
                if (v == this.value)
                    return;
                this.value = v;
                Invalidate();
                if (ValueChanged != null)
                    ValueChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnParentChanged(EventArgs e) { if (Parent != null) BackColor = Parent.BackColor; base.OnParentChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        int ThumbW { get { return Theme.S(11); } }
        int Track0 { get { return ThumbW / 2 + 2; } }
        int Track1 { get { return Width - ThumbW / 2 - 3; } }

        void SetFromX(int x)
        {
            float t = (float)(x - Track0) / (Track1 - Track0);
            Value = minimum + (int)Math.Round(t * (maximum - minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); dragging = true; SetFromX(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) Value--;
            if (e.KeyCode == Keys.Right) Value++;
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(BackColor))
                g.FillRectangle(bg, ClientRectangle);
            int cy = Height / 2;
            var groove = new Rectangle(Track0 - 2, cy - 2, Track1 - Track0 + 4, 4);
            using (var b = new SolidBrush(Theme.Field))
                g.FillRectangle(b, groove);
            Theme.Bevel(g, groove, false);
            float t = maximum == minimum ? 0 : (float)(value - minimum) / (maximum - minimum);
            int x = Track0 + (int)(t * (Track1 - Track0));
            int th = Math.Min(Height - 2, Theme.S(21));
            var thumb = new Rectangle(x - ThumbW / 2, cy - th / 2, ThumbW, th);
            using (var b = new SolidBrush(Enabled ? Theme.Face : Theme.Back))
                g.FillRectangle(b, thumb);
            if (Enabled)
                Theme.Bevel(g, thumb, true);
            else
                using (var p = new Pen(Theme.Mid))
                    g.DrawRectangle(p, thumb.X, thumb.Y, thumb.Width - 1, thumb.Height - 1);
            if (Focused && ShowFocusCues)
                Theme.FocusRect(g, ClientRectangle);
        }
    }
}
