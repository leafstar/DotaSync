// Dota 设置同步 —— keeps each Steam account's Dota 2 settings in line with one saved standard (your main account's).
// Start: one window; starting it again brings that window back. --shot renders the window to a PNG without showing it.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("Dota 设置同步")]
[assembly: AssemblyProduct("DotaSync")]
[assembly: AssemblyDescription("Keeps Dota 2 settings of Steam accounts in line with one saved standard")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

static class App
{
    [STAThread]
    static int Main(string[] args)
    {
        Store.UserData = Path.Combine(Store.FindSteam(), "userdata");
        Store.Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "存档");
        if (args.Length >= 2 && args[0] == "--shot") return Shot(args);

        bool first;
        var one = new Mutex(true, "DotaSync-one-window", out first);
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, "DotaSync-show-window");
        if (!first) { show.Set(); return 0; }

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.DispatcherUnhandledException += (s, e) =>
        {
            MessageBox.Show("出错了：" + e.Exception.Message, "Dota 设置同步", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
        var w = new MainWindow();
        var waiter = new Thread(() => { while (show.WaitOne()) w.Dispatcher.BeginInvoke(new Action(w.Bring)); }) { IsBackground = true };
        waiter.Start();
        app.Run(w);
        GC.KeepAlive(one);
        return 0;
    }

    // --shot <png> [--data <userdata>] [--root <存档 folder>] [--select <account id>] [--size <w>x<h>] [--scale <n>]
    //              [--active <account id>] [--no-dota]       (the last two stand in for Steam / Dota, for pictures)
    static int Shot(string[] a)
    {
        int wd = 1120, ht = 740; double scale = 1; string select = null;
        for (int i = 2; i < a.Length; i++)
        {
            string v = i + 1 < a.Length ? a[i + 1] : "";
            switch (a[i])
            {
                case "--data": Store.UserData = v; i++; break;
                case "--root": Store.Root = v; i++; break;
                case "--select": select = v; i++; break;
                case "--size": var p = v.Split('x'); wd = int.Parse(p[0]); ht = int.Parse(p[1]); i++; break;
                case "--scale": scale = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture); i++; break;
                case "--active": string id = v; Store.ActiveUserId = () => id; i++; break;
                case "--no-dota": Store.IsDotaRunning = () => false; break;
            }
        }
        var w = new MainWindow();
        if (select != null) w.Select(select);
        var root = w.Root;
        w.Content = null;
        root.Measure(new Size(wd, ht));
        root.Arrange(new Rect(0, 0, wd, ht));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Round(wd * scale), (int)Math.Round(ht * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(a[1])) enc.Save(f);
        return 0;
    }
}
