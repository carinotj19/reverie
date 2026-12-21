using System;
using System.IO;
using System.Threading;
using System.Windows;

static class Program
{
    public static readonly string Library = Path.Combine(AppContext.BaseDirectory, "Presets");
#if REVERIE_PREVIEW
    const bool Preview = true;
#else
    const bool Preview = false;
#endif
    internal static string SettingsFolder(bool preview) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        preview ? "Reverie Preview" : "Reverie", "Canvas");

    [STAThread]
    public static int Main(string[] args)
    {
        Desktop.SetProcessDpiAwarenessContext(-4);
        bool test = args is ["--check" or "--idle-check" or "--profile" or "--frames" or "--soak" or "--bench-secondary" or "--media-secondary" or "--check-secondary" or "--frames-secondary", _];
        bool core = args is ["--check-core", _];
        test |= core;
        var folder = test ? Path.GetFullPath(args[1]) : SettingsFolder(Preview);
        using var instance = new Mutex(true, test ? null : @"Local\Reverie.Canvas", out bool first);
        if (!first)
        {
            MessageBox.Show("Reverie is running. Double-click its icon in the notification area to edit.", "Reverie");
            return 0;
        }
        if (Environment.GetEnvironmentVariable("REVERIE_SOFTWARE") == "1" || (System.Windows.Media.RenderCapability.Tier >> 16)==0)
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            if(core && Directory.Exists(folder))return 2;
            if(test) Directory.CreateDirectory(folder);
            if(core)
            {
                Checks.Run(folder, desktop:false);
                File.WriteAllText(Path.Combine(folder,"passed.txt"),"OK");
                return 0;
            }
            if (test && args[0] is "--check" or "--check-secondary") Checks.Run(folder);
            bool profile = test && args[0] is "--profile" or "--soak";
            var studio = new Studio(folder, test && !profile);
            if (test)
            {
                if(args[0].EndsWith("-secondary"))studio.UseSecondary();
                if(args[0]=="--media-secondary"){app.Dispatcher.InvokeAsync(()=>studio.CheckOutput(folder));return app.Run();}
                if(args[0]=="--bench-secondary"){studio.Start();app.Dispatcher.InvokeAsync(()=>studio.Soak(folder,90));return app.Run();}
                if(args[0]=="--soak"){studio.Start();app.Dispatcher.InvokeAsync(()=>studio.Soak(folder));return app.Run();}
                if(args[0] is "--frames" or "--frames-secondary"){studio.MeasureFrames(folder);return app.Run();}
                if (profile || args[0] == "--idle-check") { studio.Start(); studio.IdleCheck(folder,profile?85:15); return app.Run(); }
                studio.Verify(folder);
                studio.Quit();
                File.WriteAllText(Path.Combine(folder, "passed.txt"), "OK");
                return 0;
            }
            studio.Start();
            return app.Run();
        }
        catch (Exception ex)
        {
            if (test) File.WriteAllText(Path.Combine(folder, "failure.txt"), ex.ToString());
            else MessageBox.Show(ex.ToString(), "Reverie");
            return 1;
        }
    }
}
