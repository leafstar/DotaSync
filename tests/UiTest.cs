// Dota 设置同步 —— drives the window's logic without showing it (ticks, buttons, questions answered by the test),
// on copies in a scratch folder. Built together with Ui.cs / Store.cs / Labels.cs / Kv.cs.
//   DotaSyncUiTest.exe <empty scratch folder> [main id] [other id] [third id]   (same choice of accounts as SelfTest)
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

static class UiTest
{
    static int fails;
    static string Main_, Other, Third;
    static MainWindow w;

    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what); if (!ok) fails++; }
    static object F(string name) { return typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w); }
    static void M(string name) { typeof(MainWindow).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(w, null); }
    static void SetAll(bool on) { typeof(MainWindow).GetMethod("SetAll", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(w, new object[] { on }); }
    static Button B(string name) { return (Button)F(name); }
    static int Rows() { return ((IList)F("rows")).Count; }
    static int Diffs(string id) { return Store.Compare(Store.Accounts().First(a => a.Id == id)).Count; }
    static string Status() { return ((TextBlock)F("status")).Text; }

    [STAThread]
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string scratch = Path.GetFullPath(args[0]);
        string real = Path.Combine(Store.FindSteam(), "userdata"), ud = Path.Combine(scratch, "Steam", "userdata");
        var ids = args.Skip(1).Take(3).ToArray();
        if (ids.Length < 3)
        {
            Store.UserData = real;
            ids = Store.Accounts().Where(a => Store.Groups.All(g => Store.CurrentFile(a, g) != null)).Select(a => a.Id).Take(3).ToArray();
            if (ids.Length < 3) { Console.WriteLine("需要至少 3 个在这台电脑上玩过 Dota 的号（或在参数里给出 3 个号的 ID）"); return 2; }
        }
        Main_ = ids[0]; Other = ids[1]; Third = ids[2];
        foreach (var id in new[] { Main_, Other, Third })
            foreach (var g in Store.Groups)
                foreach (var c in g.Copies)
                {
                    string src = Path.Combine(real, id, "570", c), dst = Path.Combine(ud, id, "570", c);
                    if (!File.Exists(src)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst);
                }
        Store.UserData = ud;
        Store.Root = Path.Combine(scratch, "存档");
        Store.RemoveFile = f => { if (!Path.GetFullPath(f).StartsWith(scratch + "\\")) throw new Exception("outside scratch"); File.Delete(f); };
        Store.IsDotaRunning = () => false;
        Store.ActiveUserId = () => "";
        string asked = null;
        MainWindow.Confirm = q => { asked = q; return true; };

        Console.WriteLine("1. 没有标准时");
        w = new MainWindow();
        w.Select(Main_);
        Check(Rows() == 0 && !B("restoreBtn").IsEnabled && B("saveStdBtn").IsEnabled, "没有差异行，恢复按钮灰着，可以存标准");
        M("SaveStandard");
        Check(asked != null && asked.Contains("作为标准") && Store.HasStandard && Store.StandardFrom == Main_, "点「整个存为标准」→ 先问，再存");
        Check(Status().Contains("标准已经存好"), "状态栏：" + Status());

        Console.WriteLine("2. 另一个号：勾选、恢复、撤销");
        w.Select(Other);
        int all = Diffs(Other), rows = Rows();
        Check(rows > 0 && B("restoreBtn").IsEnabled && ((string)B("restoreBtn").Content).Contains(rows.ToString()), "列出 " + rows + " 行（" + all + " 处细项），按钮写着数量");
        SetAll(false);
        Check(!B("restoreBtn").IsEnabled && !B("adoptBtn").IsEnabled, "全不选 → 两个按钮都灰");
        var sects = (IList)F("sects");
        var s0 = sects[0];
        var box = (CheckBox)s0.GetType().GetField("Box").GetValue(s0);
        var s0rows = (IList)s0.GetType().GetField("Rows").GetValue(s0);
        int s0diffs = s0rows.Cast<object>().Sum(r => ((IList)r.GetType().GetField("Ds").GetValue(r)).Count);
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(box.IsChecked == true && B("restoreBtn").IsEnabled, "点分组的勾 → 这组 " + s0rows.Count + " 行全选上");
        asked = null;
        M("Restore");
        Check(asked != null && asked.Contains("改回标准"), "恢复前先问");
        Check(Diffs(Other) == all - s0diffs, "只恢复了这一组：" + all + " → " + Diffs(Other));
        Check(Status().Contains("恢复成标准"), "状态栏：" + Status());
        Check(B("undoBtn").IsEnabled, "撤销按钮亮了");
        M("Undo");
        Check(Diffs(Other) == all, "撤销后又是 " + all + " 处");
        Check(!B("undoBtn").IsEnabled, "没有可撤销的了");

        Console.WriteLine("3. 回答「取消」时什么都不做");
        MainWindow.Confirm = q => false;
        SetAll(true);
        M("Restore");
        Check(Diffs(Other) == all && Store.LastUndoable() == null, "没改、也没留历史");
        MainWindow.Confirm = q => { asked = q; return true; };

        Console.WriteLine("4. 号在游戏里");
        Store.IsDotaRunning = () => true;
        Store.ActiveUserId = () => Other;
        M("Refresh");
        Check(!B("restoreBtn").IsEnabled && ((TextBlock)F("gameNote")).Visibility == Visibility.Visible, "恢复按钮灰着，显示提示");
        Check(B("adoptBtn").IsEnabled, "设为标准还能用");
        w.Select(Third);
        Check(B("restoreBtn").IsEnabled && ((TextBlock)F("gameNote")).Visibility == Visibility.Collapsed, "别的号照常能恢复");
        M("Restore");
        Check(Diffs(Third) == 0, "恢复了不在游戏里的号");
        M("Undo");
        Check(Diffs(Third) > 0, "撤销");
        Store.IsDotaRunning = () => false;
        Store.ActiveUserId = () => "";

        Console.WriteLine("5. 设为标准 / 整个替换标准");
        w.Select(Third);
        M("Refresh");
        var firstRow = ((IList)F("rows"))[0];
        SetAll(false);
        ((CheckBox)firstRow.GetType().GetField("Box").GetValue(firstRow)).IsChecked = true;
        int before = Diffs(Third);
        M("Adopt");
        Check(asked.Contains("不是主号"), "不是主号时提醒一句");
        Check(Diffs(Third) < before && Diffs(Main_) > 0, "这一项进了标准，主号在这项上就不一样了");
        M("Undo");
        Check(Diffs(Third) == before && Diffs(Main_) == 0, "撤销");
        M("SaveStandard");
        Check(Store.StandardFrom == Third && Diffs(Third) == 0, "整个替换标准");
        M("Undo");
        Check(Store.StandardFrom == Main_ && Diffs(Main_) == 0, "撤销后标准回到主号");

        Console.WriteLine(fails == 0 ? "全部通过" : fails + " 项没通过");
        return fails == 0 ? 0 : 1;
    }
}
