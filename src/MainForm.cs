// PC Cleaner - main window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PcCleaner
{
    class Row { public string Name, Type, FullPath; public long Size; public DateTime Date; public bool IsDir; }

    class DriveChoice
    {
        public string Letter, Label;
        public long Free, Total;
        public override string ToString() { return Label; }
    }

    public class MainForm : Form
    {
        static readonly Color SafeBack = Color.FromArgb(230, 247, 233);
        static readonly Color ReviewBack = Color.FromArgb(255, 247, 222);
        static readonly Color KeepBack = Color.FromArgb(235, 241, 250);
        static readonly Color Accent = Color.FromArgb(0, 120, 212);

        ComboBox cboDrive;
        Button btnScan, btnStop, btnClean, btnSelectSafe, btnClearSel, btnUp, btnOpen, btnExploreOpen, btnLogFolder, btnQuickClean, btnShowReview, btnShowBig;
        ProgressBar barScan, barUsage;
        Label lblStatus, lblDrive, lblSelected, lblInside, lblExplorePath, lblNow, lblHomeMsg, lblSafeSize, lblReviewSize, lblKeepSize;
        CheckBox chkPractice;
        TabControl tabs;
        TabPage tabHome, tabClean, tabBig, tabExplore, tabLog;
        ListView lvItems, lvInside, lvExplore, lvBig;
        bool haveScan;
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
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(1280, 820);
            MinimumSize = new Size(980, 640);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            icons = new ImageList();
            icons.ColorDepth = ColorDepth.Depth32Bit;
            icons.ImageSize = new Size(16, 16);
            Icon fi = Native.SmallIcon("folder", true);
            if (fi != null) icons.Images.Add("folder", fi);

            BuildTabs();
            BuildTop();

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
            top.Height = 112;
            top.BackColor = Color.White;

            Label title = new Label();
            title.Text = "PC Cleaner";
            title.Font = new Font("Segoe UI Semibold", 18f);
            title.ForeColor = Accent;
            title.AutoSize = true;
            title.Location = new Point(14, 8);
            top.Controls.Add(title);

            Label steps = new Label();
            steps.Text = "1. Pick a drive    2. Press Scan    3. Press 'Clean these now'  (or choose items yourself in the second tab)";
            steps.ForeColor = Color.DimGray;
            steps.AutoSize = true;
            steps.Location = new Point(170, 20);
            top.Controls.Add(steps);

            Label ld = new Label();
            ld.Text = "Drive:";
            ld.AutoSize = true;
            ld.Location = new Point(16, 59);
            top.Controls.Add(ld);

            cboDrive = new ComboBox();
            cboDrive.DropDownStyle = ComboBoxStyle.DropDownList;
            cboDrive.Location = new Point(66, 55);
            cboDrive.Width = 400;
            cboDrive.SelectedIndexChanged += delegate { ShowDriveUsage(); };
            top.Controls.Add(cboDrive);

            btnScan = MakeButton("Scan", 476, 52, 110, true);
            btnScan.Click += delegate { StartScan(); };
            top.Controls.Add(btnScan);

            btnStop = MakeButton("Stop", 592, 52, 80, false);
            btnStop.Enabled = false;
            btnStop.Click += delegate { if (tree != null) tree.Cancel = true; };
            top.Controls.Add(btnStop);

            barScan = new ProgressBar();
            barScan.Style = ProgressBarStyle.Marquee;
            barScan.MarqueeAnimationSpeed = 0;
            barScan.Location = new Point(682, 58);
            barScan.Size = new Size(120, 18);
            top.Controls.Add(barScan);

            lblStatus = new Label();
            lblStatus.Location = new Point(810, 58);
            lblStatus.Size = new Size(440, 22);
            lblStatus.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            lblStatus.AutoEllipsis = true;
            lblStatus.ForeColor = Color.DimGray;
            lblStatus.Text = "Press Scan. Scanning only reads - nothing is deleted.";
            top.Controls.Add(lblStatus);

            barUsage = new ProgressBar();
            barUsage.Location = new Point(66, 88);
            barUsage.Size = new Size(400, 12);
            top.Controls.Add(barUsage);

            lblDrive = new Label();
            lblDrive.Location = new Point(476, 84);
            lblDrive.AutoSize = true;
            top.Controls.Add(lblDrive);

            Controls.Add(top);
        }

        Button MakeButton(string text, int x, int y, int w, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 32);
            b.FlatStyle = FlatStyle.Flat;
            if (primary)
            {
                b.BackColor = Accent; b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Accent;
                b.Font = new Font("Segoe UI Semibold", 9.5f);
            }
            else b.BackColor = Color.WhiteSmoke;
            return b;
        }

        ListView MakeList(bool checks)
        {
            ListView lv = new ListView();
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.HideSelection = false;
            lv.CheckBoxes = checks;
            lv.Dock = DockStyle.Fill;
            lv.SmallImageList = icons;
            return lv;
        }

        void BuildTabs()
        {
            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(14, 5);
            tabHome = new TabPage("  Home  ");
            tabClean = new TabPage("  Choose what to clean  ");
            tabBig = new TabPage("  Biggest files  ");
            tabExplore = new TabPage("  Explore drive (what is inside)  ");
            tabLog = new TabPage("  Activity log  ");
            tabs.TabPages.Add(tabHome);
            tabs.TabPages.Add(tabClean);
            tabs.TabPages.Add(tabBig);
            tabs.TabPages.Add(tabExplore);
            tabs.TabPages.Add(tabLog);
            BuildHome();
            BuildBig();

            // ---- Clean tab
            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Horizontal;
            split.SplitterWidth = 6;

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
            bottom.Height = 54;
            bottom.BackColor = Color.White;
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
            es.SplitterWidth = 6;
            tv = new TreeView();
            tv.Dock = DockStyle.Fill;
            tv.ImageList = icons;
            tv.HideSelection = false;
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
            es.Panel2.Controls.Add(eb);

            Label enote = new Label();
            enote.Dock = DockStyle.Bottom;
            enote.Height = 28;
            enote.TextAlign = ContentAlignment.MiddleLeft;
            enote.ForeColor = Color.DimGray;
            enote.Text = "  View only. Biggest folders are at the top. To delete your own files, use 'Open in Explorer'.";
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
            txtLog.BackColor = Color.White;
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

            Controls.Add(tabs);
        }

        // ------------------------------------------------------------ home (simple view)
        Panel MakeCard(Color back, Color accent, string title, string desc, string btnText, out Label sizeLabel, out Button btn)
        {
            Panel p = new Panel();
            p.Size = new Size(380, 250);
            p.Dock = DockStyle.Fill;
            p.Margin = new Padding(8);
            p.BackColor = back;

            Label t = new Label();
            t.Text = title;
            t.Font = new Font("Segoe UI Semibold", 11f);
            t.ForeColor = accent;
            t.AutoSize = true;
            t.Location = new Point(16, 14);

            sizeLabel = new Label();
            sizeLabel.Text = "-";
            sizeLabel.Font = new Font("Segoe UI Semibold", 26f);
            sizeLabel.AutoSize = true;
            sizeLabel.Location = new Point(12, 40);

            Label d = new Label();
            d.Text = desc;
            d.ForeColor = Color.FromArgb(60, 60, 60);
            d.Location = new Point(16, 100);
            d.Size = new Size(348, 66);
            d.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

            btn = MakeButton(btnText, 16, 176, 230, true);
            btn.Size = new Size(230, 40);
            btn.BackColor = accent;
            btn.FlatAppearance.BorderColor = accent;
            btn.Enabled = false;

            p.Controls.Add(t);
            p.Controls.Add(sizeLabel);
            p.Controls.Add(d);
            p.Controls.Add(btn);
            return p;
        }

        void BuildHome()
        {
            tabHome.BackColor = Color.White;

            lblHomeMsg = new Label();
            lblHomeMsg.Dock = DockStyle.Top;
            lblHomeMsg.Height = 60;
            lblHomeMsg.Padding = new Padding(18, 0, 0, 0);
            lblHomeMsg.TextAlign = ContentAlignment.MiddleLeft;
            lblHomeMsg.Font = new Font("Segoe UI", 13f);
            lblHomeMsg.Text = "Press the blue Scan button above to start. Scanning only looks - it deletes nothing.";

            TableLayoutPanel cards = new TableLayoutPanel();
            cards.Dock = DockStyle.Top;
            cards.Height = 290;
            cards.Padding = new Padding(8);
            cards.ColumnCount = 3;
            cards.RowCount = 1;
            for (int i = 0; i < 3; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            cards.Controls.Add(MakeCard(SafeBack, Color.FromArgb(16, 124, 16), "SAFE TO CLEAN",
                "Caches and temporary files. They rebuild themselves.\nYour own files, passwords and apps are not touched.",
                "Clean these now", out lblSafeSize, out btnQuickClean), 0, 0);
            cards.Controls.Add(MakeCard(ReviewBack, Color.FromArgb(176, 112, 0), "CHECK FIRST",
                "Big apps and data folders you may not need any more.\nYou look at each one and decide yourself.",
                "Show me the list", out lblReviewSize, out btnShowReview), 1, 0);
            cards.Controls.Add(MakeCard(KeepBack, Accent, "YOUR FILES AND WINDOWS",
                "Documents, photos, videos and Windows itself.\nNever deleted here. See which files are the biggest.",
                "Show biggest files", out lblKeepSize, out btnShowBig), 2, 0);

            btnQuickClean.Click += delegate { QuickClean(); };
            btnShowReview.Click += delegate
            {
                tabs.SelectedTab = tabClean;
                foreach (ListViewItem li in lvItems.Items)
                    if (((CleanItem)li.Tag).Group == Group.Review) { li.EnsureVisible(); li.Selected = true; lvItems.Focus(); break; }
            };
            btnShowBig.Click += delegate { tabs.SelectedTab = tabBig; };

            Panel tools = new Panel();
            tools.Dock = DockStyle.Top;
            tools.Height = 92;
            Label tl = new Label();
            tl.Text = "Need even more space? These are Windows' own tools:";
            tl.Font = new Font("Segoe UI Semibold", 9.5f);
            tl.AutoSize = true;
            tl.Location = new Point(18, 12);
            tools.Controls.Add(tl);
            Button b1 = MakeButton("Windows Storage settings", 18, 42, 210, false);
            b1.Click += delegate { StartTool("ms-settings:storagesense"); };
            Button b2 = MakeButton("Uninstall apps (Windows)", 236, 42, 210, false);
            b2.Click += delegate { StartTool("ms-settings:appsfeatures"); };
            Button b3 = MakeButton("Disk Cleanup", 454, 42, 140, false);
            b3.Click += delegate { StartTool("cleanmgr.exe"); };
            tools.Controls.Add(b1); tools.Controls.Add(b2); tools.Controls.Add(b3);

            Label help = new Label();
            help.Dock = DockStyle.Fill;
            help.Padding = new Padding(18, 6, 18, 0);
            help.ForeColor = Color.DimGray;
            help.Text = "Good to know\n\n" +
                "-  Nothing is deleted until you press a Clean button and confirm.\n" +
                "-  Windows, Program Files, Documents, Desktop, Pictures, Videos, Music and OneDrive are never touched.\n" +
                "-  Files that are in use are skipped. Close your browser and apps first for the best result.\n" +
                "-  Cleaned files do not go to the Recycle Bin.";

            tabHome.Controls.Add(help);
            tabHome.Controls.Add(tools);
            tabHome.Controls.Add(cards);
            tabHome.Controls.Add(lblHomeMsg);
        }

        void StartTool(string what)
        {
            try { Process.Start(what); }
            catch (Exception ex) { MessageBox.Show(this, "Could not open it: " + ex.Message, "PC Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }

        void UpdateHome()
        {
            long safe = items.Where(x => x.Group == Group.Safe && x.Selectable && (x.Kind == Kind.Cache || x.Kind == Kind.RecycleBin)).Sum(x => x.Bytes);
            long review = items.Where(x => x.Group == Group.Review && x.Selectable).Sum(x => x.Bytes);
            long keep = items.Where(x => x.Group == Group.Keep).Sum(x => x.Bytes);
            lblSafeSize.Text = Fmt.Size(safe);
            lblReviewSize.Text = Fmt.Size(review);
            lblKeepSize.Text = Fmt.Size(keep);
            btnQuickClean.Enabled = haveScan && !busy && safe > 0;
            btnShowReview.Enabled = haveScan && !busy;
            btnShowBig.Enabled = haveScan && !busy;
            lblHomeMsg.Text = safe >= 100L * 1024 * 1024
                ? "Scan finished. You can free about " + Fmt.Size(safe) + " right now - press 'Clean these now'."
                : "Scan finished. The safe items are already clean. Look at 'Check first' or 'Biggest files' to free more.";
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
            lv.Columns.Add("% of here", 80, HorizontalAlignment.Right);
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
            lblDrive.ForeColor = used >= 90 ? Color.Firebrick : Color.DimGray;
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
            cboDrive.Enabled = !b;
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
        }

        void UpdateProgress()
        {
            if (cleaning) { lblNow.Text = "  Now: " + Fs.NowDeleting; return; }
            if (!busy || tree == null) return;
            int secs = (int)(DateTime.Now - scanStart).TotalSeconds;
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
            lblHomeMsg.Text = "Scanning... this takes about a minute. Nothing is deleted.";
            lvBig.Items.Clear();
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
            if (err != null) { lblStatus.Text = lblHomeMsg.Text = "Scan error: " + err.Message; Logger.Write("Scan error: " + err); return; }
            if (t.Cancel || res == null) { lblStatus.Text = "Scan stopped."; lblHomeMsg.Text = "Scan stopped. Press Scan to try again."; Logger.Write("Scan stopped by user."); return; }
            items = res;
            FillItems();
            FillTreeRoot();
            FillBig(t);
            haveScan = true;
            UpdateHome();
            long safe = items.Where(x => x.Group == Group.Safe).Sum(x => x.Bytes);
            long review = items.Where(x => x.Group == Group.Review && x.Selectable).Sum(x => x.Bytes);
            lblStatus.Text = "Done in " + secs + "s.  " + Interlocked.Read(ref t.FilesSeen).ToString("N0") + " files.  Safe to clean: " + Fmt.Size(safe) + "   To review: " + Fmt.Size(review);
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
                li.BackColor = it.Group == Group.Safe ? SafeBack : it.Group == Group.Review ? ReviewBack : KeepBack;
                if (!it.Selectable) li.ForeColor = Color.Gray;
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
            if (c.Count == 0) { lblSelected.Text = "Nothing ticked yet"; lblSelected.ForeColor = Color.DimGray; return; }
            lblSelected.Text = c.Count + " item(s) ticked  -  up to " + Fmt.Size(c.Sum(x => x.Bytes)) + " can be freed";
            lblSelected.ForeColor = Color.FromArgb(16, 124, 16);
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

        string IconKey(string name)
        {
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == "" || ext == ".exe" || ext == ".ico" || ext == ".lnk") ext = ext == "" ? ".file" : ext;
            string key = "x" + ext;
            if (!icons.Images.ContainsKey(key))
            {
                Icon ic = Native.SmallIcon("a" + ext, false);
                if (ic != null) icons.Images.Add(key, ic);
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
            FillRows(lvExplore, ListFolder(n.Path));
        }

        void ExploreOpenSelected()
        {
            string p = SelectedRowPath(lvExplore);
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
                    if (!SelfTest) MessageBox.Show(this, msg, "PC Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    if (!practice && !SelfTest) { tabs.SelectedTab = tabHome; StartScan(); }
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
            if (tv.Nodes.Count > 0 && tv.Nodes[0].Nodes.Count > 0) tv.SelectedNode = tv.Nodes[0].Nodes[0];
            Application.DoEvents();
            Snap(Path.Combine(outDir, "shot-explore.png"));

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
            Text = practice ? "Practice run - check the list" : "Delete these items?";
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(900, 540);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false;
            ShowInTaskbar = false;

            Label head = new Label();
            head.Dock = DockStyle.Top;
            head.Height = 56;
            head.Padding = new Padding(12, 8, 12, 0);
            head.Font = new Font("Segoe UI Semibold", 11f);
            head.ForeColor = Color.White;
            head.BackColor = practice ? Color.FromArgb(16, 124, 16) : Color.Firebrick;
            head.Text = practice
                ? "PRACTICE MODE - nothing will be deleted.\nYou will only see in the Activity log what WOULD be deleted."
                : pick ? "These safe items will be cleaned PERMANENTLY (they do NOT go to the Recycle Bin).\nUntick anything you want to keep. Close your browser and apps first."
                : "These items will be deleted PERMANENTLY (they do NOT go to the Recycle Bin).\nClose these apps and programs before you continue.";

            ListView lv = new ListView();
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.Dock = DockStyle.Fill;
            lv.Columns.Add("Item", 330);
            lv.Columns.Add("Size", 85, HorizontalAlignment.Right);
            lv.Columns.Add("What will happen", 440);
            lv.CheckBoxes = pick;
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
                foreach (ListViewItem li in lv.Items) if (li.Checked) l.Add((CleanItem)li.Tag);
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
            sure.Visible = !practice;

            Button ok = new Button();
            ok.Text = practice ? "Run practice" : "Delete now";
            ok.Size = new Size(150, 36);
            ok.FlatStyle = FlatStyle.Flat;
            ok.BackColor = practice ? Color.FromArgb(16, 124, 16) : Color.Firebrick;
            ok.ForeColor = Color.White;
            ok.Font = new Font("Segoe UI Semibold", 10f);
            ok.Enabled = practice;
            ok.DialogResult = DialogResult.OK;
            ok.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            sure.CheckedChanged += delegate { ok.Enabled = sure.Checked; };

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.Size = new Size(110, 36);
            cancel.FlatStyle = FlatStyle.Flat;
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
            Logger.Write("PC Cleaner 1.1 started.");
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
