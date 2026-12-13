// Dota 设置同步 —— where each account's settings live, the saved standard, comparing item by item,
// restoring / adopting, and the history kept before every change (so any step can be undone).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

class Group
{
    public readonly string Id, Title, StdFile;
    public readonly bool ItemWise;    // compared item by item (KeyValues); otherwise as a whole file
    public readonly string[] Copies;  // where it lives under userdata\<account>\570 (Dota keeps cloud + local copies identical)
    public Group(string id, string title, string stdFile, bool itemWise, params string[] copies)
    { Id = id; Title = title; StdFile = stdFile; ItemWise = itemWise; Copies = copies; }
}

class Account
{
    public string Id, Name, Dir;  // Dir: ...\userdata\<id>\570
    public bool LoggedIn;
    public DateTime LastPlayed;
}

class Diff
{
    public Group G;
    public string Path;     // KeyValues path; "" for a whole file
    public string Cur, Std; // null: not there
    public string Section, Label, CurShow, StdShow, Tip;
    public string Row, RowLabel;  // shown together in one row (a hero's own hotkeys); null: a row of its own
    public string Key { get { return G.Id + "\u001d" + Path; } }
}

class HistoryEntry
{
    public string Dir, Target, Title, Desc;  // Target: "standard" or "account:<id>"
    public bool Undone, IsUndoBackup;
    public DateTime Time;
    public int Seq;                          // order of the entries (times can tie)
}

static class Store
{
    public static readonly Group[] Groups = {
        new Group("hotkeys", "热键", "dotakeys_personal.lst", true, @"remote\cfg\dotakeys_personal.lst"),
        new Group("binds", "按键绑定", "user_keys.vcfg", true, @"remote\user_keys.vcfg", @"local\cfg\user_keys_0_slot0.vcfg", @"local\cfg\user_keys_0_slot0.vcfg_lastclouded"),
        new Group("convars", "游戏设置", "user_convars.vcfg", true, @"remote\user_convars.vcfg", @"local\cfg\user_convars_0_slot0.vcfg", @"local\cfg\user_convars_0_slot0.vcfg_lastclouded"),
        new Group("controlgroups", "编队", "control_groups.txt", false, @"remote\scripts\control_groups.txt"),
        new Group("herogrid", "英雄网格", "hero_grid_config.json", false, @"remote\cfg\hero_grid_config.json"),
    };

    public static string UserData;  // ...\Steam\userdata
    public static string Root;      // this tool's 存档 folder
    public static string StdDir { get { return Path.Combine(Root, "标准"); } }
    public static string HistDir { get { return Path.Combine(Root, "历史"); } }
    static string StdInfo { get { return Path.Combine(StdDir, "标准信息.txt"); } }
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    // ------------------------------------------------------------------ Steam and its accounts
    public static string FindSteam()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            {
                string p = k == null ? null : k.GetValue("SteamPath") as string;
                if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return Path.GetFullPath(p.Replace('/', '\\'));
            }
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
    }

    // the account Steam is logged in with ("" if none / unknown); the self-test swaps this
    public static Func<string> ActiveUserId = ReadActiveUser;

    static string ReadActiveUser()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"))
            {
                object v = k == null ? null : k.GetValue("ActiveUser");
                return v is int && (int)v != 0 ? ((uint)(int)v).ToString() : "";
            }
        }
        catch { return ""; }
    }

    // nicknames from Steam's login list (only the display name: the login name is never read out)
    static Dictionary<string, string> Nicknames()
    {
        var names = new Dictionary<string, string>();
        try
        {
            string vdf = Path.Combine(Path.GetDirectoryName(UserData), "config", "loginusers.vdf");
            if (!File.Exists(vdf)) return names;
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf, Utf8), "\"(7656\\d{13})\"\\s*\\{([^}]*)\\}"))
            {
                ulong id64 = ulong.Parse(m.Groups[1].Value);
                var pn = Regex.Match(m.Groups[2].Value, "\"PersonaName\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
                if (pn.Success && id64 > 76561197960265728UL) names[(id64 - 76561197960265728UL).ToString()] = pn.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
            }
        }
        catch { }
        return names;
    }

    public static List<Account> Accounts()
    {
        var list = new List<Account>();
        if (!Directory.Exists(UserData)) return list;
        var names = Nicknames();
        string active = ActiveUserId();
        foreach (var d in Directory.GetDirectories(UserData))
        {
            string id = Path.GetFileName(d); long n;
            if (!long.TryParse(id, out n) || n == 0) continue;
            string dir = Path.Combine(d, "570");
            if (!Directory.Exists(dir)) continue;
            string name;
            if (!names.TryGetValue(id, out name) || name.Length == 0) name = id;
            var a = new Account { Id = id, Name = name, Dir = dir, LoggedIn = id == active };
            a.LastPlayed = Groups.SelectMany(g => g.Copies).Select(c => Path.Combine(dir, c)).Where(File.Exists)
                .Select(f => File.GetLastWriteTime(f)).DefaultIfEmpty(DateTime.MinValue).Max();
            list.Add(a);
        }
        return list.OrderByDescending(x => x.LastPlayed).ToList();
    }

    // Dota writes its settings back when it quits, so nothing is written to an account while it runs (the self-test swaps the check)
    public static Func<bool> IsDotaRunning = () => Process.GetProcessesByName("dota2").Length > 0;
    public static bool DotaRunning() { return IsDotaRunning(); }

    // Dota only writes back the account it is running with; the others can be changed meanwhile
    public static bool InGame(Account a, bool? running = null)
    {
        if (!(running ?? DotaRunning())) return false;
        string active = ActiveUserId();
        return active.Length == 0 || active == a.Id;
    }

    const string InGameMessage = "Dota 2 正在用这个号运行：游戏退出时会把设置写回去，盖掉这里的改动。先退出游戏。";

    // ------------------------------------------------------------------ the standard
    public static bool HasStandard { get { return File.Exists(StdInfo); } }

    public static string StandardFrom
    {
        get { return HasStandard ? Info(File.ReadAllLines(StdInfo, Utf8), "from") : null; }
    }

    public static string StandardSummary
    {
        get
        {
            if (!HasStandard) return null;
            var lines = File.ReadAllLines(StdInfo, Utf8);
            return "来自 " + Info(lines, "name") + " · " + Info(lines, "time") + (Info(lines, "changed") != null ? " · 之后改过 " + Info(lines, "changed") : "");
        }
    }

    static string Info(string[] lines, string key)
    {
        foreach (var l in lines) if (l.StartsWith(key + "=")) return l.Substring(key.Length + 1);
        return null;
    }

    // the newest of an account's copies of a group (Dota keeps them identical; if not, the newer one is what it uses)
    public static string CurrentFile(Account a, Group g)
    {
        string best = null; DateTime bt = DateTime.MinValue;
        foreach (var c in g.Copies)
        {
            if (c.EndsWith("_lastclouded")) continue;
            string f = Path.Combine(a.Dir, c);
            if (!File.Exists(f)) continue;
            var t = File.GetLastWriteTimeUtc(f);
            if (best == null || t > bt) { best = f; bt = t; }
        }
        return best;
    }

    // the whole of an account's settings becomes the standard (the old one goes to the history first)
    public static void SaveStandard(Account a)
    {
        if (HasStandard) Backup("standard", "标准 整个替换前", StdDir, Groups.Select(g => g.StdFile).Concat(new[] { "标准信息.txt" }).ToList(), "用 " + a.Name + " 的设置整个替换标准");
        Directory.CreateDirectory(StdDir);
        foreach (var g in Groups)
        {
            string cur = CurrentFile(a, g), dst = Path.Combine(StdDir, g.StdFile);
            if (cur != null) CopyFile(cur, dst);
            else if (File.Exists(dst)) Recycle(dst);
        }
        File.WriteAllLines(StdInfo, new[] { "from=" + a.Id, "name=" + a.Name, "time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") }, Utf8);
    }

    // ------------------------------------------------------------------ comparing
    public static List<Diff> Compare(Account a)
    {
        var all = new List<Diff>();
        if (!HasStandard) return all;
        foreach (var g in Groups)
        {
            string std = Path.Combine(StdDir, g.StdFile);
            if (!File.Exists(std)) continue;  // the standard doesn't have it: nothing to hold this account to
            string cur = CurrentFile(a, g);
            if (g.ItemWise) all.AddRange(CompareKv(g, cur == null ? "" : File.ReadAllText(cur, Utf8), File.ReadAllText(std, Utf8)));
            else if (cur == null || !SameText(File.ReadAllBytes(cur), File.ReadAllBytes(std)))
                all.Add(Labels.Whole(g, cur != null));
        }
        return all;
    }

    public static List<Diff> CompareKv(Group g, string curText, string stdText)
    {
        var cur = Kv.Leaves(Kv.Parse(curText));
        var std = Kv.Leaves(Kv.Parse(stdText));
        var curMap = new Dictionary<string, string>(); foreach (var kv in cur) curMap[kv.Key] = kv.Value;
        var stdMap = new Dictionary<string, string>(); foreach (var kv in std) stdMap[kv.Key] = kv.Value;
        var list = new List<Diff>();
        foreach (var kv in std)
        {
            if (Labels.Ignored(g, kv.Key)) continue;
            string c; curMap.TryGetValue(kv.Key, out c);
            if (c != kv.Value) list.Add(Labels.Make(g, kv.Key, c, kv.Value));
        }
        foreach (var kv in cur)
            if (!stdMap.ContainsKey(kv.Key) && !Labels.Ignored(g, kv.Key)) list.Add(Labels.Make(g, kv.Key, kv.Value, null));
        return list;
    }

    static bool SameText(byte[] a, byte[] b)
    {
        return Utf8.GetString(a).Replace("\r\n", "\n").TrimEnd('\n') == Utf8.GetString(b).Replace("\r\n", "\n").TrimEnd('\n');
    }

    // ------------------------------------------------------------------ changing things (always backed up first)
    // account <- standard, for the picked items
    public static void Restore(Account a, List<Diff> picked)
    {
        if (InGame(a)) throw new InvalidOperationException(InGameMessage);
        picked = Fresh(a, picked);
        if (picked.Count == 0) return;
        var groups = picked.Select(d => d.G).Distinct().ToList();
        Backup("account:" + a.Id, a.Name + " 恢复前", a.Dir, groups.SelectMany(g => g.Copies).ToList(), "把 " + a.Name + " 的 " + picked.Count + " 项恢复成标准");
        foreach (var g in groups)
        {
            string std = Path.Combine(StdDir, g.StdFile);
            if (!g.ItemWise)
            {
                byte[] b = File.ReadAllBytes(std);
                foreach (var c in g.Copies) WriteAll(Path.Combine(a.Dir, c), b);
                continue;
            }
            string cur = CurrentFile(a, g);
            var tree = cur == null ? new List<KvNode>() : Kv.Parse(File.ReadAllText(cur, Utf8));
            foreach (var d in picked.Where(x => x.G == g)) Kv.Set(tree, d.Path, d.Std);
            foreach (var c in g.Copies) WriteKv(Path.Combine(a.Dir, c), tree);
        }
    }

    // standard <- account, for the picked items (your own changes)
    public static void Adopt(Account a, List<Diff> picked)
    {
        picked = Fresh(a, picked);
        if (picked.Count == 0) return;
        Backup("standard", "标准 修改前", StdDir, Groups.Select(g => g.StdFile).Concat(new[] { "标准信息.txt" }).ToList(), "把 " + a.Name + " 的 " + picked.Count + " 项设为标准");
        foreach (var g in picked.Select(d => d.G).Distinct())
        {
            string std = Path.Combine(StdDir, g.StdFile), cur = CurrentFile(a, g);
            if (!g.ItemWise)
            {
                if (cur != null) CopyFile(cur, std); else if (File.Exists(std)) Recycle(std);
                continue;
            }
            var tree = File.Exists(std) ? Kv.Parse(File.ReadAllText(std, Utf8)) : new List<KvNode>();
            foreach (var d in picked.Where(x => x.G == g)) Kv.Set(tree, d.Path, d.Cur);
            WriteKv(std, tree);
        }
        var lines = File.ReadAllLines(StdInfo, Utf8).Where(l => !l.StartsWith("changed=")).ToList();
        lines.Add("changed=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        File.WriteAllLines(StdInfo, lines, Utf8);
    }

    // the picked items as they are now (the files may have changed since they were listed, e.g. Dota just quit)
    static List<Diff> Fresh(Account a, List<Diff> picked)
    {
        var keys = new HashSet<string>(picked.Select(d => d.Key));
        return Compare(a).Where(d => keys.Contains(d.Key)).ToList();
    }

    static void WriteKv(string path, List<KvNode> tree)
    {
        // keep the file's own line ends (cloud copy: \n, local copies: \r\n)
        string nl;
        if (File.Exists(path)) nl = File.ReadAllText(path, Utf8).Contains("\r\n") ? "\r\n" : "\n";
        else nl = path.IndexOf(@"\local\", StringComparison.OrdinalIgnoreCase) >= 0 ? "\r\n" : "\n";
        WriteAll(path, Utf8.GetBytes(Kv.Write(tree, nl)));
    }

    static void WriteAll(string path, byte[] bytes, bool always = false)
    {
        if (!always && File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(bytes)) return;  // same already: leave it (and its date) alone
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + ".dotasync-tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Copy(tmp, path, true);
        File.Delete(tmp);
    }

    static void CopyFile(string from, string to) { WriteAll(to, File.ReadAllBytes(from)); }

    // files are never deleted outright: they go to the Recycle Bin (the self-test swaps this for its scratch folder)
    public static Action<string> RemoveFile = ToRecycleBin;
    static void Recycle(string path) { RemoveFile(path); }

    static void ToRecycleBin(string path)
    {
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    // ------------------------------------------------------------------ history: a copy of what is about to change
    static string Backup(string target, string title, string baseDir, List<string> rels, string desc, bool undoBackup = false)
    {
        var now = DateTime.Now;
        int seq = History().Select(h => h.Seq).DefaultIfEmpty(0).Max() + 1;
        string dir = Path.Combine(HistDir, now.ToString("yyyyMMdd-HHmmss") + " " + Safe(title));
        for (int n = 2; Directory.Exists(dir); n++) dir = Path.Combine(HistDir, now.ToString("yyyyMMdd-HHmmss") + "-" + n + " " + Safe(title));
        Directory.CreateDirectory(dir);
        var missing = new List<string>();
        foreach (var rel in rels.Distinct())
        {
            string src = Path.Combine(baseDir, rel);
            if (File.Exists(src)) { string dst = Path.Combine(dir, "files", rel); Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.Copy(src, dst); }
            else missing.Add(rel);
        }
        File.WriteAllLines(Path.Combine(dir, "info.txt"), new[] {
            "seq=" + seq, "target=" + target, "title=" + title, "desc=" + desc, "time=" + now.ToString("yyyy-MM-dd HH:mm:ss"),
            "missing=" + string.Join("|", missing), "undo-backup=" + (undoBackup ? "1" : "0"), "undone=0" }, Utf8);
        return dir;
    }

    static string Safe(string s) { foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Length > 60 ? s.Substring(0, 60) : s; }

    public static List<HistoryEntry> History()
    {
        var list = new List<HistoryEntry>();
        if (!Directory.Exists(HistDir)) return list;
        foreach (var d in Directory.GetDirectories(HistDir))
        {
            string info = Path.Combine(d, "info.txt");
            if (!File.Exists(info)) continue;
            var l = File.ReadAllLines(info, Utf8);
            DateTime t; DateTime.TryParseExact(Info(l, "time") ?? "", "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
            int seq; int.TryParse(Info(l, "seq"), out seq);
            list.Add(new HistoryEntry { Dir = d, Target = Info(l, "target"), Title = Info(l, "title"), Desc = Info(l, "desc"), Time = t, Seq = seq,
                Undone = Info(l, "undone") == "1", IsUndoBackup = Info(l, "undo-backup") == "1" });
        }
        return list.OrderByDescending(h => h.Seq).ToList();
    }

    // the most recent change that can still be taken back
    public static HistoryEntry LastUndoable()
    {
        return History().FirstOrDefault(h => !h.Undone && !h.IsUndoBackup);
    }

    // puts back what the entry saved (and takes away files that weren't there before), keeping a copy of the present first
    public static void Undo(HistoryEntry h, List<Account> accounts)
    {
        string baseDir;
        if (h.Target == "standard") baseDir = StdDir;
        else
        {
            var a = accounts.FirstOrDefault(x => "account:" + x.Id == h.Target);
            if (a == null) throw new InvalidOperationException("找不到这个账号的文件夹了。");
            if (InGame(a)) throw new InvalidOperationException(InGameMessage);
            baseDir = a.Dir;
        }
        string files = Path.Combine(h.Dir, "files");
        var saved = Directory.Exists(files) ? Directory.GetFiles(files, "*", SearchOption.AllDirectories).Select(f => f.Substring(files.Length + 1)).ToList() : new List<string>();
        var info = File.ReadAllLines(Path.Combine(h.Dir, "info.txt"), Utf8).ToList();
        var missing = (Info(info.ToArray(), "missing") ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        Backup(h.Target, "撤销前", baseDir, saved.Concat(missing).ToList(), "撤销「" + h.Desc + "」之前的样子", true);
        // the copy that was newest before must be newest again (it is the one that counts): the backup kept each file's time
        var order = saved.OrderBy(r => File.GetLastWriteTimeUtc(Path.Combine(files, r))).ToList();
        var t0 = DateTime.UtcNow;
        for (int i = 0; i < order.Count; i++)
        {
            string dst = Path.Combine(baseDir, order[i]);
            WriteAll(dst, File.ReadAllBytes(Path.Combine(files, order[i])), true);
            File.SetLastWriteTimeUtc(dst, t0.AddMilliseconds(10 * i));
        }
        foreach (var rel in missing) { string f = Path.Combine(baseDir, rel); if (File.Exists(f)) Recycle(f); }
        for (int i = 0; i < info.Count; i++) if (info[i].StartsWith("undone=")) info[i] = "undone=1";
        File.WriteAllLines(Path.Combine(h.Dir, "info.txt"), info, Utf8);
    }
}
