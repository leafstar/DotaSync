// Dota 设置同步 —— the window: accounts on the left, what differs from the standard on the right, and the buttons.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

class MainWindow : Window
{
    static readonly Brush Ink = Hex("#1F2328"), Soft = Hex("#6B7280"), Line = Hex("#E3E5E8"), Page = Hex("#F3F4F6"),
        Accent = Hex("#B8352A"), Good = Hex("#2E7D32"), Warn = Hex("#B45309"), Bad = Hex("#B91C1C"), TagBg = Hex("#EEF0F3");
    const string AppTitle = "Dota 设置同步";

    readonly ControlTemplate buttonTemplate = ButtonTemplate();
    TextBlock stdLine, title, sub, status, emptyNote, gameNote;
    Button saveStdBtn, restoreBtn, adoptBtn, undoBtn, allBtn, noneBtn;
    ListBox list;
    StackPanel rowsPanel;
    Grid columnHeader;
    ScrollViewer rowsScroll;
    public readonly FrameworkElement Root;

    List<Account> accounts = new List<Account>();
    Dictionary<string, List<Diff>> diffs = new Dictionary<string, List<Diff>>();
    List<Row> rows = new List<Row>();
    List<Sect> sects = new List<Sect>();
    string shownFor, shownSig, statusText;
    bool statusIsError, dota, building, syncing;
    HistoryEntry lastUndo;
    readonly DispatcherTimer timer;

    class Row { public string Id; public List<Diff> Ds; public CheckBox Box; public Sect S; }
    class Sect { public string Name; public List<Row> Rows = new List<Row>(); public CheckBox Box; }

    public MainWindow()
    {
        Title = AppTitle;
        Width = 1120; Height = 740; MinWidth = 900; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;  // (no Icon set: WPF takes the exe's own)

        // ---- top: the standard
        stdLine = T("", 13, Soft);
        saveStdBtn = Btn("把选中的号整个存为标准", false);
        saveStdBtn.Click += delegate { SaveStandard(); };
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var stdText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stdText.Children.Add(T("标准", 16, Ink, FontWeights.SemiBold));
        stdText.Children.Add(stdLine);
        top.Children.Add(stdText);
        Grid.SetColumn(saveStdBtn, 1); saveStdBtn.Margin = new Thickness(0); saveStdBtn.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(saveStdBtn);
        var topCard = Card(top); topCard.Padding = new Thickness(18, 12, 14, 12);

        // ---- left: accounts
        list = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        list.SelectionChanged += delegate { if (!building) ShowSelected(false); };
        var left = new DockPanel();
        var lh = T("账号", 13, Soft); lh.Margin = new Thickness(10, 10, 10, 4); DockPanel.SetDock(lh, Dock.Top);
        left.Children.Add(lh); left.Children.Add(list);
        var leftCard = Card(left); leftCard.Padding = new Thickness(4);

        // ---- right: differences
        title = T("", 17, Ink, FontWeights.SemiBold);
        sub = T("", 13, Soft); sub.Margin = new Thickness(0, 2, 0, 0);
        allBtn = Btn("全选", false); noneBtn = Btn("全不选", false);
        allBtn.Padding = noneBtn.Padding = new Thickness(10, 4, 10, 4);
        allBtn.Click += delegate { SetAll(true); };
        noneBtn.Click += delegate { SetAll(false); };
        var head = new Grid { Margin = new Thickness(18, 14, 14, 8) };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ht = new StackPanel(); ht.Children.Add(title); ht.Children.Add(sub);
        head.Children.Add(ht);
        var sel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        sel.Children.Add(allBtn); noneBtn.Margin = new Thickness(0); sel.Children.Add(noneBtn);
        Grid.SetColumn(sel, 1); head.Children.Add(sel);

        gameNote = T("", 12.5, Warn); gameNote.Margin = new Thickness(18, 0, 14, 6); gameNote.TextWrapping = TextWrapping.Wrap;

        columnHeader = Columns(T("项目", 12.5, Soft), T("这个号现在", 12.5, Soft), T("标准", 12.5, Soft));
        rowsPanel = new StackPanel { Margin = new Thickness(10, 0, 10, 8) };
        rowsScroll = new ScrollViewer { Content = rowsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        // the column titles line up with the rows below, whether or not the scroll bar is showing
        Action alignColumns = () => columnHeader.Margin = new Thickness(10 + 24 + 21, 0,
            10 + (rowsScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0), 4);
        alignColumns();
        rowsScroll.ScrollChanged += delegate { alignColumns(); };
        emptyNote = T("", 15, Soft); emptyNote.TextAlignment = TextAlignment.Center; emptyNote.TextWrapping = TextWrapping.Wrap;
        emptyNote.HorizontalAlignment = HorizontalAlignment.Center; emptyNote.VerticalAlignment = VerticalAlignment.Center; emptyNote.Margin = new Thickness(30);
        var middle = new Grid(); middle.Children.Add(rowsScroll); middle.Children.Add(emptyNote);

        restoreBtn = Btn("恢复成标准", true);
        adoptBtn = Btn("设为标准", false);
        undoBtn = Btn("撤销上一步", false);
        var folderBtn = Btn("打开存档文件夹", false);
        restoreBtn.Click += delegate { Restore(); };
        adoptBtn.Click += delegate { Adopt(); };
        undoBtn.Click += delegate { Undo(); };
        folderBtn.Click += delegate { OpenFolder(); };
        restoreBtn.ToolTip = "把勾选的项改回标准里的样子（朋友改了键，就用这个）";
        adoptBtn.ToolTip = "把勾选的项按这个号现在的样子写进标准（你自己有意改的，就用这个）";
        var actions = new Grid { Margin = new Thickness(18, 8, 14, 14) };
        actions.ColumnDefinitions.Add(new ColumnDefinition());
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var a1 = new StackPanel { Orientation = Orientation.Horizontal };
        a1.Children.Add(restoreBtn); a1.Children.Add(adoptBtn);
        var a2 = new StackPanel { Orientation = Orientation.Horizontal };
        a2.Children.Add(undoBtn); folderBtn.Margin = new Thickness(0); a2.Children.Add(folderBtn);
        actions.Children.Add(a1); Grid.SetColumn(a2, 1); actions.Children.Add(a2);

        var right = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); right.Children.Add(head);
        DockPanel.SetDock(gameNote, Dock.Top); right.Children.Add(gameNote);
        DockPanel.SetDock(columnHeader, Dock.Top); right.Children.Add(columnHeader);
        var sep = new Border { Height = 1, Background = Line, Margin = new Thickness(14, 0, 14, 0) };
        DockPanel.SetDock(sep, Dock.Top); right.Children.Add(sep);
        var sep2 = new Border { Height = 1, Background = Line, Margin = new Thickness(14, 0, 14, 0) };
        DockPanel.SetDock(actions, Dock.Bottom); right.Children.Add(actions);
        DockPanel.SetDock(sep2, Dock.Bottom); right.Children.Add(sep2);
        right.Children.Add(middle);
        var rightCard = Card(right);

        var center = new Grid { Margin = new Thickness(0, 12, 0, 10) };
        center.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        center.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        center.ColumnDefinitions.Add(new ColumnDefinition());
        center.Children.Add(leftCard); Grid.SetColumn(rightCard, 2); center.Children.Add(rightCard);

        // ---- bottom: status and the two things worth knowing
        status = T("", 13, Ink); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 0, 0, 4);
        var hint = T("朋友改的 → 勾上，点「恢复成标准」；你自己有意改的 → 勾上，点「设为标准」。每次改动前都会备份，可以撤销。\n" +
            "朋友在别的电脑上玩过你的号：先在这台电脑上启动一次 Dota，让 Steam 把改动同步下来，退出游戏后再恢复。\n" +
            "恢复后第一次启动 Dota 时，如果 Steam 提示云存档冲突，选「本地」那份。", 12, Soft);
        hint.TextWrapping = TextWrapping.Wrap; hint.LineHeight = 18;
        var bottom = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
        bottom.Children.Add(status); bottom.Children.Add(hint);

        var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        DockPanel.SetDock(topCard, Dock.Top); root.Children.Add(topCard);
        DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        root.Children.Add(center);
        var outer = new Border { Background = Page, Child = root };
        TextElement.SetFontFamily(outer, new FontFamily("Microsoft YaHei UI"));
        TextElement.SetFontSize(outer, 13);
        TextElement.SetForeground(outer, Ink);
        Root = outer;
        Content = outer;

        Refresh();
        Activated += delegate { Refresh(); };
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += delegate
        {
            bool now = Store.DotaRunning();
            if (now == dota) return;
            dota = now;
            if (now) UpdateButtons(); else Refresh();  // it has just written its settings: look again
        };
        timer.Start();
    }

    // ------------------------------------------------------------------ reading everything again
    void Refresh()
    {
        dota = Store.DotaRunning();
        string selId = SelectedId();
        try
        {
            accounts = Store.Accounts();
            string from = Store.StandardFrom;
            accounts = accounts.OrderBy(a => a.Id == from ? 0 : 1).ThenByDescending(a => a.LastPlayed).ToList();
            diffs = new Dictionary<string, List<Diff>>();
            foreach (var a in accounts)
            {
                try { diffs[a.Id] = Store.Compare(a); }
                catch (Exception ex) { diffs[a.Id] = null; Report("读 " + a.Name + " 的设置时出错：" + ex.Message, true); }
            }
        }
        catch (Exception ex) { Report("读取出错：" + ex.Message, true); }

        try { lastUndo = Store.LastUndoable(); } catch { lastUndo = null; }
        stdLine.Text = Store.HasStandard ? Store.StandardSummary : "还没有标准：在左边选中你的主号，点右边这个按钮。";
        building = true;
        list.Items.Clear();
        foreach (var a in accounts) list.Items.Add(new ListBoxItem { Tag = a.Id, Content = AccountItem(a), Padding = new Thickness(10, 7, 10, 7) });
        int idx = accounts.FindIndex(a => a.Id == selId);
        if (idx < 0) idx = accounts.Count > 0 ? 0 : -1;
        list.SelectedIndex = idx;
        building = false;
        ShowSelected(true);
    }

    FrameworkElement AccountItem(Account a)
    {
        var p = new StackPanel();
        var l1 = new WrapPanel();
        var name = T(a.Name, 14, Ink, FontWeights.SemiBold); name.Margin = new Thickness(0, 0, 6, 0);
        l1.Children.Add(name);
        if (a.Id == Store.StandardFrom) l1.Children.Add(Pill("主号", Accent, Brushes.White));
        if (a.LoggedIn) l1.Children.Add(Pill(dota ? "游戏中" : "当前登录", TagBg, Ink));
        p.Children.Add(l1);
        List<Diff> ds; diffs.TryGetValue(a.Id, out ds);
        string state; Brush color;
        if (!Store.HasStandard) { state = ""; color = Soft; }
        else if (ds == null) { state = "读取出错"; color = Bad; }
        else if (ds.Count == 0) { state = "和标准一致"; color = Good; }
        else { state = RowCount(ds) + " 处不同"; color = Warn; }
        var l2 = new TextBlock { Margin = new Thickness(0, 2, 0, 0) };
        if (state.Length > 0) { l2.Inlines.Add(new System.Windows.Documents.Run(state) { Foreground = color }); l2.Inlines.Add(new System.Windows.Documents.Run("  ·  ") { Foreground = Soft }); }
        l2.Inlines.Add(new System.Windows.Documents.Run(a.LastPlayed == DateTime.MinValue ? "没有设置文件" : "改动于 " + When(a.LastPlayed)) { Foreground = Soft });
        l2.FontSize = 12.5;
        p.Children.Add(l2);
        return p;
    }

    static int RowCount(List<Diff> ds) { return ds.Select(d => d.Row ?? d.Key).Distinct().Count(); }

    static string When(DateTime t)
    {
        if (t.Date == DateTime.Today) return "今天 " + t.ToString("HH:mm");
        if (t.Date == DateTime.Today.AddDays(-1)) return "昨天 " + t.ToString("HH:mm");
        return t.Year == DateTime.Today.Year ? t.ToString("M月d日 HH:mm") : t.ToString("yyyy年M月d日");
    }

    string SelectedId() { var it = list.SelectedItem as ListBoxItem; return it == null ? null : (string)it.Tag; }
    Account Selected() { string id = SelectedId(); return accounts.FirstOrDefault(a => a.Id == id); }

    public void Select(string id)
    {
        for (int i = 0; i < list.Items.Count; i++) if ((string)((ListBoxItem)list.Items[i]).Tag == id) list.SelectedIndex = i;
    }

    // ------------------------------------------------------------------ the right side
    void ShowSelected(bool keep)
    {
        var a = Selected();
        List<Diff> ds = null;
        if (a != null) diffs.TryGetValue(a.Id, out ds);
        string sig = a == null ? "" : a.Id + "\n" + (ds == null ? "x" : string.Join("\n", ds.Select(d => d.Key + "\u001c" + d.Cur + "\u001c" + d.Std)));
        if (keep && sig == shownSig) { UpdateButtons(); return; }

        // rows that were unticked stay unticked if they are still there
        var off = new HashSet<string>(a != null && a.Id == shownFor ? rows.Where(r => r.Box.IsChecked != true).Select(r => r.Id) : Enumerable.Empty<string>());
        shownFor = a == null ? null : a.Id; shownSig = sig;
        rows = new List<Row>(); sects = new List<Sect>();
        rowsPanel.Children.Clear();
        rowsScroll.ScrollToTop();

        if (a == null) { title.Text = "没有找到账号"; sub.Text = "Steam 的 userdata 文件夹里没有 Dota 2 的设置：" + Store.UserData; }
        else
        {
            title.Text = a.Name;
            sub.Text = "账号 ID " + a.Id + (a.Id == Store.StandardFrom ? " · 主号（标准就是从这个号存的）" : "") +
                (a.LastPlayed == DateTime.MinValue ? "" : " · 设置文件最后改动：" + When(a.LastPlayed));
        }
        if (a != null && ds != null)
        {
            foreach (var d in ds)
            {
                var s = sects.FirstOrDefault(x => x.Name == d.Section);
                if (s == null) { s = new Sect { Name = d.Section }; sects.Add(s); }
                string id = d.Section + "\u001c" + (d.Row ?? d.Key);
                var r = s.Rows.FirstOrDefault(x => x.Id == id);
                if (r == null) { r = new Row { Id = id, Ds = new List<Diff>(), S = s }; s.Rows.Add(r); rows.Add(r); }
                r.Ds.Add(d);
            }
            // within a group, by name (编队1…编队10 together), not in the order Dota happens to keep them
            foreach (var s in sects) s.Rows.Sort((x, y) => Natural(RowTitle(x), RowTitle(y)));
            syncing = true;
            foreach (var s in sects) rowsPanel.Children.Add(SectionView(s, off));
            syncing = false;
            foreach (var s in sects) SyncSection(s);
        }

        bool none = Store.HasStandard && a != null && ds != null && ds.Count == 0;
        if (!Store.HasStandard) emptyNote.Text = "还没有标准。\n\n在左边选中你的主号，点右上角「把选中的号整个存为标准」。\n之后每个号和它不一样的地方都会列在这里。";
        else if (a == null || ds == null) emptyNote.Text = "";
        else if (none) emptyNote.Text = "✓  和标准完全一致";
        else emptyNote.Text = "";
        emptyNote.Foreground = none ? Good : Soft;
        emptyNote.Visibility = emptyNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        rowsScroll.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        columnHeader.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        UpdateButtons();
    }

    FrameworkElement SectionView(Sect s, HashSet<string> off)
    {
        var items = new StackPanel { Margin = new Thickness(24, 0, 0, 6) };
        foreach (var r in s.Rows) items.Children.Add(RowView(r, !off.Contains(r.Id)));
        s.Box = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        s.Box.Click += delegate
        {
            bool to = !s.Rows.All(r => r.Box.IsChecked == true);
            syncing = true;
            foreach (var r in s.Rows) r.Box.IsChecked = to;
            syncing = false;
            SyncSection(s); UpdateButtons();
        };
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(s.Box);
        header.Children.Add(T(s.Name, 14, Ink, FontWeights.SemiBold));
        var n = T("  " + s.Rows.Count + " 项", 12.5, Soft); n.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(n);
        // a short list is shown whole; a long one opens only its small groups (the rest are a click away)
        bool open = rows.Count <= 60 || s.Rows.Count <= 12;
        return new Expander { Header = header, Content = items, IsExpanded = open, Margin = new Thickness(0, 6, 0, 0) };
    }

    FrameworkElement RowView(Row r, bool on)
    {
        var d = r.Ds[0];
        string label, cur, std, tip;
        if (r.Ds.Count == 1 && d.Row == null)
        {
            label = d.Label; cur = d.CurShow; std = d.StdShow;
            tip = d.Tip + "\n这个号现在：" + d.CurShow + "\n标准：" + d.StdShow;
        }
        else
        {
            label = d.RowLabel ?? d.Section; cur = r.Ds.Count + " 处不同"; std = "";
            var lines = r.Ds.Take(25).Select(x => x.Label + "：" + x.CurShow + " → " + x.StdShow).ToList();
            if (r.Ds.Count > 25) lines.Add("……还有 " + (r.Ds.Count - 25) + " 处");
            tip = string.Join("\n", lines);
        }
        var curT = T(cur, 13, Warn); curT.TextTrimming = TextTrimming.CharacterEllipsis;
        var stdT = T(std, 13, Ink); stdT.TextTrimming = TextTrimming.CharacterEllipsis;
        var labT = T(label, 13, Ink); labT.TextWrapping = TextWrapping.Wrap;
        var g = Columns(labT, curT, stdT);
        r.Box = new CheckBox { Content = g, IsChecked = on, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = tip };
        ToolTipService.SetShowDuration(r.Box, 60000);
        ToolTipService.SetInitialShowDelay(r.Box, 500);
        r.Box.Checked += delegate { if (!syncing) { SyncSection(r.S); UpdateButtons(); } };
        r.Box.Unchecked += delegate { if (!syncing) { SyncSection(r.S); UpdateButtons(); } };
        return new Border { Child = r.Box, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 6, 0, 6) };
    }

    static string RowTitle(Row r)
    {
        var d = r.Ds[0];
        return r.Ds.Count == 1 && d.Row == null ? d.Label : d.RowLabel ?? d.Section;
    }

    static readonly System.Globalization.CompareInfo Zh = System.Globalization.CultureInfo.GetCultureInfo("zh-CN").CompareInfo;

    // text by pinyin, numbers by value: 编队2 before 编队10
    static int Natural(string a, string b)
    {
        var pa = System.Text.RegularExpressions.Regex.Split(a, @"(\d+)");
        var pb = System.Text.RegularExpressions.Regex.Split(b, @"(\d+)");
        for (int i = 0; i < pa.Length && i < pb.Length; i++)
        {
            long x, y;
            int c = i % 2 == 1 && long.TryParse(pa[i], out x) && long.TryParse(pb[i], out y) ? x.CompareTo(y) : Zh.Compare(pa[i], pb[i]);
            if (c != 0) return c;
        }
        return pa.Length.CompareTo(pb.Length);
    }

    static Grid Columns(FrameworkElement label, FrameworkElement cur, FrameworkElement std)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        label.Margin = new Thickness(0, 0, 12, 0); cur.Margin = new Thickness(0, 0, 12, 0);
        g.Children.Add(label);
        Grid.SetColumn(cur, 1); g.Children.Add(cur);
        Grid.SetColumn(std, 2); g.Children.Add(std);
        return g;
    }

    void SyncSection(Sect s)
    {
        if (s.Box == null) return;
        int on = s.Rows.Count(r => r.Box.IsChecked == true);
        s.Box.IsChecked = on == s.Rows.Count ? true : on == 0 ? (bool?)false : null;
    }

    void SetAll(bool on)
    {
        syncing = true;
        foreach (var r in rows) r.Box.IsChecked = on;
        syncing = false;
        foreach (var s in sects) SyncSection(s);
        UpdateButtons();
    }

    List<Diff> Picked() { return rows.Where(r => r.Box.IsChecked == true).SelectMany(r => r.Ds).ToList(); }
    int PickedRows() { return rows.Count(r => r.Box.IsChecked == true); }

    void UpdateButtons()
    {
        var a = Selected();
        int n = PickedRows();
        bool inGame = a != null && Store.InGame(a, dota);
        restoreBtn.Content = n > 0 ? "恢复成标准（" + n + " 项）" : "恢复成标准";
        adoptBtn.Content = n > 0 ? "设为标准（" + n + " 项）" : "设为标准";
        restoreBtn.IsEnabled = a != null && Store.HasStandard && n > 0 && !inGame;
        adoptBtn.IsEnabled = a != null && Store.HasStandard && n > 0;
        allBtn.IsEnabled = noneBtn.IsEnabled = rows.Count > 0;
        saveStdBtn.IsEnabled = a != null && a.LastPlayed != DateTime.MinValue;
        var h = lastUndo;
        undoBtn.IsEnabled = h != null;
        undoBtn.ToolTip = h == null ? "还没有可以撤销的操作" : "撤销：" + h.Desc + "（" + When(h.Time) + "）";
        gameNote.Text = inGame ? "Dota 2 正在用这个号运行：游戏里刚改的设置要退出游戏后才写进文件，恢复也要等退出后再做。" : "";
        gameNote.Visibility = inGame ? Visibility.Visible : Visibility.Collapsed;
        ShowStatus();
    }

    // ------------------------------------------------------------------ the actions (each asks first)
    public static Func<string, bool> Confirm = null;  // the UI test answers the questions instead of a message box

    bool Ask(string text)
    {
        if (Confirm != null) return Confirm(text);
        return MessageBox.Show(this, text, AppTitle, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;
    }

    string Amount(List<Diff> picked)
    {
        int rowsN = PickedRows();
        return rowsN + " 项" + (picked.Count > rowsN ? "（共 " + picked.Count + " 处细项）" : "");
    }

    void Restore()
    {
        var a = Selected(); var picked = Picked();
        if (a == null || picked.Count == 0) return;
        if (!Ask("把「" + a.Name + "」勾选的 " + Amount(picked) + "改回标准？\n\n改之前会先备份，改错了可以点「撤销上一步」。")) return;
        Do(delegate
        {
            Store.Restore(a, picked);
            Report("已把「" + a.Name + "」的 " + Amount(picked) + "恢复成标准。下次在这台电脑上启动 Dota 时，Steam 会把它同步到云端。", false);
        });
    }

    void Adopt()
    {
        var a = Selected(); var picked = Picked();
        if (a == null || picked.Count == 0) return;
        string extra = a.Id == Store.StandardFrom ? "" : "\n\n注意：「" + a.Name + "」不是主号。改了标准以后，主号在这几项上就和标准不一样了，需要的话再把主号恢复一下。";
        if (!Ask("把「" + a.Name + "」勾选的 " + Amount(picked) + "写进标准？\n以后恢复时，这几项就用这个号现在的样子。" + extra + "\n\n标准改之前会先备份，可以撤销。")) return;
        Do(delegate
        {
            Store.Adopt(a, picked);
            Report("已把「" + a.Name + "」的 " + Amount(picked) + "设为标准。", false);
        });
    }

    void SaveStandard()
    {
        var a = Selected();
        if (a == null) return;
        string q = Store.HasStandard
            ? "用「" + a.Name + "」现在的全部设置替换整个标准？\n\n原来的标准会先备份，可以撤销。"
            : "用「" + a.Name + "」现在的全部设置作为标准？\n\n之后每个号和它不一样的地方都会列出来。";
        if (!Ask(q)) return;
        Do(delegate
        {
            Store.SaveStandard(a);
            Report("标准已经存好，来自「" + a.Name + "」。", false);
        });
    }

    void Undo()
    {
        var h = Store.LastUndoable();
        if (h == null) return;
        if (!Ask("撤销「" + h.Desc + "」（" + When(h.Time) + "）？\n\n会把当时改动的文件放回原样。现在的样子也会先备份一份。")) return;
        Do(delegate
        {
            Store.Undo(h, Store.Accounts());
            Report("已撤销：" + h.Desc, false);
        });
    }

    void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Store.Root);
            Process.Start("explorer.exe", "\"" + Store.Root + "\"");
        }
        catch (Exception ex) { Report("打不开文件夹：" + ex.Message, true); }
    }

    void Do(Action act)
    {
        try { act(); }
        catch (Exception ex) { Report(ex is InvalidOperationException ? ex.Message : "出错了，没有完成：" + ex.Message, true); }
        Refresh();
    }

    void Report(string text, bool error) { statusText = text; statusIsError = error; ShowStatus(); }

    void ShowStatus()
    {
        if (!string.IsNullOrEmpty(statusText)) { status.Text = statusText; status.Foreground = statusIsError ? Bad : Good; }
        else if (dota) { status.Text = "Dota 2 正在运行：正在游戏里的那个号要等退出游戏后再恢复，其他号可以照常处理。"; status.Foreground = Warn; }
        else status.Text = "";
        status.Visibility = status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Bring()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show(); Activate();
    }

    // ------------------------------------------------------------------ small helpers
    static Brush Hex(string s) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(s); b.Freeze(); return b; }

    static TextBlock T(string text, double size, Brush fg, FontWeight? weight = null)
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = fg, FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
    }

    static Border Card(UIElement child)
    {
        return new Border { Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = child };
    }

    static Border Pill(string text, Brush bg, Brush fg)
    {
        return new Border { Background = bg, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 0, 6, 1), Margin = new Thickness(0, 1, 4, 1),
            VerticalAlignment = VerticalAlignment.Center, Child = T(text, 11.5, fg) };
    }

    Button Btn(string text, bool primary)
    {
        return new Button { Content = text, Template = buttonTemplate, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand,
            Background = primary ? Accent : Brushes.White, Foreground = primary ? Brushes.White : Ink, BorderBrush = primary ? Accent : Hex("#D0D4DA"),
            BorderThickness = new Thickness(1), FontSize = 13 };
    }

    static ControlTemplate ButtonTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        t.VisualTree = bd;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, Hex("#B8352A"), "bd"));
        var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(UIElement.OpacityProperty, 0.8, "bd"));
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "bd"));
        t.Triggers.Add(hover); t.Triggers.Add(press); t.Triggers.Add(off);
        return t;
    }
}
