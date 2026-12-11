// PC Cleaner - main window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PcCleaner
{
    // ------------------------------------------------------------ design system
    // One place for colours, type sizes and the custom-drawn controls, so every screen looks the same.
    static class Ui
    {
        // The palette follows the open-source file manager "rustyfiles": Windows 11 Fluent surfaces with soft corners,
        // one quiet content card on the window colour, calm secondary text, and the user's own Windows accent colour.
        // Light or dark follows the Windows setting (start with --dark or --light to force one).
        public static readonly bool Dark;
        public static readonly Color Bg, Surface, Tile, TileHover, Border, Text, Text2, Text3, Hover, Pressed, NavActive,
            Accent, Info, InfoBg, Success, SuccessBg, Warn, WarnBg, Danger;
        // type scale: 9 / 10 / 10 semibold / 12 semibold / 17 / 28
        public static readonly Font Small = new Font("Segoe UI", 9f), Body = new Font("Segoe UI", 10f),
            Strong = new Font("Segoe UI Semibold", 10f), Title = new Font("Segoe UI Semibold", 12f),
            Head = new Font("Segoe UI Semibold", 17f), Display = new Font("Segoe UI Semibold", 28f),
            Icon = new Font("Segoe MDL2 Assets", 11f), IconSmall = new Font("Segoe MDL2 Assets", 8f);
        public const int Radius = 8, RadiusSmall = 6;   // cards / buttons
        public static readonly float K = 1f;            // screen scale (1 = 96 dpi)

        static Ui()
        {
            bool dark = false;
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                dark = v is int && (int)v == 0;
            }
            catch { }
            foreach (string a in Environment.GetCommandLineArgs())
            {
                if (a == "--dark") dark = true;
                if (a == "--light") dark = false;
            }
            Dark = dark;
            Color sys = SystemAccent();
            if (!dark)
            {
                Bg = Hex(0xF3F3F3); Surface = Hex(0xF9F9F9); Tile = Hex(0xFFFFFF); TileHover = Hex(0xF6F6F6);
                Border = Hex(0xE2E2E2); Text = Hex(0x1A1A1A); Text2 = Hex(0x5E5E5E); Text3 = Hex(0x8A8A8A);
                Hover = Hex(0xE9E9E9); Pressed = Hex(0xE2E2E2); NavActive = Hex(0xFBFBFB);
                Accent = sys;
                for (int i = 0; i < 14 && Lum(Accent) > 0.18; i++) Accent = Mix(Accent, Color.Black, 0.1);   // white text stays readable on it
                Info = Hex(0x005FB8); InfoBg = Hex(0xEAF2FB);
                Success = Hex(0x0F7B0F); SuccessBg = Hex(0xDFF6DD);
                Warn = Hex(0x8A5A00); WarnBg = Hex(0xFFF4CE);
                Danger = Hex(0xC42B1C);
            }
            else
            {
                Bg = Hex(0x202020); Surface = Hex(0x1B1B1B); Tile = Hex(0x272727); TileHover = Hex(0x2F2F2F);
                Border = Hex(0x343434); Text = Hex(0xF1F1F1); Text2 = Hex(0xB8B8B8); Text3 = Hex(0x858585);
                Hover = Hex(0x2D2D2D); Pressed = Hex(0x363636); NavActive = Hex(0x2D2D2D);
                Accent = sys;
                for (int i = 0; i < 14 && Lum(Accent) < 0.45; i++) Accent = Mix(Accent, Color.White, 0.12);  // dark text stays readable on it
                Info = Hex(0x60CDFF); InfoBg = Hex(0x1A2733);
                Success = Hex(0x6CCB5F); SuccessBg = Hex(0x1E2D1E);
                Warn = Hex(0xF2C661); WarnBg = Hex(0x332B12);
                Danger = Hex(0xFF99A4);
            }
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) K = g.DpiX / 96f; } catch { }
        }

        public static Color Hex(int v) { return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255); }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // Text colour that is readable on a filled button of this colour.
        public static Color On(Color fill) { return Lum(fill) > 0.36 ? Hex(0x1A1A1A) : Color.White; }

        // The colour the user picked in Windows (Settings > Personalisation > Colours), like Windows' own apps use.
        static Color SystemAccent()
        {
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
                if (v is int) { int n = (int)v; return Color.FromArgb(n & 0xFF, (n >> 8) & 0xFF, (n >> 16) & 0xFF); }
            }
            catch { }
            return Hex(0x005FB8);
        }

        static double Lin(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        static double Lum(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }

        public static Color Darker(Color c, int by)
        {
            return Color.FromArgb(Math.Max(0, c.R - by), Math.Max(0, c.G - by), Math.Max(0, c.B - by));
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            int d = Math.Max(2, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---- Windows' own controls (lists, tree, title bar) in the same theme
        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Explorer's look for a list or tree (soft selection, dark scroll bars in the dark theme).
        public static void Themed(Control c)
        {
            EventHandler set = delegate { try { SetWindowTheme(c.Handle, Dark ? (c is ListView && ((ListView)c).CheckBoxes ? "DarkMode_ItemsView" : "DarkMode_Explorer") : "Explorer", null); } catch { } };
            c.HandleCreated += set;
            if (c.IsHandleCreated) set(c, EventArgs.Empty);
        }

        // The title bar wears the window colour, so the window reads as one piece (Windows 11; older Windows ignores it).
        public static void TitleBar(Form f)
        {
            EventHandler set = delegate
            {
                try
                {
                    int on = Dark ? 1 : 0;
                    DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
                    int back = Bg.R | (Bg.G << 8) | (Bg.B << 16), fore = Text.R | (Text.G << 8) | (Text.B << 16);
                    DwmSetWindowAttribute(f.Handle, 35, ref back, 4);
                    DwmSetWindowAttribute(f.Handle, 36, ref fore, 4);
                }
                catch { }
            };
            f.HandleCreated += set;
            if (f.IsHandleCreated) set(f, EventArgs.Empty);
        }

        // An image list that is only there to make list rows 30 px high (like a file manager's rows).
        public static ImageList RowImages(int width)
        {
            ImageList l = new ImageList();
            l.ColorDepth = ColorDepth.Depth32Bit;
            l.ImageSize = new Size(width, (int)(26 * K));
            return l;
        }

        // File-manager look for a details list: no frame, flat quiet column heads with one divider under them,
        // and the last column always reaches the right edge.
        public static void StyleList(FlatList lv)
        {
            lv.BorderStyle = BorderStyle.None;
            lv.BackColor = Surface;
            lv.ForeColor = Text;
            Themed(lv);

            ColumnHeader last = null; int want = 0; bool fitting = false;
            Action fit = delegate
            {
                if (fitting || lv.Columns.Count == 0 || !lv.IsHandleCreated) return;
                ColumnHeader l = lv.Columns[lv.Columns.Count - 1];
                if (l != last) { last = l; want = l.Width; }
                int others = 0;
                for (int i = 0; i < lv.Columns.Count - 1; i++) others += lv.Columns[i].Width;
                int w = Math.Max(want, lv.ClientSize.Width - others);
                if (l.Width == w) return;
                fitting = true;
                try { l.Width = w; } finally { fitting = false; }
            };
            lv.Resize += delegate { fit(); };
            lv.HandleCreated += delegate { fit(); };
            lv.ColumnWidthChanged += delegate(object s, ColumnWidthChangedEventArgs e)
            {
                if (fitting) return;
                if (last != null && e.ColumnIndex == lv.Columns.Count - 1) want = Math.Min(last.Width, want);
                fit();
            };
        }
    }

    enum BtnKind { Primary, Ghost }

    // Rounded button with clear normal / hover / pressed / focus / disabled looks.
    class Btn : Button
    {
        public BtnKind Kind = BtnKind.Ghost;
        public Color Fill = Ui.Accent;
        bool hover, down;

        public Btn()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Surface);
            if (Width < 8 || Height < 8) return;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color back = Parent != null ? Parent.BackColor : Ui.Surface;
            Color fill, border, text;
            if (!Enabled) { fill = Ui.Mix(back, Ui.Text, 0.06); border = fill; text = Ui.Text3; }
            else if (Kind == BtnKind.Primary)
            {
                fill = down ? Ui.Mix(Fill, back, 0.28) : hover ? Ui.Mix(Fill, back, 0.14) : Fill;
                border = fill; text = Ui.On(Fill);
            }
            else
            {
                fill = down ? Ui.Pressed : hover ? Ui.TileHover : Ui.Tile;
                border = Ui.Mix(Ui.Border, Ui.Text, 0.10); text = Ui.Text;
            }
            using (GraphicsPath p = Ui.Round(r, Ui.RadiusSmall))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen pen = new Pen(border))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            if (Focused && ShowFocusCues && Enabled)
            {
                using (Pen fp = new Pen(text))
                using (GraphicsPath p2 = Ui.Round(Rectangle.Inflate(r, -3, -3), 4))
                {
                    fp.DashStyle = DashStyle.Dot;
                    g.DrawPath(fp, p2);
                }
            }
            TextRenderer.DrawText(g, Text, Font, r, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // Rounded container: groups things that belong together.
    class Card : Panel
    {
        public Color BorderColor = Ui.Border;

        public Card()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Bg);
            if (Width < 24 || Height < 24) return;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Ui.Round(r, Ui.Radius))
            using (SolidBrush b = new SolidBrush(BackColor))
            using (Pen pen = new Pen(BorderColor))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
        }
    }

    // How full the drive is: accent = fine, amber = getting full, red = almost full.
    class UsageBar : Control
    {
        int v;
        public int Value { get { return v; } set { v = Math.Max(0, Math.Min(100, value)); Invalidate(); } }

        public UsageBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Surface);
            if (Width < Height * 2 || Height < 4) return;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Ui.Round(r, Height))
            using (SolidBrush b = new SolidBrush(Ui.Pressed))
                g.FillPath(b, p);
            int w = Math.Max(Height, (Width - 1) * v / 100);
            if (v <= 0) return;
            Color c = v >= 90 ? Ui.Danger : v >= 75 ? (Ui.Dark ? Ui.Warn : Color.FromArgb(202, 133, 0)) : Ui.Accent;
            using (GraphicsPath p = Ui.Round(new Rectangle(0, 0, w, Height - 1), Height))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }
    }

    // One line of the left menu: icon + name. The open page sits in a soft capsule (as in the rustyfiles sidebar).
    class NavItem : Control
    {
        public string Glyph = "";
        public bool Selected;
        bool hover;

        public NavItem()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Dock = DockStyle.Top;
            Height = 38;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Bg);
            float k = g.DpiX / 96f;
            Rectangle r = new Rectangle((int)(8 * k), (int)(2 * k), Width - (int)(16 * k) - 1, Height - (int)(4 * k) - 1);
            if (r.Width < 20 || r.Height < 10) return;
            if (Selected || hover)
                using (GraphicsPath p = Ui.Round(r, r.Height))
                using (SolidBrush b = new SolidBrush(Selected ? Ui.NavActive : Ui.Hover))
                using (Pen pen = new Pen(Selected ? Ui.Mix(Ui.Border, Ui.Text, 0.12) : Ui.Hover))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
            if (Focused && ShowFocusCues)
                using (Pen fp = new Pen(Ui.Text))
                using (GraphicsPath p = Ui.Round(Rectangle.Inflate(r, -2, -2), r.Height))
                {
                    fp.DashStyle = DashStyle.Dot;
                    g.DrawPath(fp, p);
                }
            int iw = (int)(28 * k);
            Rectangle ir = new Rectangle(r.X + (int)(8 * k), r.Y, iw, r.Height);
            TextRenderer.DrawText(g, Glyph, Ui.Icon, ir, Selected ? Ui.Accent : Ui.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            Rectangle tr = new Rectangle(ir.Right + (int)(4 * k), r.Y, r.Right - ir.Right - (int)(12 * k), r.Height);
            TextRenderer.DrawText(g, Text, Ui.Body, tr, Ui.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // A capsule that shows the chosen value and opens a list (the drive picker; shaped like a file manager's address bar).
    class Pill : Control
    {
        public string Glyph = "";
        bool hover;

        public Pill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Bg);
            if (Width < 60 || Height < 12) return;
            float k = g.DpiX / 96f;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Ui.Round(r, r.Height))
            using (SolidBrush b = new SolidBrush(hover && Enabled ? Ui.TileHover : Ui.Tile))
            using (Pen pen = new Pen(Ui.Border))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            if (Focused && ShowFocusCues)
                using (Pen fp = new Pen(Ui.Text))
                using (GraphicsPath p = Ui.Round(Rectangle.Inflate(r, -3, -3), r.Height))
                {
                    fp.DashStyle = DashStyle.Dot;
                    g.DrawPath(fp, p);
                }
            int iw = (int)(30 * k);
            Rectangle ir = new Rectangle((int)(8 * k), 0, iw, Height);
            TextRenderer.DrawText(g, Glyph, Ui.Icon, ir, Ui.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            Rectangle cr = new Rectangle(Width - (int)(34 * k), 0, (int)(26 * k), Height);
            TextRenderer.DrawText(g, "", Ui.IconSmall, cr, Ui.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            Rectangle tr = new Rectangle(ir.Right + (int)(2 * k), 0, cr.Left - ir.Right - (int)(4 * k), Height);
            TextRenderer.DrawText(g, Text, Ui.Body, tr, Enabled ? Ui.Text : Ui.Text3, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // The pages of the window. The left menu picks the page, so the tab strip is not shown at all.
    class Pages : TabControl
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x1328 && !DesignMode) { m.Result = (IntPtr)1; return; }   // TCM_ADJUSTRECT: the page fills the whole control
            base.WndProc(ref m);
        }
    }

    // A details list whose column heads are drawn flat in the app's theme: quiet small text, one divider line under them.
    class FlatList : ListView
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct RECT { public int L, T, R, B; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct NMHDR { public IntPtr hwndFrom, idFrom; public int code; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct NMCUSTOMDRAW { public NMHDR hdr; public int dwDrawStage; public IntPtr hdc; public RECT rc; public IntPtr dwItemSpec; public int uItemState; public IntPtr lItemlParam; }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr h, out RECT r);

        public FlatList()
        {
            DoubleBuffered = true;   // no flicker, and no column lines through the rows
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x4E && m.LParam != IntPtr.Zero && IsHandleCreated)   // WM_NOTIFY
            {
                NMHDR h = (NMHDR)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(NMHDR));
                if (h.code == -12 && h.hwndFrom == SendMessage(Handle, 0x101F, IntPtr.Zero, IntPtr.Zero))   // NM_CUSTOMDRAW from the header
                {
                    NMCUSTOMDRAW cd = (NMCUSTOMDRAW)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(NMCUSTOMDRAW));
                    if (cd.dwDrawStage == 1) { m.Result = (IntPtr)(0x20 | 0x10); return; }   // tell me about every column, and when all are done
                    if (cd.dwDrawStage == 0x10001)
                    {
                        int col = (int)cd.dwItemSpec;
                        Rectangle r = Rectangle.FromLTRB(cd.rc.L, cd.rc.T, cd.rc.R, cd.rc.B);
                        using (Graphics g = Graphics.FromHdc(cd.hdc))
                        {
                            using (SolidBrush b = new SolidBrush(Ui.Surface)) g.FillRectangle(b, r);
                            using (Pen p = new Pen(Ui.Border)) g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
                            if (col >= 0 && col < Columns.Count)
                            {
                                TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                                                    (Columns[col].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
                                TextRenderer.DrawText(g, Columns[col].Text, Ui.Small, new Rectangle(r.X + 6, r.Y, r.Width - 12, r.Height), Ui.Text2, f);
                            }
                        }
                        m.Result = (IntPtr)4;   // drawn, skip the default look
                        return;
                    }
                    if (cd.dwDrawStage == 2)
                    {
                        // the empty part right of the last column
                        RECT hr; int used = 0;
                        foreach (ColumnHeader c in Columns) used += c.Width;
                        if (GetClientRect(h.hwndFrom, out hr) && hr.R > used)
                            using (Graphics g = Graphics.FromHdc(cd.hdc))
                            {
                                using (SolidBrush b = new SolidBrush(Ui.Surface)) g.FillRectangle(b, used, 0, hr.R - used, hr.B);
                                using (Pen p = new Pen(Ui.Border)) g.DrawLine(p, used, hr.B - 1, hr.R, hr.B - 1);
                            }
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            base.WndProc(ref m);
        }
    }

    // Menu colours in the app's theme.
    class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Ui.Tile; } }
        public override Color MenuBorder { get { return Ui.Mix(Ui.Border, Ui.Text, 0.12); } }
        public override Color MenuItemBorder { get { return Ui.Hover; } }
        public override Color MenuItemSelected { get { return Ui.Hover; } }
        public override Color ImageMarginGradientBegin { get { return Ui.Tile; } }
        public override Color ImageMarginGradientMiddle { get { return Ui.Tile; } }
        public override Color ImageMarginGradientEnd { get { return Ui.Tile; } }
    }

    // Squarified treemap: every box is one folder or file, its area is its share of the space, biggest first.
    // Click a folder box to go into it.
    class Treemap : Control
    {
        List<Row> rows = new List<Row>();
        RectangleF[] rects = new RectangleF[0];
        int hot = -1;
        long total;
        ToolTip tip = new ToolTip();
        public event Action<Row> Picked;
        public string EmptyText = "Scan a drive, then pick a folder on the left.";

        public Treemap()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Surface;
        }

        public void SetRows(List<Row> list)
        {
            rows = list.Where(r => r.Size > 0 && r.Type != "Link (skipped)").OrderByDescending(r => r.Size).Take(400).ToList();
            total = rows.Sum(r => r.Size);
            hot = -1;
            tip.SetToolTip(this, "");
            Arrange();
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        void Arrange()
        {
            int n = rows.Count;
            rects = new RectangleF[n];
            if (n == 0 || Width < 20 || Height < 20 || total <= 0) return;
            RectangleF free = new RectangleF(0, 0, Width, Height);
            double scale = (double)free.Width * free.Height / total;
            double[] a = new double[n];
            for (int i = 0; i < n; i++) a[i] = rows[i].Size * scale;
            int i0 = 0;
            while (i0 < n && free.Width > 0.5f && free.Height > 0.5f)
            {
                double side = Math.Min(free.Width, free.Height);
                int j = i0; double sum = 0, worst = double.MaxValue;
                // add boxes to this row while they keep getting more square
                while (j < n)
                {
                    double s = sum + a[j];
                    double w = Math.Max(side * side * a[i0] / (s * s), s * s / (side * side * Math.Max(a[j], 1e-9)));
                    if (j > i0 && w > worst) break;
                    sum = s; worst = w; j++;
                }
                float thick = (float)(sum / side);
                if (thick <= 0) break;
                if (free.Width >= free.Height)
                {
                    float y = free.Y;
                    for (int q = i0; q < j; q++) { float h = (float)(a[q] / thick); rects[q] = new RectangleF(free.X, y, thick, h); y += h; }
                    free = new RectangleF(free.X + thick, free.Y, free.Width - thick, free.Height);
                }
                else
                {
                    float x = free.X;
                    for (int q = i0; q < j; q++) { float w2 = (float)(a[q] / thick); rects[q] = new RectangleF(x, free.Y, w2, thick); x += w2; }
                    free = new RectangleF(free.X, free.Y + thick, free.Width, free.Height - thick);
                }
                i0 = j;
            }
        }

        static bool Is(string exts, string e) { return e.Length > 1 && exts.IndexOf(e + ".", StringComparison.Ordinal) >= 0; }

        // Colour says the kind of thing; the name inside the box and the tooltip say it in words too.
        static Color ColorOf(Row r)
        {
            int c = 0x8E8E93;
            if (r.IsDir) c = 0xF2B33D;
            else
            {
                string e = Path.GetExtension(r.Name).ToLowerInvariant();
                if (Is(".mp4.mkv.avi.mov.wmv.webm.m4v.mpg.", e)) c = 0xFF375F;
                else if (Is(".jpg.jpeg.png.gif.bmp.webp.heic.tif.tiff.psd.raw.", e)) c = 0xAF52DE;
                else if (Is(".mp3.wav.flac.m4a.aac.ogg.wma.", e)) c = 0xFF9F0A;
                else if (Is(".zip.7z.rar.tar.gz.iso.cab.wim.vhd.vhdx.", e)) c = 0xA2845E;
                else if (Is(".pdf.doc.docx.xls.xlsx.ppt.pptx.txt.csv.", e)) c = 0x0A84FF;
                else if (Is(".exe.dll.msi.sys.", e)) c = 0x5E5CE6;
            }
            return Ui.Mix(Ui.Surface, Ui.Hex(c), Ui.Dark ? 0.34 : 0.26);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (rows.Count == 0)
            {
                TextRenderer.DrawText(g, EmptyText, Ui.Body, ClientRectangle, Ui.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            float k = g.DpiX / 96f;
            int lineH = (int)(18 * k);
            for (int i = 0; i < rows.Count; i++)
            {
                RectangleF f = rects[i];
                if (f.Width < 3 || f.Height < 3) continue;
                Rectangle r = Rectangle.Round(f);
                r.Inflate(-1, -1);
                if (r.Width < 1 || r.Height < 1) continue;
                Color c = ColorOf(rows[i]);
                using (GraphicsPath gp = Ui.Round(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), 4))
                using (SolidBrush b = new SolidBrush(i == hot ? Ui.Mix(c, Ui.Text, 0.12) : c))
                using (Pen p = new Pen(i == hot ? Ui.Text2 : Ui.Mix(c, Ui.Text, 0.10)))
                {
                    g.FillPath(b, gp);
                    g.DrawPath(p, gp);
                }
                if (r.Width > 54 * k && r.Height > lineH + 4)
                {
                    Rectangle t = new Rectangle(r.X + 4, r.Y + 3, r.Width - 8, lineH);
                    TextRenderer.DrawText(g, rows[i].Name, rows[i].IsDir ? Ui.Strong : Ui.Small, t, Ui.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    if (r.Height > lineH * 2 + 6)
                    {
                        t.Y += lineH;
                        TextRenderer.DrawText(g, Fmt.Size(rows[i].Size), Ui.Small, t, Ui.Text2, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                    }
                }
            }
        }

        int Hit(Point p)
        {
            for (int i = 0; i < rects.Length; i++) if (rects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = Hit(e.Location);
            if (h == hot) return;
            hot = h;
            Cursor = h >= 0 && rows[h].IsDir ? Cursors.Hand : Cursors.Default;
            tip.SetToolTip(this, h < 0 ? "" : rows[h].Name + "\n" + Fmt.Size(rows[h].Size) + "   (" + (100.0 * rows[h].Size / total).ToString("0.#") + " % of this folder)" +
                                             (rows[h].IsDir ? "\nClick to go into this folder" : ""));
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hot != -1) { hot = -1; Invalidate(); } }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int h = Hit(e.Location);
            if (h >= 0 && Picked != null) Picked(rows[h]);
        }
    }

    class Row { public string Name, Type, FullPath; public long Size; public DateTime Date; public bool IsDir; }

    class DriveChoice
    {
        public string Letter, Label;
        public long Free, Total;
        public override string ToString() { return Label; }
    }

    public class MainForm : Form
    {
        static readonly Color SafeBack = Ui.SuccessBg;
        static readonly Color ReviewBack = Ui.WarnBg;
        static readonly Color KeepBack = Ui.InfoBg;
        static readonly Color Accent = Ui.Accent;

        ComboBox cboDrive;
        Btn btnHero;
        string lastCleanMsg;   // result of the last real clean, shown on Home
        Button btnScan, btnStop, btnClean, btnSelectSafe, btnClearSel, btnUp, btnOpen, btnExploreOpen, btnLogFolder, btnQuickClean, btnShowReview, btnShowBig;
        ProgressBar barScan;
        UsageBar barUsage;
        Label lblStatus, lblDrive, lblSelected, lblInside, lblExplorePath, lblNow, lblHomeMsg, lblHomeSub, lblSafeSize, lblReviewSize, lblKeepSize;
        CheckBox chkPractice;
        TabControl tabs;
        TabPage tabHome, tabClean, tabBig, tabDup, tabExplore, tabLog;
        ListView lvItems, lvInside, lvExplore, lvBig, lvDup;
        bool haveScan;
        Panel sidebar;
        Pill pillDrive;
        List<NavItem> navs = new List<NavItem>();
        Treemap map;
        Btn btnDupFind, btnDupRecycle;
        Label lblDupInfo, lblDupSel;
        ComboBox cboDupMin;
        DupSearch dupSearch;
        List<DupGroup> dupGroups = new List<DupGroup>();
        volatile bool dupBusy;
        TreeView tv;
        TextBox txtLog;
        ImageList icons;
        System.Windows.Forms.Timer uiTimer;
        SplitContainer split, es;
        bool esSized;

        DriveTree tree;
        List<CleanItem> items = new List<CleanItem>();
        string scanDrive;
        volatile bool busy, cleaning;
        volatile string phase = "";
        DateTime scanStart;
        CleanItem insideItem;
        string insidePath;
        public bool SelfTest;

        public MainForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "PC Cleaner - free up disk space safely";
            Font = Ui.Body;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            Ui.TitleBar(this);
            Size = new Size(1280, 820);
            MinimumSize = new Size(980, 640);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            icons = new ImageList();
            icons.ColorDepth = ColorDepth.Depth32Bit;
            icons.ImageSize = new Size(16, (int)(26 * Ui.K));   // tall rows, as in a file manager
            Icon fi = Native.SmallIcon("folder", true);
            if (fi != null) AddIcon("folder", fi);

            BuildTabs();
            BuildTop();
            BuildSidebar();

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 200;
            uiTimer.Tick += delegate { UpdateProgress(); };
            uiTimer.Start();

            Logger.Ui = delegate(string line)
            {
                if (IsDisposed) return;
                try { BeginInvoke(new Action(delegate { txtLog.AppendText(line + Environment.NewLine); })); } catch { }
            };

            ResumeLayout(false);
            Load += delegate { LoadDrives(); };
            bool splitSized = false;
            split.SizeChanged += delegate
            {
                if (!splitSized && split.Height > 300) { splitSized = true; try { split.SplitterDistance = (int)(split.Height * 0.55); } catch { } }
            };
            es.SizeChanged += delegate
            {
                if (!esSized && es.Width > 700) { esSized = true; try { es.SplitterDistance = (int)(es.Width * 0.38); } catch { } }
            };
        }

        // ------------------------------------------------------------ layout
        void BuildTop()
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Size = new Size(1048, 56);   // start size, so the anchored status text gets the right width
            top.BackColor = Ui.Bg;

            // The drive picker: a capsule like a file manager's address bar. The (hidden) combo box keeps the list.
            cboDrive = new ComboBox();
            cboDrive.DropDownStyle = ComboBoxStyle.DropDownList;
            pillDrive = new Pill();
            pillDrive.Glyph = "";
            pillDrive.Location = new Point(0, 10);
            pillDrive.Size = new Size(430, 36);
            pillDrive.AccessibleName = "Drive";
            pillDrive.Click += delegate { ShowDriveMenu(); };
            cboDrive.SelectedIndexChanged += delegate
            {
                pillDrive.Text = cboDrive.SelectedItem == null ? "" : cboDrive.SelectedItem.ToString();
                ShowDriveUsage();
                if (!busy) UpdateHero();
            };
            top.Controls.Add(pillDrive);

            // Secondary on purpose: each screen has only one filled (primary) button.
            btnScan = MakeButton("Scan", 442, 10, 120, false);
            btnScan.Click += delegate { StartScan(); };
            top.Controls.Add(btnScan);

            btnStop = MakeButton("Stop", 570, 10, 80, false);
            btnStop.Visible = false;
            btnStop.Click += delegate { if (tree != null) tree.Cancel = true; };
            top.Controls.Add(btnStop);

            lblStatus = new Label();
            lblStatus.Location = new Point(664, 18);
            lblStatus.Size = new Size(370, 22);
            lblStatus.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            lblStatus.AutoEllipsis = true;
            lblStatus.Font = Ui.Small;
            lblStatus.ForeColor = Ui.Text2;
            top.Controls.Add(lblStatus);

            Controls.Add(top);
        }

        void ShowDriveMenu()
        {
            if (!pillDrive.Enabled || cboDrive.Items.Count == 0) return;
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new ToolStripProfessionalRenderer(new MenuColors());
            m.ShowImageMargin = false;
            m.BackColor = Ui.Tile;
            m.ForeColor = Ui.Text;
            m.Font = Ui.Body;
            for (int i = 0; i < cboDrive.Items.Count; i++)
            {
                int idx = i;
                ToolStripMenuItem it = new ToolStripMenuItem(cboDrive.Items[i].ToString().Replace("&", "&&"));
                it.ForeColor = Ui.Text;
                it.Padding = new Padding(4, 5, 4, 5);
                if (i == cboDrive.SelectedIndex) it.Font = Ui.Strong;
                it.Click += delegate { if (!busy) cboDrive.SelectedIndex = idx; };
                m.Items.Add(it);
            }
            m.Closed += delegate { BeginInvoke(new Action(delegate { m.Dispose(); })); };
            m.Show(pillDrive, new Point(0, pillDrive.Height + 2));
        }

        // ------------------------------------------------------------ sidebar (the menu; sits on the window colour, no line)
        NavItem AddNav(string text, string glyph, TabPage page)
        {
            NavItem n = new NavItem();
            n.Text = text;
            n.Glyph = glyph;
            n.Tag = page;
            n.TabIndex = navs.Count;
            n.Click += delegate { tabs.SelectedTab = page; };
            navs.Add(n);
            return n;
        }

        Label NavLabel(string text, int h)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = Ui.Small;
            l.ForeColor = Ui.Text3;
            l.Dock = DockStyle.Top;
            l.Height = h;
            l.TextAlign = ContentAlignment.BottomLeft;
            l.Padding = new Padding(16, 0, 0, 5);
            return l;
        }

        void BuildSidebar()
        {
            sidebar = new Panel();
            sidebar.Dock = DockStyle.Left;
            sidebar.Width = 236;
            sidebar.BackColor = Ui.Bg;

            Label title = new Label();
            title.Text = "PC Cleaner";
            title.Font = Ui.Title;
            title.ForeColor = Ui.Text;
            title.Dock = DockStyle.Top;
            title.Height = 56;
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Padding = new Padding(18, 0, 0, 0);

            Label ver = new Label();
            ver.Text = "Version 1.3  -  free";
            ver.Font = Ui.Small;
            ver.ForeColor = Ui.Text3;
            ver.Dock = DockStyle.Bottom;
            ver.Height = 34;
            ver.TextAlign = ContentAlignment.MiddleLeft;
            ver.Padding = new Padding(18, 0, 0, 0);

            Panel div = new Panel();
            div.Dock = DockStyle.Bottom;
            div.Height = 13;
            div.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Ui.Border)) e.Graphics.DrawLine(p, 12, 6, div.Width - 12, 6);
            };

            NavItem home = AddNav("Home", "", tabHome);
            NavItem clean = AddNav("Choose what to clean", "", tabClean);
            NavItem big = AddNav("Biggest files", "", tabBig);
            NavItem dup = AddNav("Duplicate files", "", tabDup);
            NavItem explore = AddNav("Explore drive", "", tabExplore);
            NavItem log = AddNav("Activity log", "", tabLog);
            log.Dock = DockStyle.Bottom;

            // docked controls: the one added last is placed first (outermost)
            sidebar.Controls.Add(div);
            sidebar.Controls.Add(log);
            sidebar.Controls.Add(ver);
            sidebar.Controls.Add(explore);
            sidebar.Controls.Add(NavLabel("Look", 30));
            sidebar.Controls.Add(dup);
            sidebar.Controls.Add(big);
            sidebar.Controls.Add(clean);
            sidebar.Controls.Add(NavLabel("Free up space", 30));
            sidebar.Controls.Add(home);
            sidebar.Controls.Add(title);

            tabs.SelectedIndexChanged += delegate { SyncNav(); };
            SyncNav();
            Controls.Add(sidebar);
        }

        // A 1 px divider line inside the content card.
        static Panel Divider(DockStyle dock)
        {
            Panel d = new Panel();
            d.Dock = dock;
            d.Height = 1;
            d.BackColor = Ui.Border;
            return d;
        }

        void SyncNav()
        {
            foreach (NavItem n in navs)
            {
                bool sel = (TabPage)n.Tag == tabs.SelectedTab;
                if (n.Selected != sel) { n.Selected = sel; n.Invalidate(); }
            }
        }

        // The bar between two panes: just one thin line.
        static void SoftSplit(SplitContainer sc)
        {
            sc.BackColor = Ui.Surface;
            sc.Paint += delegate(object s, PaintEventArgs e)
            {
                Rectangle r = sc.SplitterRectangle;
                using (Pen p = new Pen(Ui.Border))
                {
                    if (sc.Orientation == Orientation.Horizontal) e.Graphics.DrawLine(p, r.Left, r.Top + r.Height / 2, r.Right, r.Top + r.Height / 2);
                    else e.Graphics.DrawLine(p, r.Left + r.Width / 2, r.Top, r.Left + r.Width / 2, r.Bottom);
                }
            };
            sc.SplitterMoved += delegate { sc.Invalidate(); };
        }

        Btn MakeButton(string text, int x, int y, int w, bool primary)
        {
            Btn b = new Btn();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 36);
            b.Kind = primary ? BtnKind.Primary : BtnKind.Ghost;
            if (primary) b.Font = Ui.Strong;
            return b;
        }

        ListView MakeList(bool checks)
        {
            FlatList lv = new FlatList();
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.HideSelection = false;
            lv.CheckBoxes = checks;
            lv.Dock = DockStyle.Fill;
            lv.SmallImageList = icons;
            Ui.StyleList(lv);
            return lv;
        }

        void BuildTabs()
        {
            tabs = new Pages();   // the pages are chosen in the sidebar, the tab strip itself is hidden
            tabs.Dock = DockStyle.Fill;
            tabs.SizeMode = TabSizeMode.Fixed;   // tiny tabs, so Windows never adds scroll arrows for them
            tabs.ItemSize = new Size(0, 1);
            tabHome = new TabPage("  Home  ");
            tabClean = new TabPage("  Choose what to clean  ");
            tabBig = new TabPage("  Biggest files  ");
            tabDup = new TabPage("  Duplicate files  ");
            tabExplore = new TabPage("  Explore drive (what is inside)  ");
            tabLog = new TabPage("  Activity log  ");
            tabs.TabPages.Add(tabHome);
            tabs.TabPages.Add(tabClean);
            tabs.TabPages.Add(tabBig);
            tabs.TabPages.Add(tabDup);
            tabs.TabPages.Add(tabExplore);
            tabs.TabPages.Add(tabLog);
            foreach (TabPage tp in tabs.TabPages) { tp.BackColor = Ui.Surface; tp.ForeColor = Ui.Text; }
            BuildHome();
            BuildBig();
            BuildDup();

            // ---- Clean tab
            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Horizontal;
            split.SplitterWidth = 7;
            SoftSplit(split);

            lvItems = MakeList(true);
            lvItems.ShowGroups = true;
            lvItems.Columns.Add("Item", 360);
            lvItems.Columns.Add("Size", 85, HorizontalAlignment.Right);
            lvItems.Columns.Add("Last changed", 170);
            lvItems.Columns.Add("What it is", 400);
            lvItems.Columns.Add("Location", 600);
            lvItems.Groups.Add("safe", "SAFE TO CLEAN  -  caches that rebuild themselves");
            lvItems.Groups.Add("review", "REVIEW  -  big apps and folders: clean only if you do not need them");
            lvItems.Groups.Add("keep", "KEEP  -  your files and Windows: shown for information, never deleted here");
            lvItems.ItemCheck += LvItems_ItemCheck;
            lvItems.ItemChecked += delegate { UpdateSelected(); };
            lvItems.SelectedIndexChanged += delegate
            {
                if (lvItems.SelectedItems.Count == 1) ShowInside((CleanItem)lvItems.SelectedItems[0].Tag);
            };
            split.Panel1.Controls.Add(lvItems);

            lvInside = MakeList(false);
            AddRowColumns(lvInside);
            lvInside.DoubleClick += delegate { InsideOpenSelected(); };
            split.Panel2.Controls.Add(lvInside);

            Panel insideBar = new Panel();
            insideBar.Dock = DockStyle.Top;
            insideBar.Height = 36;
            lblInside = new Label();
            lblInside.Text = "Click an item above to see the files inside it.";
            lblInside.Font = new Font("Segoe UI Semibold", 9.5f);
            lblInside.Location = new Point(4, 9);
            lblInside.Size = new Size(900, 22);
            lblInside.AutoEllipsis = true;
            lblInside.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            insideBar.Controls.Add(lblInside);
            btnUp = MakeButton("Up", 0, 2, 70, false);
            btnUp.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnUp.Click += delegate { InsideUp(); };
            insideBar.Controls.Add(btnUp);
            btnOpen = MakeButton("Open in Explorer", 0, 2, 150, false);
            btnOpen.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnOpen.Click += delegate { OpenInExplorer(SelectedRowPath(lvInside) ?? insidePath); };
            insideBar.Controls.Add(btnOpen);
            insideBar.Resize += delegate
            {
                btnOpen.Left = insideBar.Width - btnOpen.Width - 4;
                btnUp.Left = btnOpen.Left - btnUp.Width - 6;
                lblInside.Width = btnUp.Left - 10;
            };
            split.Panel2.Controls.Add(insideBar);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 55;
            bottom.BackColor = Ui.Surface;
            bottom.Controls.Add(Divider(DockStyle.Top));
            lblSelected = new Label();
            lblSelected.Font = new Font("Segoe UI Semibold", 10.5f);
            lblSelected.Location = new Point(10, 16);
            lblSelected.AutoSize = true;
            lblSelected.Text = "Nothing selected";
            bottom.Controls.Add(lblSelected);
            chkPractice = new CheckBox();
            chkPractice.Text = "Practice mode (show only, delete nothing)";
            chkPractice.Checked = true;
            chkPractice.AutoSize = true;
            chkPractice.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            bottom.Controls.Add(chkPractice);
            btnSelectSafe = MakeButton("Tick all SAFE", 0, 11, 120, false);
            btnSelectSafe.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnSelectSafe.Click += delegate { TickSafe(true); };
            bottom.Controls.Add(btnSelectSafe);
            btnClearSel = MakeButton("Untick all", 0, 11, 95, false);
            btnClearSel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnClearSel.Click += delegate { TickSafe(false); };
            bottom.Controls.Add(btnClearSel);
            btnClean = MakeButton("Clean selected...", 0, 11, 170, true);
            btnClean.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnClean.Click += delegate { CleanClicked(); };
            bottom.Controls.Add(btnClean);
            bottom.Resize += delegate
            {
                btnClean.Left = bottom.Width - btnClean.Width - 10;
                btnClearSel.Left = btnClean.Left - btnClearSel.Width - 8;
                btnSelectSafe.Left = btnClearSel.Left - btnSelectSafe.Width - 6;
                chkPractice.Left = btnSelectSafe.Left - chkPractice.Width - 16;
                chkPractice.Top = 17;
            };

            tabClean.Controls.Add(split);
            tabClean.Controls.Add(bottom);

            // ---- Explore tab
            es = new SplitContainer();
            es.Dock = DockStyle.Fill;
            es.SplitterWidth = 7;
            SoftSplit(es);
            tv = new TreeView();
            tv.Dock = DockStyle.Fill;
            tv.ImageList = icons;
            tv.HideSelection = false;
            tv.BorderStyle = BorderStyle.None;
            tv.BackColor = Ui.Surface;
            tv.ForeColor = Ui.Text;
            tv.ShowLines = false;
            tv.FullRowSelect = true;
            tv.ItemHeight = icons.ImageSize.Height + 2;
            Ui.Themed(tv);
            tv.BeforeExpand += Tv_BeforeExpand;
            tv.AfterSelect += delegate(object s, TreeViewEventArgs e) { ExploreShow(e.Node); };
            es.Panel1.Controls.Add(tv);

            lvExplore = MakeList(false);
            AddRowColumns(lvExplore);
            lvExplore.DoubleClick += delegate { ExploreOpenSelected(); };
            es.Panel2.Controls.Add(lvExplore);
            Panel eb = new Panel();
            eb.Dock = DockStyle.Top;
            eb.Height = 36;
            lblExplorePath = new Label();
            lblExplorePath.Font = new Font("Segoe UI Semibold", 9.5f);
            lblExplorePath.Location = new Point(4, 9);
            lblExplorePath.Size = new Size(600, 22);
            lblExplorePath.AutoEllipsis = true;
            lblExplorePath.Text = "Scan a drive, then pick a folder on the left.";
            eb.Controls.Add(lblExplorePath);
            btnExploreOpen = MakeButton("Open in Explorer", 0, 2, 150, false);
            btnExploreOpen.Click += delegate
            {
                string p = SelectedRowPath(lvExplore);
                if (p == null && tv.SelectedNode != null) p = ((DirNode)tv.SelectedNode.Tag).Path;
                OpenInExplorer(p);
            };
            eb.Controls.Add(btnExploreOpen);
            eb.Resize += delegate { btnExploreOpen.Left = eb.Width - btnExploreOpen.Width - 4; lblExplorePath.Width = btnExploreOpen.Left - 10; };
            map = new Treemap();
            map.Dock = DockStyle.Bottom;
            map.Height = 250;
            map.BackColor = Ui.Surface;
            map.Picked += delegate(Row r) { if (r.IsDir) ExploreOpen(r.FullPath); };
            Splitter sp = new Splitter();
            sp.Dock = DockStyle.Bottom;
            sp.Height = 6;
            sp.BackColor = Ui.Surface;
            es.Panel2.Controls.Add(sp);
            es.Panel2.Controls.Add(map);
            es.Panel2.Controls.Add(eb);

            Label enote = new Label();
            enote.Dock = DockStyle.Bottom;
            enote.Height = 28;
            enote.TextAlign = ContentAlignment.MiddleLeft;
            enote.Font = Ui.Small;
            enote.ForeColor = Ui.Text3;
            enote.Text = "  View only. The picture shows the same folder: a bigger box takes more space. Click a folder box to go into it.";
            tabExplore.Controls.Add(es);
            tabExplore.Controls.Add(enote);

            // ---- Log tab
            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Both;
            txtLog.WordWrap = false;
            txtLog.Dock = DockStyle.Fill;
            txtLog.Font = new Font("Consolas", 9.5f);
            txtLog.BackColor = Ui.Surface;
            txtLog.ForeColor = Ui.Text;
            txtLog.BorderStyle = BorderStyle.None;
            lblNow = new Label();
            lblNow.Dock = DockStyle.Top;
            lblNow.Height = 30;
            lblNow.TextAlign = ContentAlignment.MiddleLeft;
            lblNow.AutoEllipsis = true;
            lblNow.Font = new Font("Segoe UI Semibold", 9.5f);
            lblNow.Text = "  Everything PC Cleaner does is written here and in a log file.";
            Panel lb = new Panel();
            lb.Dock = DockStyle.Bottom;
            lb.Height = 44;
            btnLogFolder = MakeButton("Open log folder", 8, 6, 150, false);
            btnLogFolder.Click += delegate { if (Logger.Dir != null) OpenInExplorer(Logger.Dir); };
            lb.Controls.Add(btnLogFolder);
            tabLog.Controls.Add(txtLog);
            tabLog.Controls.Add(lblNow);
            tabLog.Controls.Add(lb);

            // One rounded card holds every page (the content pane); it sits on the window colour.
            Card frame = new Card();
            frame.Dock = DockStyle.Fill;
            frame.BackColor = Ui.Surface;
            frame.Padding = new Padding(8);
            frame.Controls.Add(tabs);
            Panel shell = new Panel();
            shell.Dock = DockStyle.Fill;
            shell.BackColor = Ui.Bg;
            shell.Padding = new Padding(0, 0, 10, 10);
            shell.Controls.Add(frame);
            Controls.Add(shell);
        }

        // ------------------------------------------------------------ home (simple view)
        // Design rules used here: one filled (primary) button per state, 8px spacing scale (8/16/24),
        // five type sizes (Ui.Small/Body/Strong/Head/Display), colour only together with a text label.
        Card MakeCard(Color back, Color accent, string title, string desc, string btnText, bool primary, out Label sizeLabel, out Button btn)
        {
            Card p = new Card();
            p.Size = new Size(380, 236);
            p.Dock = DockStyle.Fill;
            p.BackColor = Ui.Tile;
            p.BorderColor = Ui.Border;

            Label t = new Label();
            t.Text = title;
            t.Font = Ui.Strong;
            t.ForeColor = accent;
            t.AutoSize = true;
            t.Location = new Point(24, 20);

            sizeLabel = new Label();
            sizeLabel.Text = "-";
            sizeLabel.Font = Ui.Display;
            sizeLabel.ForeColor = Ui.Text;
            sizeLabel.AutoSize = true;
            sizeLabel.Location = new Point(18, 44);

            Label d = new Label();
            d.Text = desc;
            d.ForeColor = Ui.Text2;
            d.Location = new Point(24, 108);
            d.Size = new Size(332, 58);
            d.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

            Btn b = MakeButton(btnText, 24, 178, 230, primary);
            b.Size = new Size(230, 44);
            b.Fill = accent;
            b.Enabled = false;
            btn = b;
            // never wider than the card
            p.Resize += delegate { b.Width = Math.Max(40, Math.Min((int)(230 * Ui.K), p.Width - 2 * b.Left)); };

            p.Controls.Add(t);
            p.Controls.Add(sizeLabel);
            p.Controls.Add(d);
            p.Controls.Add(b);
            return p;
        }

        // Opens "Choose what to clean" on the first item of a group, so its files show in the lower list.
        void ShowGroupInList(Group g)
        {
            tabs.SelectedTab = tabClean;
            foreach (ListViewItem li in lvItems.Items)
            {
                CleanItem it = li.Tag as CleanItem;
                if (it == null || it.Group != g) continue;
                lvItems.SelectedItems.Clear();
                li.EnsureVisible(); li.Selected = true; li.Focused = true; lvItems.Focus();
                break;
            }
        }

        Panel Spacer(int h)
        {
            Panel s = new Panel();
            s.Dock = DockStyle.Top;
            s.Height = h;
            return s;
        }

        LinkLabel MakeLink(string text, string target)
        {
            LinkLabel l = new LinkLabel();
            l.Text = text;
            l.AutoSize = true;
            l.LinkColor = Ui.Dark ? Ui.Accent : Ui.Info;
            l.ActiveLinkColor = l.LinkColor;
            l.LinkBehavior = LinkBehavior.HoverUnderline;
            l.Margin = new Padding(0, 6, 20, 0);
            l.LinkClicked += delegate { StartTool(target); };
            return l;
        }

        void BuildHome()
        {
            Panel pad = new Panel();
            pad.Dock = DockStyle.Fill;
            pad.Padding = new Padding(16, 12, 16, 8);
            pad.AutoScroll = true;
            pad.BackColor = Ui.Surface;

            // ---- hero: says what is going on right now and holds the one next step
            Card hero = new Card();
            hero.Size = new Size(1000, 150);
            hero.Dock = DockStyle.Top;
            hero.BackColor = Ui.Tile;

            lblHomeMsg = new Label();
            lblHomeMsg.Font = Ui.Head;
            lblHomeMsg.ForeColor = Ui.Text;
            lblHomeMsg.Location = new Point(22, 18);
            lblHomeMsg.Size = new Size(700, 38);
            lblHomeMsg.AutoEllipsis = true;

            lblHomeSub = new Label();
            lblHomeSub.ForeColor = Ui.Text2;
            lblHomeSub.Location = new Point(24, 60);
            lblHomeSub.Size = new Size(700, 24);
            lblHomeSub.AutoEllipsis = true;

            barUsage = new UsageBar();
            barUsage.Location = new Point(26, 102);
            barUsage.Size = new Size(360, 10);

            lblDrive = new Label();
            lblDrive.AutoSize = true;
            lblDrive.ForeColor = Ui.Text2;
            lblDrive.Location = new Point(398, 96);

            barScan = new ProgressBar();
            barScan.Style = ProgressBarStyle.Marquee;
            barScan.MarqueeAnimationSpeed = 0;
            barScan.Location = new Point(26, 124);
            barScan.Size = new Size(360, 6);
            barScan.Visible = false;

            btnHero = MakeButton("Scan", 1000 - 24 - 230, 51, 230, true);
            btnHero.Size = new Size(230, 48);
            btnHero.Click += delegate
            {
                if (cleaning) return;
                if (busy) { if (tree != null) tree.Cancel = true; }
                else StartScan();
            };

            hero.Controls.Add(lblHomeMsg);
            hero.Controls.Add(lblHomeSub);
            hero.Controls.Add(barUsage);
            hero.Controls.Add(lblDrive);
            hero.Controls.Add(barScan);
            hero.Controls.Add(btnHero);
            // Laid out by hand, so the text can never run under the button at any window size or screen scale.
            EventHandler heroLayout = delegate
            {
                int gap = (int)(24 * Ui.K);
                btnHero.Left = hero.Width - btnHero.Width - gap;
                int right = (btnHero.Visible ? btnHero.Left : hero.Width) - gap;
                lblHomeMsg.Width = Math.Max(60, right - lblHomeMsg.Left);
                lblHomeSub.Width = Math.Max(60, right - lblHomeSub.Left);
            };
            hero.Resize += heroLayout;
            hero.Layout += delegate { heroLayout(hero, EventArgs.Empty); };
            btnHero.VisibleChanged += heroLayout;

            // ---- three result cards
            TableLayoutPanel cards = new TableLayoutPanel();
            cards.Dock = DockStyle.Top;
            cards.Height = 236;
            cards.ColumnCount = 3;
            cards.RowCount = 1;
            for (int i = 0; i < 3; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Card c1 = MakeCard(Ui.SuccessBg, Ui.Success, "Safe to clean",
                "Caches and temporary files. They rebuild themselves. Your files, passwords and apps stay.",
                "Clean now", true, out lblSafeSize, out btnQuickClean);
            Card c2 = MakeCard(Ui.WarnBg, Ui.Warn, "Check first",
                "Big apps and data folders you may not need. You look at each one and decide.",
                "Review the list", false, out lblReviewSize, out btnShowReview);
            Card c3 = MakeCard(Ui.InfoBg, Ui.Info, "Your files and Windows",
                "Documents, photos, videos and Windows itself. Never deleted here.",
                "See biggest files", false, out lblKeepSize, out btnShowBig);
            c1.Margin = new Padding(0, 0, 11, 0);
            c2.Margin = new Padding(5, 0, 5, 0);
            c3.Margin = new Padding(11, 0, 0, 0);
            cards.Controls.Add(c1, 0, 0);
            cards.Controls.Add(c2, 1, 0);
            cards.Controls.Add(c3, 2, 0);

            btnQuickClean.Click += delegate { QuickClean(); };

            // "View files": look first at what would be cleaned (opens the list with the first safe item and the files inside it).
            Btn view = MakeButton("View files", 0, 0, 100, false);
            view.Enabled = false;
            c1.Controls.Add(view);
            view.Click += delegate { ShowGroupInList(Group.Safe); };
            btnQuickClean.EnabledChanged += delegate { view.Enabled = btnQuickClean.Enabled; };
            EventHandler safeLayout = delegate
            {
                int gap = (int)(8 * Ui.K), inner = c1.Width - 2 * btnQuickClean.Left;
                if (inner < 100) return;
                bool stack = inner < (int)(300 * Ui.K);   // narrow card: "View files" goes under "Clean now"
                if (stack)
                {
                    btnQuickClean.Width = inner;
                    view.SetBounds(btnQuickClean.Left, btnQuickClean.Bottom + gap, inner, (int)(36 * Ui.K));
                }
                else
                {
                    int vw = Math.Max((int)(100 * Ui.K), (int)(inner * 0.34));
                    btnQuickClean.Width = inner - vw - gap;
                    view.SetBounds(btnQuickClean.Right + gap, btnQuickClean.Top, vw, btnQuickClean.Height);
                }
                int h = (stack ? view.Bottom : btnQuickClean.Bottom) + (int)(24 * Ui.K);
                if (cards.Height != h) cards.Height = h;
            };
            c1.Resize += safeLayout;
            c1.Layout += delegate { safeLayout(c1, EventArgs.Empty); };
            btnShowReview.Click += delegate { ShowGroupInList(Group.Review); };
            btnShowBig.Click += delegate { tabs.SelectedTab = tabBig; };

            // ---- quiet footer: extra tools and the safety promise
            FlowLayoutPanel tools = new FlowLayoutPanel();
            tools.Dock = DockStyle.Top;
            tools.Height = 32;
            tools.WrapContents = false;
            Label tl = new Label();
            tl.Text = "Need more space? Windows' own tools:";
            tl.ForeColor = Ui.Text2;
            tl.AutoSize = true;
            tl.Margin = new Padding(0, 6, 12, 0);
            tools.Controls.Add(tl);
            tools.Controls.Add(MakeLink("Storage settings", "ms-settings:storagesense"));
            tools.Controls.Add(MakeLink("Uninstall apps", "ms-settings:appsfeatures"));
            tools.Controls.Add(MakeLink("Disk Cleanup", "cleanmgr.exe"));

            Label help = new Label();
            help.Dock = DockStyle.Top;
            help.Height = 64;
            help.Font = Ui.Small;
            help.ForeColor = Ui.Text2;
            help.Text = "Nothing is deleted until you press a Clean button and confirm.\n" +
                        "Windows, Program Files, Documents, Desktop, Pictures, Videos, Music and OneDrive are never touched.\n" +
                        "Cleaned files do not go to the Recycle Bin. Files that are in use are skipped.";

            // docked controls: the one added last sits at the top
            pad.Controls.Add(help);
            pad.Controls.Add(tools);
            pad.Controls.Add(Spacer(16));
            pad.Controls.Add(cards);
            pad.Controls.Add(Spacer(16));
            pad.Controls.Add(hero);
            tabHome.Controls.Add(pad);
        }

        void StartTool(string what)
        {
            try { Process.Start(what); }
            catch (Exception ex) { MessageBox.Show(this, "Could not open it: " + ex.Message, "PC Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }

        // The hero always answers: what is happening now, and what is the one next step?
        void UpdateHero()
        {
            DriveChoice c = cboDrive.SelectedItem as DriveChoice;
            string d = c != null ? c.Letter : "";
            if (cleaning)
            {
                lblHomeMsg.ForeColor = Ui.Text;
                lblHomeMsg.Text = "Cleaning...";
                lblHomeSub.Text = "Every step is shown in the Activity log tab.";
                btnHero.Visible = false;
            }
            else if (busy)
            {
                if (lastCleanMsg != null)
                {
                    lblHomeMsg.ForeColor = Ui.Success;
                    lblHomeMsg.Text = lastCleanMsg;
                    lblHomeSub.Text = "Checking the drive again to refresh the list...";
                }
                else
                {
                    lblHomeMsg.ForeColor = Ui.Text;
                    lblHomeMsg.Text = "Scanning drive " + d + " ...";
                    lblHomeSub.Text = "This takes about a minute. Scanning only looks - nothing is deleted.";
                }
                btnHero.Kind = BtnKind.Ghost;
                btnHero.Text = "Stop";
                btnHero.Visible = true;
                btnHero.Invalidate();
            }
            else if (!haveScan)
            {
                lblHomeMsg.ForeColor = Ui.Text;
                lblHomeMsg.Text = "See what is filling drive " + d;
                lblHomeSub.Text = "Press Scan. It only looks - nothing is deleted.";
                btnHero.Kind = BtnKind.Primary;
                btnHero.Text = "Scan drive " + d;
                btnHero.Visible = true;
                btnHero.Invalidate();
            }
            else UpdateHome();
        }

        void UpdateHome()
        {
            long safe = items.Where(x => x.Group == Group.Safe && x.Selectable && (x.Kind == Kind.Cache || x.Kind == Kind.RecycleBin)).Sum(x => x.Bytes);
            long review = items.Where(x => x.Group == Group.Review && x.Selectable).Sum(x => x.Bytes);
            long keep = items.Where(x => x.Group == Group.Keep).Sum(x => x.Bytes);
            bool worth = safe >= 100L * 1024 * 1024;
            lblSafeSize.Text = Fmt.Size(safe);
            lblReviewSize.Text = Fmt.Size(review);
            lblKeepSize.Text = Fmt.Size(keep);
            btnQuickClean.Text = safe > 0 ? "Clean " + Fmt.Size(safe) + " now" : "Nothing to clean";
            btnQuickClean.Enabled = haveScan && !busy && safe > 0;
            btnShowReview.Enabled = haveScan && !busy;
            btnShowBig.Enabled = haveScan && !busy;
            btnHero.Visible = false;

            if (lastCleanMsg != null)
            {
                // end the clean on the result, not on a pop-up
                lblHomeMsg.ForeColor = Ui.Success;
                lblHomeMsg.Text = lastCleanMsg;
                lblHomeSub.Text = "Drive " + scanDrive + " now has " + Fmt.Size(DriveFree(scanDrive)) + " free." +
                    (worth ? "  Another " + Fmt.Size(safe) + " was in use - close your browser and apps, then clean again." : "");
                lastCleanMsg = null;
            }
            else if (worth)
            {
                lblHomeMsg.ForeColor = Ui.Text;
                lblHomeMsg.Text = "You can safely free " + Fmt.Size(safe);
                lblHomeSub.Text = "Only caches and temporary files. Close your browser first for the best result.";
            }
            else
            {
                lblHomeMsg.ForeColor = Ui.Text;
                lblHomeMsg.Text = "Nothing big to clean right now";
                lblHomeSub.Text = "To free more, look at 'Check first' or at the biggest files.";
            }
        }

        // One-click clean of the safe caches (with one confirm window where items can be unticked).
        void QuickClean()
        {
            List<CleanItem> safe = items.Where(x => x.Group == Group.Safe && x.Selectable && (x.Kind == Kind.Cache || x.Kind == Kind.RecycleBin)).ToList();
            if (busy || safe.Count == 0) return;
            using (ConfirmForm f = new ConfirmForm(safe, false, true))
            {
                if (f.ShowDialog(this) != DialogResult.OK) { Logger.Write("Quick clean cancelled by user at the confirm window."); return; }
                safe = f.Chosen;
            }
            if (safe.Count == 0) return;
            RunClean(safe, false, false);
        }

        // ------------------------------------------------------------ duplicate files tab
        // Same idea as a file manager's "find duplicates": copies you tick go to the Recycle Bin (never deleted for good),
        // one copy of every file always stays, and each file is checked once more right before it is moved.
        const string DupIntro = "Finds files that are on this drive more than once (exactly the same content). Only your own folders are searched - " +
                                "Windows, programs and app data are skipped.\nCopies you tick go to the Recycle Bin, so you can get them back. One copy always stays.";

        void BuildDup()
        {
            lvDup = MakeList(true);
            lvDup.ShowGroups = true;
            lvDup.Columns.Add("File", 380);
            lvDup.Columns.Add("Size", 90, HorizontalAlignment.Right);
            lvDup.Columns.Add("Last changed", 180);
            lvDup.Columns.Add("Folder", 700);
            lvDup.ItemCheck += LvDup_ItemCheck;
            lvDup.ItemChecked += delegate { UpdateDupSel(); };
            lvDup.DoubleClick += delegate { OpenInExplorer(DupSelectedPath()); };

            Panel bar = new Panel();
            bar.Size = new Size(1000, 100);
            bar.Dock = DockStyle.Top;
            lblDupInfo = new Label();
            lblDupInfo.Location = new Point(10, 8);
            lblDupInfo.Size = new Size(980, 44);
            lblDupInfo.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            lblDupInfo.Text = DupIntro;
            bar.Controls.Add(lblDupInfo);
            Label ml = new Label();
            ml.Text = "Check files bigger than";
            ml.ForeColor = Ui.Text2;
            ml.AutoSize = true;
            ml.Location = new Point(10, 65);
            bar.Controls.Add(ml);
            cboDupMin = new ComboBox();
            cboDupMin.DropDownStyle = ComboBoxStyle.DropDownList;
            cboDupMin.Items.AddRange(new object[] { "1 MB", "10 MB", "100 MB" });
            cboDupMin.SelectedIndex = 1;
            cboDupMin.FlatStyle = FlatStyle.Flat;
            cboDupMin.BackColor = Ui.Tile;
            cboDupMin.ForeColor = Ui.Text;
            cboDupMin.Location = new Point(180, 61);
            cboDupMin.Width = 100;
            bar.Controls.Add(cboDupMin);
            btnDupFind = MakeButton("Find duplicates", 296, 56, 180, true);
            btnDupFind.Enabled = false;
            btnDupFind.Click += delegate { DupStart(false); };
            bar.Controls.Add(btnDupFind);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 57;
            bottom.BackColor = Ui.Surface;
            bottom.Controls.Add(Divider(DockStyle.Top));
            lblDupSel = new Label();
            lblDupSel.Font = Ui.Strong;
            lblDupSel.AutoSize = true;
            lblDupSel.Location = new Point(10, 18);
            bottom.Controls.Add(lblDupSel);
            Btn open = MakeButton("Open in Explorer", 0, 10, 150, false);
            open.Click += delegate { OpenInExplorer(DupSelectedPath()); };
            Btn tick = MakeButton("Tick all but the newest", 0, 10, 200, false);
            tick.Click += delegate { DupTick(true); };
            Btn untick = MakeButton("Untick all", 0, 10, 100, false);
            untick.Click += delegate { DupTick(false); };
            btnDupRecycle = MakeButton("Move to Recycle Bin", 0, 10, 250, false);
            btnDupRecycle.Enabled = false;
            btnDupRecycle.Click += delegate { DupRecycle(); };
            bottom.Controls.Add(open); bottom.Controls.Add(tick); bottom.Controls.Add(untick); bottom.Controls.Add(btnDupRecycle);
            bottom.Resize += delegate
            {
                btnDupRecycle.Left = bottom.Width - btnDupRecycle.Width - 10;
                untick.Left = btnDupRecycle.Left - untick.Width - 8;
                tick.Left = untick.Left - tick.Width - 6;
                open.Left = tick.Left - open.Width - 6;
            };

            tabDup.Controls.Add(lvDup);
            tabDup.Controls.Add(bottom);
            tabDup.Controls.Add(bar);
            UpdateDupSel();
        }

        string DupSelectedPath()
        {
            if (lvDup.SelectedItems.Count != 1) return null;
            DupFile f = lvDup.SelectedItems[0].Tag as DupFile;
            return f == null ? null : f.Path;
        }

        List<ListViewItem> DupTicked()
        {
            List<ListViewItem> l = new List<ListViewItem>();
            foreach (ListViewItem li in lvDup.Items) if (li != null && li.Checked && li.Tag is DupFile) l.Add(li);
            return l;
        }

        void UpdateDupSel()
        {
            List<ListViewItem> t = DupTicked();
            long sum = t.Sum(x => ((DupFile)x.Tag).Size);
            bool has = lvDup.Items.Count > 0;
            lblDupSel.Text = t.Count == 0 ? (has ? "Nothing ticked yet" : "") : t.Count + " file(s) ticked  -  " + Fmt.Size(sum);
            lblDupSel.ForeColor = t.Count == 0 ? Ui.Text2 : Ui.Success;
            btnDupRecycle.Text = t.Count == 0 ? "Move to Recycle Bin" : "Move " + t.Count + " file(s) to Recycle Bin";
            btnDupRecycle.Enabled = t.Count > 0 && !dupBusy && !busy;
            // one filled button at a time: first "Find", then (when there are results) "Move"
            btnDupRecycle.Kind = has ? BtnKind.Primary : BtnKind.Ghost;
            btnDupFind.Kind = has || dupBusy ? BtnKind.Ghost : BtnKind.Primary;
            btnDupFind.Enabled = dupBusy || (haveScan && !busy);
            btnDupRecycle.Invalidate(); btnDupFind.Invalidate();
        }

        // The last copy of a file can never be ticked.
        void LvDup_ItemCheck(object sender, ItemCheckEventArgs e)
        {
            ListViewItem li = e.Index >= 0 && e.Index < lvDup.Items.Count ? lvDup.Items[e.Index] : null;
            if (li == null || !(li.Tag is DupFile) || dupBusy) { e.NewValue = e.CurrentValue; return; }
            if (e.NewValue != CheckState.Checked || li.Group == null) return;
            foreach (ListViewItem o in li.Group.Items) if (o != null && o != li && !o.Checked) return;
            e.NewValue = e.CurrentValue;
        }

        void DupTick(bool allButNewest)
        {
            foreach (ListViewItem li in lvDup.Items) if (li != null) li.Checked = false;
            if (!allButNewest) return;
            foreach (ListViewGroup g in lvDup.Groups)
            {
                bool first = true;   // files are listed newest first, so the first one is the one that stays
                foreach (ListViewItem li in g.Items) { if (!first) li.Checked = true; first = false; }
            }
        }

        void DupStart(bool sync)
        {
            if (dupBusy) { if (dupSearch != null) dupSearch.Cancel = true; return; }
            if (!haveScan || tree == null || busy) return;
            long min = new long[] { 1, 10, 100 }[Math.Max(0, cboDupMin.SelectedIndex)] * 1024L * 1024L;
            DupSearch s = new DupSearch();
            dupSearch = s;
            dupBusy = true;
            dupGroups = new List<DupGroup>();
            lvDup.Items.Clear(); lvDup.Groups.Clear();
            btnDupFind.Text = "Stop";
            cboDupMin.Enabled = false;
            UpdateDupSel();
            lblDupInfo.Text = "Searching...";
            List<BigFile> files = tree.Sized;
            string minText = Fmt.Size(min);
            Logger.Write("Duplicate search started (files of " + minText + " and bigger, your own folders only, read-only).");
            ThreadStart work = delegate
            {
                Exception err = null;
                try { s.Run(files, min); } catch (Exception ex) { err = ex; }
                if (sync) DupDone(s, err, minText);
                else try { BeginInvoke(new Action(delegate { DupDone(s, err, minText); })); } catch { }
            };
            if (sync) work();
            else { Thread th = new Thread(work); th.IsBackground = true; th.Priority = ThreadPriority.BelowNormal; th.Start(); }
        }

        void DupDone(DupSearch s, Exception err, string minText)
        {
            if (s != dupSearch) return;   // a newer search or scan took over
            dupBusy = false;
            cboDupMin.Enabled = true;
            btnDupFind.Text = "Find duplicates";
            if (err != null || s.Cancel)
            {
                lblDupInfo.Text = err != null ? "The search did not finish (" + err.Message + "). Press 'Find duplicates' to try again." : "Search stopped.\n" + DupIntro;
                Logger.Write(err != null ? "Duplicate search error: " + err : "Duplicate search stopped by user.");
                UpdateDupSel();
                return;
            }
            dupGroups = s.Groups;
            long waste = dupGroups.Sum(x => x.Wasted);
            Logger.Write("Duplicate search finished: " + dupGroups.Count + " group(s), up to " + Fmt.Size(waste) + " can be freed, " + s.Skipped + " file(s) skipped (in use or changed).");
            FillDup(dupGroups.Count == 0
                ? "No duplicates found in your own folders (files of " + minText + " and bigger). Try a smaller size."
                : "Found " + dupGroups.Count + " file(s) that exist more than once - up to " + Fmt.Size(waste) + " can be freed.\n" +
                  "Tick the copies you do not need (or press 'Tick all but the newest'). Double-click a file to see it in Explorer.");
        }

        void FillDup(string info)
        {
            lvDup.BeginUpdate();
            lvDup.Items.Clear(); lvDup.Groups.Clear();
            int shown = 0;
            foreach (DupGroup g in dupGroups)
            {
                if (++shown > 300) break;
                ListViewGroup lg = new ListViewGroup(g.Files.Count + " copies   -   " + Fmt.Size(g.Size) + " each   -   " + Fmt.Size(g.Wasted) + " can be freed");
                lvDup.Groups.Add(lg);
                foreach (DupFile f in g.Files)
                {
                    ListViewItem li = new ListViewItem(new string[] { Path.GetFileName(f.Path), Fmt.Size(f.Size), Fmt.Age(f.Write), Path.GetDirectoryName(f.Path) });
                    li.Tag = f;
                    li.Group = lg;
                    li.ImageKey = IconKey(f.Path);
                    lvDup.Items.Add(li);
                }
            }
            lvDup.EndUpdate();
            if (dupGroups.Count > 300) info += "  (Showing the 300 biggest.)";
            lblDupInfo.Text = info;
            btnDupFind.Text = dupGroups.Count > 0 ? "Search again" : "Find duplicates";
            UpdateDupSel();
        }

        void DupRecycle()
        {
            List<ListViewItem> ticked = DupTicked();
            if (ticked.Count == 0 || dupBusy || busy) return;
            long sum = ticked.Sum(x => ((DupFile)x.Tag).Size);
            if (MessageBox.Show(this, "Move " + ticked.Count + " file(s) (" + Fmt.Size(sum) + ") to the Recycle Bin?\n\n" +
                    "One copy of every file stays where it is. You can restore the moved files from the Recycle Bin.",
                    "PC Cleaner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            HashSet<DupFile> going = new HashSet<DupFile>();
            foreach (ListViewItem li in ticked) going.Add((DupFile)li.Tag);
            int moved = 0, left = 0; long bytes = 0;
            Cursor = Cursors.WaitCursor;
            Logger.Write("=== DUPLICATES: moving " + ticked.Count + " ticked copies to the Recycle Bin ===");
            try
            {
                foreach (DupFile f in going)
                {
                    // checked again right now: a copy that stays must still be there and unchanged, and this file too
                    bool copyStays = f.Group.Files.Any(o => !going.Contains(o) && DupSearch.Unchanged(o.Path, o.Size, o.Write));
                    if (!copyStays || !Safety.InDupScope(f.Path) || !DupSearch.Unchanged(f.Path, f.Size, f.Write))
                    {
                        left++;
                        Logger.Write("   Left alone (it changed, or no other copy is left): " + f.Path);
                        continue;
                    }
                    Fs.NowDeleting = f.Path;
                    if (Fs.Recycle(f.Path))
                    {
                        moved++; bytes += f.Size;
                        f.Group.Files.Remove(f);
                        Logger.Write("   To Recycle Bin  " + Fmt.Size(f.Size).PadLeft(9) + "  " + f.Path);
                    }
                    else { left++; Logger.Write("   Could not move (in use or path too long): " + f.Path); }
                }
            }
            finally { Cursor = Cursors.Default; }
            Logger.Write("=== DUPLICATES DONE: " + moved + " moved (" + Fmt.Size(bytes) + "), " + left + " left alone ===");
            dupGroups = dupGroups.Where(g => g.Files.Count > 1).ToList();
            FillDup("Moved " + moved + " file(s) (" + Fmt.Size(bytes) + ") to the Recycle Bin." +
                    (left > 0 ? "  " + left + " file(s) were left alone (changed, in use, or the last copy)." : "") +
                    "\nThe space is free once the Recycle Bin is emptied: press Scan again, then clean the Recycle Bin on Home.");
        }

        // ------------------------------------------------------------ biggest files tab
        void BuildBig()
        {
            lvBig = MakeList(false);
            AddRowColumns(lvBig);
            lvBig.Columns[2].Text = "% of list";
            lvBig.DoubleClick += delegate { OpenInExplorer(SelectedRowPath(lvBig)); };
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 36;
            Label l = new Label();
            l.Font = new Font("Segoe UI Semibold", 9.5f);
            l.Location = new Point(4, 9);
            l.Size = new Size(600, 22);
            l.AutoEllipsis = true;
            l.Text = "The biggest files on this drive. View only - double-click a file to find it in Explorer and decide yourself.";
            bar.Controls.Add(l);
            Button open = MakeButton("Open in Explorer", 0, 2, 150, false);
            open.Click += delegate { OpenInExplorer(SelectedRowPath(lvBig)); };
            bar.Controls.Add(open);
            bar.Resize += delegate { open.Left = bar.Width - open.Width - 4; l.Width = open.Left - 10; };
            tabBig.Controls.Add(lvBig);
            tabBig.Controls.Add(bar);
        }

        void FillBig(DriveTree t)
        {
            List<Row> rows = new List<Row>();
            foreach (BigFile b in t.Big.OrderByDescending(x => x.Size).Take(300))
            {
                Row r = new Row();
                r.Name = Path.GetFileName(b.Path); r.FullPath = b.Path; r.Size = b.Size; r.Date = b.Write;
                string ext = Path.GetExtension(r.Name);
                r.Type = string.IsNullOrEmpty(ext) ? "File" : ext.TrimStart('.').ToUpperInvariant() + " file";
                rows.Add(r);
            }
            FillRows(lvBig, rows);
        }

        void AddRowColumns(ListView lv)
        {
            lv.Columns.Add("Name", 380);
            lv.Columns.Add("Size", 90, HorizontalAlignment.Right);
            lv.Columns.Add("% of here", 96, HorizontalAlignment.Right);
            lv.Columns.Add("Last changed", 170);
            lv.Columns.Add("Type", 130);
            lv.Columns.Add("Full path", 600);
        }

        // ------------------------------------------------------------ drives
        void LoadDrives()
        {
            cboDrive.Items.Clear();
            int sel = 0;
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                    DriveChoice c = new DriveChoice();
                    c.Letter = d.Name.TrimEnd('\\').ToUpperInvariant();
                    c.Free = d.AvailableFreeSpace; c.Total = d.TotalSize;
                    string label = string.IsNullOrEmpty(d.VolumeLabel) ? "" : " " + d.VolumeLabel;
                    bool sys = c.Letter.Equals(Safety.SysDrive, StringComparison.OrdinalIgnoreCase);
                    c.Label = c.Letter + "\\" + label + (sys ? "  (Windows)" : "") + "   -   " + Fmt.Size(c.Free) + " free of " + Fmt.Size(c.Total);
                    if (sys) sel = cboDrive.Items.Count;
                    cboDrive.Items.Add(c);
                }
                catch { }
            }
            if (cboDrive.Items.Count > 0) cboDrive.SelectedIndex = sel;
        }

        void ShowDriveUsage()
        {
            DriveChoice c = cboDrive.SelectedItem as DriveChoice;
            if (c == null || c.Total <= 0) return;
            try
            {
                DriveInfo d = new DriveInfo(c.Letter);
                c.Free = d.AvailableFreeSpace; c.Total = d.TotalSize;
            }
            catch { }
            int used = (int)Math.Round(100.0 * (c.Total - c.Free) / c.Total);
            barUsage.Value = Math.Max(0, Math.Min(100, used));
            lblDrive.Text = used + "% full   -   " + Fmt.Size(c.Free) + " free of " + Fmt.Size(c.Total);
            lblDrive.ForeColor = used >= 90 ? Ui.Danger : Ui.Text2;
        }

        long DriveFree(string letter)
        {
            try { return new DriveInfo(letter).AvailableFreeSpace; } catch { return 0; }
        }

        // ------------------------------------------------------------ scan
        void SetBusy(bool b)
        {
            busy = b;
            btnScan.Enabled = !b;
            btnStop.Enabled = b && !cleaning;
            btnStop.Visible = b && !cleaning;
            cboDrive.Enabled = !b;
            pillDrive.Enabled = !b;
            btnClean.Enabled = !b;
            btnSelectSafe.Enabled = !b;
            btnClearSel.Enabled = !b;
            chkPractice.Enabled = !b;
            btnQuickClean.Enabled = !b && haveScan;
            btnShowReview.Enabled = !b && haveScan;
            btnShowBig.Enabled = !b && haveScan;
            barScan.MarqueeAnimationSpeed = b ? 30 : 0;
            barScan.Style = b ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
            barScan.Value = 0;
            barScan.Visible = b && !cleaning;
            UpdateDupSel();
            UpdateHero();
        }

        void UpdateProgress()
        {
            if (dupBusy && dupSearch != null)
                lblDupInfo.Text = dupSearch.Phase + "...   " + Interlocked.Read(ref dupSearch.Done).ToString("N0") + " of " + Interlocked.Read(ref dupSearch.Total).ToString("N0") + " files.   This only reads - nothing is changed.";
            if (cleaning) { lblNow.Text = "  Now: " + Fs.NowDeleting; return; }
            if (!busy || tree == null) return;
            int secs = (int)(DateTime.Now - scanStart).TotalSeconds;
            lblHomeSub.Text = Interlocked.Read(ref tree.FilesSeen).ToString("N0") + " files checked so far  (" + secs + "s).  Scanning only looks - nothing is deleted.";
            if (phase.Length > 0) lblStatus.Text = phase + "  (" + secs + "s)";
            else lblStatus.Text = "Reading " + Interlocked.Read(ref tree.FilesSeen).ToString("N0") + " files...  (" + secs + "s)  " + tree.Current;
        }

        public void StartScan() { StartScan(false); }

        void StartScan(bool sync)
        {
            DriveChoice c = cboDrive.SelectedItem as DriveChoice;
            if (busy || c == null) return;
            haveScan = false;
            SetBusy(true);
            lblSafeSize.Text = lblReviewSize.Text = lblKeepSize.Text = "...";
            lvBig.Items.Clear();
            if (dupSearch != null) dupSearch.Cancel = true;
            dupSearch = null; dupBusy = false; dupGroups = new List<DupGroup>();
            lvDup.Items.Clear(); lvDup.Groups.Clear();
            lblDupInfo.Text = DupIntro; btnDupFind.Text = "Find duplicates"; cboDupMin.Enabled = true;
            map.SetRows(new List<Row>());
            scanDrive = c.Letter;
            scanStart = DateTime.Now;
            phase = "";
            tree = new DriveTree();
            lvItems.Items.Clear(); lvInside.Items.Clear(); tv.Nodes.Clear(); lvExplore.Items.Clear();
            Logger.Write("Scan started: drive " + scanDrive + " (read-only)");
            DriveTree t = tree;
            string drive = scanDrive;
            ThreadStart work = delegate
            {
                List<CleanItem> res = null; Exception err = null;
                try
                {
                    Safety.RefreshRunning();
                    t.Build(drive);
                    if (!t.Cancel) { phase = "Checking caches and apps..."; res = Scanner.Scan(drive, t); }
                }
                catch (Exception ex) { err = ex; }
                if (sync) ScanDone(t, res, err);
                else BeginInvoke(new Action(delegate { ScanDone(t, res, err); }));
            };
            if (sync) work();
            else { Thread th = new Thread(work, 64 * 1024 * 1024); th.IsBackground = true; th.Start(); }
        }

        void ScanDone(DriveTree t, List<CleanItem> res, Exception err)
        {
            SetBusy(false);
            phase = "";
            int secs = (int)(DateTime.Now - scanStart).TotalSeconds;
            ShowDriveUsage();
            if (err != null)
            {
                lblStatus.Text = "Scan error: " + err.Message;
                lblHomeSub.Text = "The scan did not finish (" + err.Message + "). Press Scan to try again.";
                lblSafeSize.Text = lblReviewSize.Text = lblKeepSize.Text = "-";
                Logger.Write("Scan error: " + err); return;
            }
            if (t.Cancel || res == null)
            {
                lblStatus.Text = "Scan stopped.";
                lblHomeSub.Text = "Scan stopped. Press Scan to start again.";
                lblSafeSize.Text = lblReviewSize.Text = lblKeepSize.Text = "-";
                Logger.Write("Scan stopped by user."); return;
            }
            btnScan.Text = "Scan again";
            items = res;
            FillItems();
            FillTreeRoot();
            FillBig(t);
            haveScan = true;
            UpdateDupSel();
            UpdateHome();
            long safe = items.Where(x => x.Group == Group.Safe).Sum(x => x.Bytes);
            long review = items.Where(x => x.Group == Group.Review && x.Selectable).Sum(x => x.Bytes);
            lblStatus.Text = "Scan finished in " + secs + "s  -  " + Interlocked.Read(ref t.FilesSeen).ToString("N0") + " files checked";
            Logger.Write("Scan finished in " + secs + "s. Safe: " + Fmt.Size(safe) + ", review: " + Fmt.Size(review));
            foreach (CleanItem it in items) Logger.Write("  [" + it.Group.ToString().ToUpper() + "] " + it.Name + "  " + Fmt.Size(it.Bytes) + "  " + it.PathText);
        }

        void FillItems()
        {
            lvItems.BeginUpdate();
            lvItems.Items.Clear();
            foreach (CleanItem it in items)
            {
                ListViewItem li = new ListViewItem(new string[] {
                    (it.Selectable ? "" : "(locked)  ") + it.Name, Fmt.Size(it.Bytes), Fmt.Age(it.Last), it.Note, it.PathText });
                li.Tag = it;
                li.Group = lvItems.Groups[it.Group == Group.Safe ? "safe" : it.Group == Group.Review ? "review" : "keep"];
                if (!it.Selectable) li.ForeColor = Ui.Text3;
                lvItems.Items.Add(li);
            }
            lvItems.EndUpdate();
            UpdateSelected();
        }

        void LvItems_ItemCheck(object sender, ItemCheckEventArgs e)
        {
            CleanItem it = lvItems.Items[e.Index].Tag as CleanItem;
            if (busy || it == null || !it.Selectable) e.NewValue = e.CurrentValue;
        }

        List<CleanItem> Checked()
        {
            List<CleanItem> l = new List<CleanItem>();
            // While Windows is still building the list (first time the tab opens) entries can be null for a moment.
            foreach (ListViewItem li in lvItems.Items) if (li != null && li.Checked && li.Tag is CleanItem) l.Add((CleanItem)li.Tag);
            return l;
        }

        void UpdateSelected()
        {
            List<CleanItem> c = Checked();
            if (c.Count == 0) { lblSelected.Text = "Nothing ticked yet"; lblSelected.ForeColor = Ui.Text2; return; }
            lblSelected.Text = c.Count + " ticked  -  " + Fmt.Size(c.Sum(x => x.Bytes));
            lblSelected.ForeColor = Ui.Success;
        }

        void TickSafe(bool on)
        {
            foreach (ListViewItem li in lvItems.Items)
            {
                CleanItem it = (CleanItem)li.Tag;
                if (!on) li.Checked = false;
                else if (it.Group == Group.Safe && it.Selectable && (it.Kind == Kind.Cache || it.Kind == Kind.RecycleBin)) li.Checked = true;
            }
        }

        // ------------------------------------------------------------ "what is inside"
        List<Row> ListFolder(string path)
        {
            List<Row> rows = new List<Row>();
            string dir = Fs.Norm(path);
            if (dir == null) return rows;
            Fs.List(dir, delegate(string name, uint a, long size, DateTime wt)
            {
                Row r = new Row();
                r.Name = name; r.FullPath = Fs.Join(dir, name);
                if ((a & Fs.REPARSE) != 0) { r.Type = "Link (skipped)"; r.Size = 0; r.IsDir = (a & Fs.DIR) != 0; rows.Add(r); return; }
                if ((a & Fs.DIR) != 0)
                {
                    r.IsDir = true; r.Type = "Folder";
                    DirNode n = tree != null ? tree.Find(r.FullPath) : null;
                    r.Size = n != null ? n.Size : -1;
                    r.Date = n != null ? n.Newest : wt;
                }
                else
                {
                    r.Size = (a & Fs.CLOUD) != 0 ? 0 : size;
                    r.Date = wt;
                    string ext = Path.GetExtension(name);
                    r.Type = string.IsNullOrEmpty(ext) ? "File" : ext.TrimStart('.').ToUpperInvariant() + " file";
                }
                rows.Add(r);
            });
            return rows;
        }

        List<Row> ListRecycleBin(string path)
        {
            List<Row> rows = new List<Row>();
            try
            {
                foreach (string f in Directory.GetFiles(path, "$I*"))
                {
                    try
                    {
                        byte[] b = File.ReadAllBytes(f);
                        if (b.Length < 28) continue;
                        long ver = BitConverter.ToInt64(b, 0);
                        Row r = new Row();
                        r.Size = BitConverter.ToInt64(b, 8);
                        r.Date = DateTime.FromFileTime(BitConverter.ToInt64(b, 16));
                        string orig = ver >= 2 ? System.Text.Encoding.Unicode.GetString(b, 28, Math.Max(0, Math.Min(BitConverter.ToInt32(b, 24) * 2, b.Length - 28)))
                                               : System.Text.Encoding.Unicode.GetString(b, 24, Math.Min(520, b.Length - 24));
                        orig = orig.TrimEnd('\0');
                        r.Name = Path.GetFileName(orig);
                        r.FullPath = orig;
                        string data = Path.Combine(path, "$R" + Path.GetFileName(f).Substring(2));
                        r.IsDir = Directory.Exists(data);
                        r.Type = "Deleted " + (r.IsDir ? "folder" : "file") + " (date = when deleted)";
                        rows.Add(r);
                    }
                    catch { }
                }
            }
            catch { }
            return rows;
        }

        void FillRows(ListView lv, List<Row> rows)
        {
            rows = rows.OrderByDescending(r => r.Size).ThenBy(r => r.Name).ToList();
            long total = rows.Where(r => r.Size > 0).Sum(r => r.Size);
            lv.BeginUpdate();
            lv.Items.Clear();
            int shown = 0;
            foreach (Row r in rows)
            {
                if (++shown > 2000) break;
                string pct = total > 0 && r.Size > 0 ? (100.0 * r.Size / total).ToString("0.0") + " %" : "";
                ListViewItem li = new ListViewItem(new string[] { r.Name, Fmt.Size(r.Size), pct, Fmt.Age(r.Date), r.Type, r.FullPath });
                li.Tag = r;
                li.ImageKey = r.IsDir ? "folder" : IconKey(r.Name);
                lv.Items.Add(li);
            }
            if (rows.Count > 2000) lv.Items.Add(new ListViewItem("... and " + (rows.Count - 2000) + " more (smallest ones not shown)"));
            if (rows.Count == 0) lv.Items.Add(new ListViewItem("(empty)"));
            lv.EndUpdate();
        }

        // The icon in the middle of a row-high picture (the picture's height makes the rows 30 px high).
        void AddIcon(string key, Icon ic)
        {
            Size s = icons.ImageSize;
            Bitmap b = new Bitmap(s.Width, s.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b)) g.DrawIcon(ic, new Rectangle(0, (s.Height - s.Width) / 2, s.Width, s.Width));
            icons.Images.Add(key, b);
        }

        string IconKey(string name)
        {
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == "" || ext == ".exe" || ext == ".ico" || ext == ".lnk") ext = ext == "" ? ".file" : ext;
            string key = "x" + ext;
            if (!icons.Images.ContainsKey(key))
            {
                Icon ic = Native.SmallIcon("a" + ext, false);
                if (ic != null) AddIcon(key, ic);
            }
            return key;
        }

        void ShowInside(CleanItem it)
        {
            insideItem = it;
            insidePath = null;
            List<Row> rows = new List<Row>();
            string title = it.Name;
            if (it.Kind == Kind.Files)
            {
                foreach (string f in it.Files)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        Row r = new Row(); r.Name = fi.Name; r.FullPath = fi.FullName; r.Size = fi.Length; r.Date = fi.LastWriteTime; r.Type = "Setup file";
                        rows.Add(r);
                    }
                    catch { }
                }
                title = "These setup files will be deleted:";
            }
            else if (it.Kind == Kind.RecycleBin)
            {
                rows = ListRecycleBin(it.Paths[0]);
                title = "In the Recycle Bin (original names):";
            }
            else if (it.Paths.Count > 1)
            {
                foreach (string p in it.Paths)
                {
                    DirNode n = tree != null ? tree.Find(p) : null;
                    Row r = new Row(); r.Name = Path.GetFileName(p); r.FullPath = p; r.IsDir = true; r.Type = "Folder";
                    r.Size = n != null ? n.Size : -1; r.Date = n != null ? n.Newest : DateTime.MinValue;
                    rows.Add(r);
                }
                title = it.Name + "  -  " + it.Paths.Count + " folders (double-click to open)";
            }
            else if (it.Paths.Count == 1 && Directory.Exists(it.Paths[0]))
            {
                insidePath = Fs.Norm(it.Paths[0]);
                ShowInsideFolder(insidePath);
                return;
            }
            else if (it.Paths.Count == 1 && File.Exists(it.Paths[0]))
            {
                Row r = new Row(); r.Name = Path.GetFileName(it.Paths[0]); r.FullPath = it.Paths[0]; r.Size = it.Bytes; r.Type = "System file";
                rows.Add(r);
            }
            lblInside.Text = title;
            FillRows(lvInside, rows);
            btnUp.Enabled = false;
        }

        void ShowInsideFolder(string path)
        {
            insidePath = path;
            lblInside.Text = "Inside: " + path + "   (double-click a folder to open it)";
            FillRows(lvInside, ListFolder(path));
            btnUp.Enabled = insideItem != null && insideItem.Paths.Count > 0 &&
                !insideItem.Paths.Any(p => string.Equals(Fs.Norm(p), path, StringComparison.OrdinalIgnoreCase));
        }

        void InsideOpenSelected()
        {
            if (lvInside.SelectedItems.Count != 1) return;
            Row r = lvInside.SelectedItems[0].Tag as Row;
            if (r == null || !r.IsDir || insideItem == null || insideItem.Kind == Kind.RecycleBin) return;
            if (r.Type == "Link (skipped)") return;
            ShowInsideFolder(r.FullPath);
        }

        void InsideUp()
        {
            if (insidePath == null || insideItem == null) return;
            string parent = Path.GetDirectoryName(insidePath);
            if (parent == null) return;
            parent = Fs.Norm(parent);
            bool insideRoot = insideItem.Paths.Any(p => Safety.Under(parent, Fs.Norm(p)));
            if (insideRoot) ShowInsideFolder(parent);
            else ShowInside(insideItem);
        }

        string SelectedRowPath(ListView lv)
        {
            if (lv.SelectedItems.Count != 1) return null;
            Row r = lv.SelectedItems[0].Tag as Row;
            return r == null ? null : r.FullPath;
        }

        void OpenInExplorer(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
                else if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }

        // ------------------------------------------------------------ explore tab
        void FillTreeRoot()
        {
            tv.BeginUpdate();
            tv.Nodes.Clear();
            if (tree != null && tree.Root != null)
            {
                TreeNode root = MakeNode(tree.Root, tree.Root.Size);
                tv.Nodes.Add(root);
                root.Expand();
                tv.SelectedNode = root;
            }
            tv.EndUpdate();
        }

        TreeNode MakeNode(DirNode n, long parentSize)
        {
            string pct = parentSize > 0 && n.Parent != null ? "  " + (100.0 * n.Size / parentSize).ToString("0") + "%" : "";
            TreeNode t = new TreeNode(n.Name + "    " + Fmt.Size(n.Size) + pct + (n.Denied ? "   (no access)" : ""));
            t.Tag = n;
            t.ImageKey = t.SelectedImageKey = "folder";
            if (n.Children.Count > 0) t.Nodes.Add(new TreeNode("..."));
            return t;
        }

        void Tv_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            if (e.Node.Nodes.Count == 1 && e.Node.Nodes[0].Tag == null)
            {
                DirNode n = (DirNode)e.Node.Tag;
                e.Node.Nodes.Clear();
                foreach (DirNode c in n.Children.OrderByDescending(x => x.Size).Take(500))
                    e.Node.Nodes.Add(MakeNode(c, n.Size));
            }
        }

        void ExploreShow(TreeNode node)
        {
            DirNode n = node.Tag as DirNode;
            if (n == null) return;
            lblExplorePath.Text = n.Path + (n.Path.Length == 2 ? "\\" : "") + "    -    " + Fmt.Size(n.Size) + "  in  " + n.Files.ToString("N0") + " files";
            List<Row> rows = ListFolder(n.Path);
            FillRows(lvExplore, rows);
            map.SetRows(rows);
        }

        void ExploreOpenSelected() { ExploreOpen(SelectedRowPath(lvExplore)); }

        void ExploreOpen(string p)
        {
            TreeNode cur = tv.SelectedNode;
            if (p == null || cur == null || !Directory.Exists(p)) return;
            cur.Expand();
            foreach (TreeNode c in cur.Nodes)
            {
                DirNode n = c.Tag as DirNode;
                if (n != null && string.Equals(n.Path, Fs.Norm(p), StringComparison.OrdinalIgnoreCase)) { tv.SelectedNode = c; c.EnsureVisible(); return; }
            }
        }

        // ------------------------------------------------------------ clean
        void CleanClicked()
        {
            List<CleanItem> chosen = Checked();
            if (chosen.Count == 0)
            {
                MessageBox.Show(this, "Tick the items you want to clean first (the boxes on the left).", "PC Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool practice = chkPractice.Checked;
            using (ConfirmForm f = new ConfirmForm(chosen, practice))
                if (f.ShowDialog(this) != DialogResult.OK) { Logger.Write("Clean cancelled by user at the confirm window."); return; }
            RunClean(chosen, practice, false);
        }

        public void RunClean(List<CleanItem> chosen, bool practice, bool sync)
        {
            cleaning = true;
            SetBusy(true);
            tabs.SelectedTab = tabLog;
            string drive = scanDrive;
            ThreadStart work = delegate
            {
                long before = DriveFree(drive);
                long would = 0;
                Logger.Write(practice ? "=== PRACTICE RUN - nothing will be deleted ===" : "=== CLEAN STARTED ===");
                foreach (CleanItem it in chosen)
                {
                    Logger.Write("");
                    Logger.Write(">> " + it.Name + "  (" + Fmt.Size(it.Bytes) + ")");
                    try { would += CleanOne(it, practice); }
                    catch (Exception ex) { Logger.Write("   ERROR: " + ex.Message); }
                }
                long after = DriveFree(drive);
                string msg;
                if (practice)
                {
                    msg = "Practice finished - nothing was deleted.\n\nThis would free about " + Fmt.Size(would) +
                          ".\n\nTo clean for real: untick 'Practice mode' and press 'Clean selected...' again.";
                    Logger.Write("=== PRACTICE DONE. Would free about " + Fmt.Size(would) + " ===");
                }
                else
                {
                    msg = "Done!\n\nFree space on " + drive + "\\   " + Fmt.Size(before) + "  ->  " + Fmt.Size(after) +
                          "   (+" + Fmt.Size(Math.Max(0, after - before)) + ")\n\nThe drive will now be scanned again to show the new list.\nLog: " + Logger.LogFile;
                    Logger.Write("=== DONE. Free " + Fmt.Size(before) + " -> " + Fmt.Size(after) + " (+" + Fmt.Size(Math.Max(0, after - before)) + ") ===");
                }
                Action finish = delegate
                {
                    cleaning = false;
                    SetBusy(false);
                    lblNow.Text = "  " + (practice ? "Practice finished." : "Finished.");
                    ShowDriveUsage();
                    if (practice)
                    {
                        if (!SelfTest) MessageBox.Show(this, msg, "PC Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    // A real clean ends on the Home screen with the result in big letters, not on a pop-up.
                    long freed = Math.Max(0, after - before);
                    lastCleanMsg = freed > 0 ? "Done - " + Fmt.Size(freed) + " freed" : "Done - nothing could be freed (the files were in use)";
                    if (!SelfTest) { tabs.SelectedTab = tabHome; StartScan(); }
                };
                if (sync) finish(); else BeginInvoke(finish);
            };
            if (sync) work();
            else { Thread th = new Thread(work, 16 * 1024 * 1024); th.IsBackground = true; th.Start(); }
        }

        bool AskUser(string text, MessageBoxButtons buttons)
        {
            if (SelfTest) return false;
            DialogResult r = DialogResult.None;
            Invoke(new Action(delegate { r = MessageBox.Show(this, text, "PC Cleaner", buttons, MessageBoxIcon.Question); }));
            return r == DialogResult.Yes || r == DialogResult.OK;
        }

        long CleanOne(CleanItem it, bool practice)
        {
            long total = 0;
            switch (it.Kind)
            {
                case Kind.Cache:
                    foreach (string p in it.Paths)
                    {
                        if (!Safety.SafeToDelete(p, true)) { Logger.Write("   Skipped (protected place): " + p); continue; }
                        DateTime cut = it.OlderDays > 0 ? DateTime.Now.AddDays(-it.OlderDays) : DateTime.MaxValue;
                        total += CleanFolder(p, false, cut, practice);
                    }
                    break;

                case Kind.Folder:
                    {
                        string p = it.Paths[0];
                        if (!Safety.SafeToDelete(p, false)) { Logger.Write("   Skipped (protected place): " + p); break; }
                        Safety.RefreshRunning();
                        if (Safety.InUse(p)) { Logger.Write("   Skipped - a program from this folder is running. Close it and try again."); break; }
                        total += CleanFolder(p, true, DateTime.MaxValue, practice);
                    }
                    break;

                case Kind.RecycleBin:
                    if (practice) { Logger.Write("   Would empty the Recycle Bin of " + scanDrive + "  (" + Fmt.Size(it.Bytes) + ")"); total += it.Bytes; break; }
                    {
                        int hr = Native.SHEmptyRecycleBinW(IntPtr.Zero, scanDrive + "\\", 0x1 | 0x2 | 0x4);
                        Logger.Write(hr == 0 ? "   Recycle Bin emptied (" + Fmt.Size(it.Bytes) + ")" : "   Could not empty the Recycle Bin (code " + hr + ")");
                        if (hr == 0) total += it.Bytes;
                    }
                    break;

                case Kind.Files:
                    foreach (string f in it.Files)
                    {
                        if (!string.Equals(Fs.Norm(Path.GetDirectoryName(f)), Safety.Downloads, StringComparison.OrdinalIgnoreCase)) continue;
                        long len = 0;
                        try { len = new FileInfo(f).Length; } catch { }
                        if (practice) { Logger.Write("   Would delete  " + Fmt.Size(len).PadLeft(9) + "  " + f); total += len; continue; }
                        Fs.NowDeleting = f;
                        uint attr = 0;
                        try { attr = (uint)File.GetAttributes(f); } catch { }
                        if (Fs.DeleteOneFile(Fs.Norm(f), attr)) { Logger.Write("   Deleted  " + Fmt.Size(len).PadLeft(9) + "  " + f); total += len; }
                        else Logger.Write("   In use, skipped: " + f);
                    }
                    break;

                case Kind.Uninstall:
                    {
                        AppInfo a = it.App;
                        if (practice) { Logger.Write("   Would open the uninstaller of '" + a.Name + "':  " + a.UninstallString); total += it.Bytes; break; }
                        if (!AskUser("Open the uninstaller for '" + a.Name + "' now?\n\nThe app's own uninstall window will open. Follow its steps.", MessageBoxButtons.YesNo))
                        { Logger.Write("   Skipped (you said No)."); break; }
                        Logger.Write("   Starting uninstaller: " + a.UninstallString);
                        try { Apps.StartUninstaller(a.UninstallString); }
                        catch (Exception ex) { Logger.Write("   Could not start the uninstaller: " + ex.Message); break; }
                        AskUser("When the uninstall window of '" + a.Name + "' is completely finished, click OK.", MessageBoxButtons.OK);
                        if (a.StillInstalled()) { Logger.Write("   The app still looks installed (cancelled?). Nothing else done."); break; }
                        Logger.Write("   Uninstalled: " + a.Name);
                        total += it.Bytes;
                        if (a.Location != null && Directory.Exists(a.Location))
                        {
                            if (Safety.SafeToDelete(a.Location, false))
                            {
                                Stats st = Fs.Measure(a.Location);
                                if (AskUser("A leftover folder is still there:\n\n" + a.Location + "\n(" + Fmt.Size(st.Bytes) + ")\n\nDelete it too?", MessageBoxButtons.YesNo))
                                    CleanFolder(a.Location, true, DateTime.MaxValue, false);
                            }
                            else Logger.Write("   Leftover folder is in a protected place, not touched: " + a.Location);
                        }
                        Logger.Write("   Tip: press Scan again to see this app's leftover data folders.");
                    }
                    break;
            }
            return total;
        }

        // Deletes (or in practice, lists) everything inside root, one line per sub-folder so you can see what goes.
        long CleanFolder(string root, bool removeRoot, DateTime cut, bool practice)
        {
            string dir = Fs.Norm(root);
            long total = 0;
            List<string> subs = new List<string>();
            List<KeyValuePair<string, long>> files = new List<KeyValuePair<string, long>>();
            List<uint> attrs = new List<uint>();
            List<DateTime> times = new List<DateTime>();
            if (!Fs.List(dir, delegate(string name, uint a, long size, DateTime wt)
            {
                if ((a & Fs.REPARSE) != 0 || (a & Fs.CLOUD) != 0) return;
                if ((a & Fs.DIR) != 0) subs.Add(Fs.Join(dir, name));
                else { files.Add(new KeyValuePair<string, long>(Fs.Join(dir, name), size)); attrs.Add(a); times.Add(wt); }
            }))
            { Logger.Write("   Cannot open: " + dir); return 0; }

            Logger.Write("   Folder: " + dir);
            foreach (string s in subs)
            {
                if (practice)
                {
                    Stats st = cut == DateTime.MaxValue && tree != null && tree.Find(s) != null ? tree.StatsOf(s) : Fs.Measure(s, cut);
                    if (st.Files == 0) continue;
                    Logger.Write("     would delete  " + Fmt.Size(st.Bytes).PadLeft(9) + "  " + st.Files.ToString("N0").PadLeft(8) + " files   " + Path.GetFileName(s) + "\\");
                    total += st.Bytes;
                    continue;
                }
                DelStats ds = new DelStats();
                bool empty = Fs.DeleteRec(s, cut, ds, 0);
                if (empty) Native.RemoveDirectoryW(Fs.Lp(s));
                if (ds.Files == 0 && ds.Skipped == 0) continue;
                Logger.Write("     deleted  " + Fmt.Size(ds.Bytes).PadLeft(9) + "  " + ds.Files.ToString("N0").PadLeft(8) + " files   " + Path.GetFileName(s) + "\\" +
                             (ds.Skipped > 0 ? "   (" + ds.Skipped + " in use, kept)" : ""));
                total += ds.Bytes;
            }
            long fBytes = 0, fCount = 0, fSkip = 0;
            for (int i = 0; i < files.Count; i++)
            {
                if (times[i] >= cut) continue;
                if (practice) { fBytes += files[i].Value; fCount++; continue; }
                Fs.NowDeleting = files[i].Key;
                if (Fs.DeleteOneFile(files[i].Key, attrs[i])) { fBytes += files[i].Value; fCount++; }
                else fSkip++;
            }
            if (fCount > 0 || fSkip > 0)
                Logger.Write("     " + (practice ? "would delete  " : "deleted  ") + Fmt.Size(fBytes).PadLeft(9) + "  " + fCount.ToString("N0").PadLeft(8) +
                             " files   (loose files in this folder)" + (fSkip > 0 ? "   (" + fSkip + " in use, kept)" : ""));
            total += fBytes;
            if (removeRoot && !practice && Native.RemoveDirectoryW(Fs.Lp(dir))) Logger.Write("     folder removed: " + dir);
            if (!practice && Directory.Exists(dir) && removeRoot) Logger.Write("     Some files were in use. Restart the PC and clean again to finish.");
            return total;
        }

        // ------------------------------------------------------------ self test (for building only)
        public void RunSelfTest(string outDir)
        {
            SelfTest = true;
            Show();
            Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-home-empty.png"));
            // the hero text must stay clear of its button at every window size
            string lay = "";
            foreach (Size sz in new Size[] { MinimumSize, new Size(1100, 700), new Size(1700, 900), Size })
            {
                Size = sz; Application.DoEvents();
                lay += "hero layout at " + Width + "x" + Height + ": text ends " + lblHomeSub.Right + ", button starts " + btnHero.Left +
                       (lblHomeSub.Right <= btnHero.Left && lblHomeMsg.Right <= btnHero.Left ? "  OK" : "  OVERLAP") + Environment.NewLine;
            }
            File.WriteAllText(Path.Combine(outDir, "layout.txt"), lay);
            DateTime t0 = DateTime.Now;
            StartScan(true);
            Application.DoEvents();
            List<string> lines = new List<string>();
            lines.Add("scan seconds: " + (int)(DateTime.Now - t0).TotalSeconds + ", files: " + tree.FilesSeen + ", items: " + items.Count);
            foreach (CleanItem it in items) lines.Add(it.Group + " | " + it.Kind + " | " + it.Name + " | " + Fmt.Size(it.Bytes) + " | " + it.Note + " | sel=" + it.Selectable + " | " + it.PathText);
            File.WriteAllLines(Path.Combine(outDir, "selftest-items.txt"), lines.ToArray());

            lines.Add("big files: " + lvBig.Items.Count);
            tabs.SelectedTab = tabHome;
            Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-home.png"));
            Size keep = Size; Size = MinimumSize; Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-home-small.png"));
            Size = keep; Application.DoEvents();
            using (ConfirmForm cf = new ConfirmForm(items.Where(x => x.Group == Group.Safe && x.Kind == Kind.Cache).ToList(), false, true))
            {
                cf.Show(); Application.DoEvents();
                using (Bitmap bmp = new Bitmap(cf.Width, cf.Height)) { cf.DrawToBitmap(bmp, new Rectangle(0, 0, cf.Width, cf.Height)); bmp.Save(Path.Combine(outDir, "shot-confirm.png"), System.Drawing.Imaging.ImageFormat.Png); }
                cf.Hide();
            }
            tabs.SelectedTab = tabBig;
            Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-big.png"));
            tabs.SelectedTab = tabClean;
            Application.DoEvents();

            TickSafe(true);
            if (lvItems.Items.Count > 0) { lvItems.Items[0].Selected = true; lvItems.Focus(); }
            Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-clean.png"));

            tabs.SelectedTab = tabExplore;
            if (tv.Nodes.Count > 0) tv.SelectedNode = tv.Nodes[0];
            Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-explore.png"));

            tabs.SelectedTab = tabDup;
            cboDupMin.SelectedIndex = 1;
            Application.DoEvents();
            DupStart(true);   // read-only search, moves nothing
            Application.DoEvents();
            DupTick(true);    // only ticks boxes, the Move button is never pressed here
            Application.DoEvents();
            lines.Add("duplicate copies ticked: " + DupTicked().Count + " of " + lvDup.Items.Count + " rows in " + lvDup.Groups.Count + " groups");
            lines.Add("duplicate groups: " + dupGroups.Count + ", wasted: " + Fmt.Size(dupGroups.Sum(x => x.Wasted)) + ", skipped: " + (dupSearch != null ? dupSearch.Skipped : 0));
            File.WriteAllLines(Path.Combine(outDir, "selftest-items.txt"), lines.ToArray());
            Snap(Path.Combine(outDir, "shot-dup.png"));

            RunClean(Checked(), true, true);   // PRACTICE only - deletes nothing
            Application.DoEvents();
            Thread.Sleep(300);
            Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-log.png"));
            Close();
        }

        void Snap(string file)
        {
            using (Bitmap bmp = new Bitmap(Width, Height))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }

    // ------------------------------------------------------------ confirm window
    class ConfirmForm : Form
    {
        public List<CleanItem> Chosen;

        public ConfirmForm(List<CleanItem> chosen, bool practice) : this(chosen, practice, false) { }

        // pick = true: the list has tick boxes, so the user can untick items to keep.
        public ConfirmForm(List<CleanItem> chosen, bool practice, bool pick)
        {
            Chosen = chosen;
            Text = practice ? "Practice run - check the list" : pick ? "Clean the safe items" : "Delete these items?";
            Font = Ui.Body;
            Size = new Size(900, 540);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false;
            ShowInTaskbar = false;
            BackColor = Ui.Surface;
            ForeColor = Ui.Text;
            Ui.TitleBar(this);

            Label head = new Label();
            head.Dock = DockStyle.Top;
            head.Height = 56;
            head.Padding = new Padding(12, 8, 12, 0);
            head.Font = new Font("Segoe UI Semibold", 11f);
            // red only for the truly risky case; the safe quick clean stays calm
            head.BackColor = practice ? Ui.Success : pick ? Ui.Accent : Ui.Danger;
            head.ForeColor = Ui.On(head.BackColor);
            head.Text = practice
                ? "PRACTICE MODE - nothing will be deleted.\nYou will only see in the Activity log what WOULD be deleted."
                : pick ? "These safe items will be cleaned. Untick anything you want to keep.\nCleaned files do not go to the Recycle Bin. Close your browser first for the best result."
                : "These items will be deleted PERMANENTLY (they do NOT go to the Recycle Bin).\nClose these apps and programs before you continue.";

            FlatList lv = new FlatList();
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.Dock = DockStyle.Fill;
            lv.Columns.Add("Item", 330);
            lv.Columns.Add("Size", 85, HorizontalAlignment.Right);
            lv.Columns.Add("What will happen", 440);
            lv.CheckBoxes = pick;
            lv.SmallImageList = Ui.RowImages(1);
            Ui.StyleList(lv);
            foreach (CleanItem it in chosen)
            {
                ListViewItem li = new ListViewItem(new string[] { it.Name, Fmt.Size(it.Bytes), pick ? it.Note : it.WhatHappens });
                li.Tag = it;
                lv.Items.Add(li);
                if (pick) li.Checked = true;
            }
            if (pick) lv.Columns[2].Text = "What it is";
            FormClosing += delegate
            {
                if (!pick) return;
                List<CleanItem> l = new List<CleanItem>();
                foreach (ListViewItem li in lv.Items) if (li != null && li.Checked && li.Tag is CleanItem) l.Add((CleanItem)li.Tag);
                Chosen = l;
            };

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 96;
            Label total = new Label();
            total.Font = new Font("Segoe UI Semibold", 10.5f);
            total.AutoSize = true;
            total.Location = new Point(12, 10);
            total.Text = chosen.Count + " item(s)   -   up to " + Fmt.Size(chosen.Sum(x => x.Bytes)) + " can be freed";
            bottom.Controls.Add(total);

            CheckBox sure = new CheckBox();
            sure.AutoSize = true;
            sure.Location = new Point(14, 40);
            sure.Text = "I checked this list. Delete these items.";
            sure.Visible = !practice && !pick;

            Btn ok = new Btn();
            ok.Kind = BtnKind.Primary;
            ok.Fill = practice || pick ? Ui.Success : Ui.Danger;
            ok.Text = practice ? "Run practice" : "Delete now";
            ok.Size = new Size(pick ? 220 : 150, 40);
            ok.Font = Ui.Strong;
            ok.Enabled = practice || pick;
            ok.DialogResult = DialogResult.OK;
            ok.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            sure.CheckedChanged += delegate { ok.Enabled = sure.Checked; };
            if (pick)
            {
                // the button always says exactly what it will do
                Action refresh = delegate
                {
                    long sum = 0; int n = 0;
                    foreach (ListViewItem li in lv.Items)
                        if (li != null && li.Checked && li.Tag is CleanItem) { sum += ((CleanItem)li.Tag).Bytes; n++; }
                    total.Text = n + " item(s) ticked   -   up to " + Fmt.Size(sum) + " will be freed";
                    ok.Text = n == 0 ? "Nothing ticked" : "Clean " + Fmt.Size(sum) + " now";
                    ok.Enabled = n > 0;
                };
                lv.ItemChecked += delegate { refresh(); };
                refresh();
            }

            Btn cancel = new Btn();
            cancel.Text = "Cancel";
            cancel.Size = new Size(110, 40);
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;

            bottom.Controls.Add(sure);
            bottom.Controls.Add(ok);
            bottom.Controls.Add(cancel);
            bottom.Resize += delegate
            {
                ok.Location = new Point(bottom.Width - ok.Width - 14, bottom.Height - ok.Height - 14);
                cancel.Location = new Point(ok.Left - cancel.Width - 10, ok.Top);
            };
            AcceptButton = null;
            CancelButton = cancel;

            Controls.Add(lv);
            Controls.Add(bottom);
            Controls.Add(head);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string appDir = Path.GetDirectoryName(Application.ExecutablePath);
            Safety.Init(appDir);
            Logger.Init(appDir);
            Logger.Write("PC Cleaner 1.3 started.");
            // A small screen glitch must never show a scary crash window: write it to the log and go on.
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Logger.Write("UI error: " + e.Exception); };
            MainForm f = new MainForm();
            if (args.Length >= 2 && args[0] == "--selftest")
            {
                f.Show();
                Application.DoEvents();
                f.RunSelfTest(args[1]);
                return;
            }
            Application.Run(f);
        }
    }
}
