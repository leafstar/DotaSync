// Dota 设置同步 —— self-test. Reads the real accounts only to check that writing back changes nothing;
// everything that writes runs on copies in a scratch folder.
//   DotaSyncTest.exe <empty scratch folder> [main id] [other id] [third id]
// (without ids it takes the three accounts that played most recently and have all the settings files)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

static class SelfTest
{
    static int fails;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static string Main_, Other, Third;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
        if (!ok) fails++;
    }

    // three accounts to copy: given, or the ones that played most recently and have every settings file
    public static string[] PickAccounts(string real, string[] given)
    {
        if (given.Length >= 3) return given.Take(3).ToArray();
        string keep = Store.UserData;
        Store.UserData = real;
        var ids = Store.Accounts().Where(a => Store.Groups.All(g => Store.CurrentFile(a, g) != null)).Select(a => a.Id).Take(3).ToArray();
        Store.UserData = keep;
        if (ids.Length < 3) throw new Exception("需要至少 3 个在这台电脑上玩过 Dota 的号（或在参数里给出 3 个号的 ID）");
        return ids;
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string scratch = Path.GetFullPath(args[0]);
        if (Directory.Exists(scratch) && Directory.EnumerateFileSystemEntries(scratch).Any()) { Console.WriteLine("scratch folder must be empty"); return 2; }
        string real = Path.Combine(Store.FindSteam(), "userdata");
        var picked = PickAccounts(real, args.Skip(1).ToArray());
        Main_ = picked[0]; Other = picked[1]; Third = picked[2];
        Console.WriteLine("用这三个号的副本：主号 " + Main_ + "，另外 " + Other + "、" + Third);

        Console.WriteLine("1. 读写一致（真实账号，只读）");
        RoundTrip(real);

        Console.WriteLine("2. 准备草稿副本");
        string ud = Path.Combine(scratch, "Steam", "userdata"), pristine = Path.Combine(scratch, "pristine");
        foreach (var id in new[] { Main_, Other, Third })
            foreach (var g in Store.Groups)
                foreach (var c in g.Copies)
                {
                    string src = Path.Combine(real, id, "570", c);
                    if (!File.Exists(src)) continue;
                    foreach (var root in new[] { ud, pristine })
                    {
                        string dst = Path.Combine(root, id, "570", c);
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Copy(src, dst);
                        File.SetLastWriteTimeUtc(dst, File.GetLastWriteTimeUtc(src));
                    }
                }
        Store.UserData = ud;
        Store.Root = Path.Combine(scratch, "存档");
        Store.RemoveFile = f =>
        {
            if (!Path.GetFullPath(f).StartsWith(scratch + "\\")) throw new Exception("refusing to remove outside scratch: " + f);
            File.Delete(f);
        };
        var accts = Store.Accounts();
        Check(accts.Count == 3, "找到 3 个号：" + string.Join(", ", accts.Select(a => a.Id)));
        Account main = accts.First(a => a.Id == Main_), other = accts.First(a => a.Id == Other), third = accts.First(a => a.Id == Third);

        Console.WriteLine("3. 主号存为标准");
        var sw = Stopwatch.StartNew();
        Store.SaveStandard(main);
        Check(Store.HasStandard && Store.StandardFrom == Main_, "标准来自主号");
        Check(Store.Compare(main).Count == 0, "主号和标准一致");
        Check(Store.History().Count == 0, "第一次存标准不留历史");

        Console.WriteLine("4. 另一个号恢复成标准");
        var before = Store.Compare(other);
        Console.WriteLine("    差异 " + before.Count + " 处：" + string.Join("，", before.GroupBy(d => d.Section).Select(x => x.Key + " " + x.Count())));
        foreach (var d in before.Take(12)) Console.WriteLine("      " + d.Section + " | " + d.Label + " | " + Short(d.CurShow) + " → " + Short(d.StdShow));
        Check(before.Count > 0, "有差异");
        var ignoredBefore = IgnoredLeaves(other);
        Store.IsDotaRunning = () => true;
        Store.ActiveUserId = () => Other;
        bool blocked = false;
        try { Store.Restore(other, before); } catch (InvalidOperationException) { blocked = true; }
        Check(blocked && Store.History().Count == 0 && SameTree(Path.Combine(pristine, Other), Path.Combine(ud, Other)), "这个号在游戏里时不写、也不留历史");
        Store.ActiveUserId = () => "";
        Check(Store.InGame(other) && Store.InGame(main), "不知道哪个号在游戏里时，全都不写");
        Store.ActiveUserId = () => Main_;
        Check(!Store.InGame(other) && Store.InGame(main), "游戏里是别的号时，这个号照样能恢复");
        Store.Restore(other, before);
        Store.IsDotaRunning = () => false;
        Check(Store.Compare(other).Count == 0, "恢复后和标准一致");
        Check(ignoredBefore.SequenceEqual(IgnoredLeaves(other)), "不比较的项（name 等 " + ignoredBefore.Count + " 项）原样保留");
        CopiesConsistent(other);
        Check(!Directory.GetFiles(ud, "*.dotasync-tmp", SearchOption.AllDirectories).Any(), "没有留下临时文件");

        Console.WriteLine("5. 撤销");
        var h = Store.LastUndoable();
        Check(h != null && h.Target == "account:" + Other, "最后一步是这次恢复：" + (h == null ? "-" : h.Desc));
        Store.Undo(h, accts);
        Check(SameTree(Path.Combine(pristine, Other), Path.Combine(ud, Other)), "撤销后文件和原来一字不差");
        Check(Store.LastUndoable() == null, "没有别的可撤销了");
        Check(Store.History().Any(x => x.IsUndoBackup), "撤销前的样子也留了一份");

        Console.WriteLine("6. 只恢复游戏设置这一部分");
        var t1 = Store.Compare(third);
        var conv = t1.Where(d => d.G.Id == "convars").ToList();
        Store.Restore(third, conv);
        var t2 = Store.Compare(third);
        Check(conv.Count > 0 && !t2.Any(d => d.G.Id == "convars"), "游戏设置 " + conv.Count + " 处已恢复");
        Check(t2.Select(d => d.Key + d.Cur).SequenceEqual(t1.Where(d => d.G.Id != "convars").Select(d => d.Key + d.Cur)), "其余 " + t2.Count + " 处没动");

        Console.WriteLine("7. 文件缺失时恢复会补上，撤销会移走");
        string lc = Path.Combine(third.Dir, @"local\cfg\user_keys_0_slot0.vcfg_lastclouded"), cg = Path.Combine(third.Dir, @"remote\scripts\control_groups.txt");
        string snapshot = Path.Combine(scratch, "snap7");
        if (File.Exists(lc)) File.Delete(lc);
        if (File.Exists(cg)) File.Delete(cg);
        CopyTree(Path.Combine(ud, Third), snapshot);
        var t3 = Store.Compare(third);
        Check(t3.Any(d => d.G.Id == "controlgroups" && d.CurShow == "没有这个文件"), "编队文件没有 → 显示为一处差异");
        Store.Restore(third, t3);
        Check(Store.Compare(third).Count == 0, "全部恢复后一致");
        Check(File.Exists(lc) && File.ReadAllText(lc, Utf8).Contains("\r\n"), "补上的 local 文件用 CRLF");
        Check(File.Exists(cg) && File.ReadAllBytes(cg).SequenceEqual(File.ReadAllBytes(Path.Combine(Store.StdDir, "control_groups.txt"))), "补上的编队文件和标准一样");
        CopiesConsistent(third);
        Store.Undo(Store.LastUndoable(), accts);
        Check(!File.Exists(lc) && !File.Exists(cg), "撤销后补上的文件又移走了");
        Check(SameTree(snapshot, Path.Combine(ud, Third)), "撤销后和恢复前一字不差");

        Console.WriteLine("8. 自己改了 → 设为标准");
        string hk = Path.Combine(main.Dir, @"remote\cfg\dotakeys_personal.lst");
        var tree = Kv.Parse(File.ReadAllText(hk, Utf8));
        string camPath = "KeyBindings" + Kv.Sep + "Keys" + Kv.Sep + "CameraUp" + Kv.Sep + "Key";
        Kv.Set(tree, camPath, "W");
        File.WriteAllText(hk, Kv.Write(tree, "\n"), Utf8);
        var m1 = Store.Compare(main);
        Check(m1.Count == 1 && m1[0].Path == camPath, "主号多了 1 处：" + (m1.Count > 0 ? m1[0].Label + " " + m1[0].CurShow + "（标准 " + m1[0].StdShow + "）" : "-"));
        byte[] stdBefore = File.ReadAllBytes(Path.Combine(Store.StdDir, "dotakeys_personal.lst"));
        Store.Adopt(main, m1);
        Check(Store.Compare(main).Count == 0, "设为标准后一致");
        Check(Store.Compare(other).Any(d => d.Path == camPath && d.StdShow == "W"), "别的号会看到标准里的新键位");
        Check(Store.StandardSummary.Contains("之后改过"), "标准信息记下了修改时间");
        Store.Undo(Store.LastUndoable(), accts);
        Check(File.ReadAllBytes(Path.Combine(Store.StdDir, "dotakeys_personal.lst")).SequenceEqual(stdBefore), "撤销后标准还原");
        Check(Store.Compare(main).Count == 1, "主号又是 1 处不同");
        Check(!Store.StandardSummary.Contains("之后改过"), "标准信息也还原");

        Console.WriteLine("9. 整个替换标准，再撤销");
        Store.SaveStandard(other);
        Check(Store.StandardFrom == Other && Store.Compare(other).Count == 0, "标准换成另一个号");
        var hs = Store.LastUndoable();
        Store.Undo(hs, accts);
        Check(Store.StandardFrom == Main_ && Store.Compare(main).Count == 1, "撤销后标准回到主号");

        Console.WriteLine("10. 几份副本不一样时，撤销后仍以原来最新的那份为准");
        var convars = Store.Groups.First(g => g.Id == "convars");
        string remote = Path.Combine(other.Dir, @"remote\user_convars.vcfg");
        var rt = Kv.Parse(File.ReadAllText(remote, Utf8));
        Kv.Set(rt, "config" + Kv.Sep + "convars" + Kv.Sep + "dota_camera_speed", "1234");
        File.WriteAllText(remote, Kv.Write(rt, "\n"), Utf8);
        File.SetLastWriteTimeUtc(remote, DateTime.UtcNow.AddMinutes(5));
        string remoteText = File.ReadAllText(remote, Utf8);
        Check(Store.CurrentFile(other, convars) == remote, "云端那份较新 → 以它为准");
        Store.Restore(other, Store.Compare(other).Where(d => d.G == convars).ToList());
        Store.Undo(Store.LastUndoable(), accts);
        Check(Store.CurrentFile(other, convars) == remote && File.ReadAllText(remote, Utf8) == remoteText, "撤销后仍是云端那份较新，内容也回来了");

        Console.WriteLine("11. 速度");
        sw.Restart();
        foreach (var a in accts) Store.Compare(a);
        Console.WriteLine("    比较 3 个号：" + sw.ElapsedMilliseconds + " ms");

        Console.WriteLine(fails == 0 ? "全部通过" : fails + " 项没通过");
        return fails == 0 ? 0 : 1;
    }

    static string Short(string s) { return s.Length > 40 ? s.Substring(0, 40) + "…" : s; }

    static void RoundTrip(string real)
    {
        int files = 0, same = 0, accounts = 0;
        foreach (var d in Directory.GetDirectories(real))
        {
            string dir = Path.Combine(d, "570");
            if (!Directory.Exists(dir)) continue;
            accounts++;
            var kvFiles = Store.Groups.Where(g => g.ItemWise).SelectMany(g => g.Copies).Concat(new[] { @"remote\scripts\control_groups.txt" });
            foreach (var c in kvFiles)
            {
                string f = Path.Combine(dir, c);
                if (!File.Exists(f)) continue;
                files++;
                byte[] b = File.ReadAllBytes(f);
                string t = Utf8.GetString(b);
                byte[] o = Utf8.GetBytes(Kv.Write(Kv.Parse(t), t.Contains("\r\n") ? "\r\n" : "\n"));
                if (o.SequenceEqual(b)) same++;
                else
                {
                    int i = 0; while (i < b.Length && i < o.Length && b[i] == o[i]) i++;
                    Console.WriteLine("    不一样：" + Path.GetFileName(d) + "\\" + c + "，第 " + i + " 字节起（共 " + b.Length + "/" + o.Length + "）");
                }
            }
        }
        Check(files > 0 && same == files, accounts + " 个号的 " + files + " 个文件，原样写回 " + same + " 个一字不差");
    }

    static List<string> IgnoredLeaves(Account a)
    {
        var list = new List<string>();
        foreach (var g in Store.Groups.Where(x => x.ItemWise))
        {
            string f = Store.CurrentFile(a, g);
            if (f == null) continue;
            foreach (var kv in Kv.Leaves(Kv.Parse(File.ReadAllText(f, Utf8))))
                if (Labels.Ignored(g, kv.Key)) list.Add(g.Id + "|" + kv.Key + "|" + kv.Value);
        }
        return list;
    }

    static void CopiesConsistent(Account a)
    {
        foreach (var g in Store.Groups)
        {
            var texts = new List<string>();
            foreach (var c in g.Copies)
            {
                string f = Path.Combine(a.Dir, c);
                if (!File.Exists(f)) continue;
                byte[] b = File.ReadAllBytes(f);
                string t = Utf8.GetString(b);
                bool bom = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
                bool local = c.StartsWith("local");
                bool crlfOk = local ? t.Replace("\r\n", "").IndexOf('\n') < 0 : t.IndexOf('\r') < 0;
                if (bom || (g.ItemWise && !crlfOk)) Check(false, g.Title + " " + c + "：" + (bom ? "有 BOM" : "换行不对"));
                texts.Add(t.Replace("\r\n", "\n"));
            }
            if (texts.Count > 1) Check(texts.All(x => x == texts[0]), g.Title + "：" + texts.Count + " 份副本内容一致，换行各自正确");
        }
    }

    static bool SameTree(string a, string b)
    {
        var fa = Directory.GetFiles(a, "*", SearchOption.AllDirectories).Select(f => f.Substring(a.Length)).OrderBy(x => x).ToList();
        var fb = Directory.GetFiles(b, "*", SearchOption.AllDirectories).Select(f => f.Substring(b.Length)).OrderBy(x => x).ToList();
        if (!fa.SequenceEqual(fb)) { Console.WriteLine("    文件不同：" + string.Join(",", fa.Except(fb)) + " / " + string.Join(",", fb.Except(fa))); return false; }
        foreach (var f in fa)
            if (!File.ReadAllBytes(a + f).SequenceEqual(File.ReadAllBytes(b + f))) { Console.WriteLine("    内容不同：" + f); return false; }
        return true;
    }

    static void CopyTree(string from, string to)
    {
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string dst = to + f.Substring(from.Length);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(f, dst);
        }
    }
}
