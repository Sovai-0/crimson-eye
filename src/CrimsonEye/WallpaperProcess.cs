using System.Diagnostics;
using Microsoft.Win32;

namespace CrimsonEye;

internal sealed class WallpaperProcess : IDisposable
{
    private readonly EventWaitHandle ready;
    private readonly EventWaitHandle stop;
    private readonly Process child;
    private readonly Stopwatch age = Stopwatch.StartNew();

    public int Id => child.Id;
    public bool Ready => !Exited && ready.WaitOne(0);
    public bool Exited => child.HasExited;
    public bool TimedOut => age.Elapsed.TotalSeconds > 12 && !Ready;

    public WallpaperProcess(SettingsStore store)
    {
        string prefix = "Local\\CrimsonEye." + Guid.NewGuid().ToString("N");
        ready = new EventWaitHandle(false, EventResetMode.ManualReset, prefix + ".ready");
        stop = new EventWaitHandle(false, EventResetMode.ManualReset, prefix + ".stop");
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("--wallpaper-worker");
            start.ArgumentList.Add(prefix);
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            start.ArgumentList.Add(store.FilePath);
            child = Process.Start(start) ?? throw new InvalidOperationException("Процесс обоев не запустился.");
        }
        catch
        {
            ready.Dispose();
            stop.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        try
        {
            stop.Set();
            if (!child.WaitForExit(1200))
            {
                try { child.Kill(); }
                catch (InvalidOperationException) when (child.HasExited) { }
                child.WaitForExit(800);
            }
        }
        finally
        {
            child.Dispose();
            stop.Dispose();
            ready.Dispose();
        }
    }

    public static void SetAutoStart(bool enabled)
    {
        const string name = "CrimsonEye";
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled)
            key.SetValue(name, $"\"{Environment.ProcessPath}\" --startup-wallpaper");
        else
            key.DeleteValue(name, throwOnMissingValue: false);
    }
}
