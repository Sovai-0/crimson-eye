using System.ComponentModel;
using System.Diagnostics;

namespace CrimsonEye;

internal sealed class WallpaperWorker : ApplicationContext
{
    private readonly FrameTicker ticker = new();
    private readonly System.Windows.Forms.Timer maintenance = new() { Interval = 360 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly EyeScene scene = new();
    private readonly Process owner;
    private readonly EventWaitHandle ready;
    private readonly EventWaitHandle stop;
    private readonly SettingsStore store;
    private readonly SessionEvents session;
    private AppSettings settings;
    private DateTime settingsWriteTime;
    private DesktopSurface? surface;
    private Renderer? renderer;
    private Rectangle bounds;
    private Rectangle workArea;
    private double retryAt;
    private double? failedAt;
    private bool readySignaled;
    private bool disposed;
    public int Result { get; private set; }

    private WallpaperWorker(string prefix, int ownerId, string settingsPath)
    {
        owner = Process.GetProcessById(ownerId);
        // Open and retain the owner handle so a restarted PID cannot take its place.
        _ = owner.Handle;
        ready = EventWaitHandle.OpenExisting(prefix + ".ready");
        stop = EventWaitHandle.OpenExisting(prefix + ".stop");
        store = new SettingsStore(Path.GetDirectoryName(settingsPath));
        settings = store.Load();
        session = new SessionEvents(() => Refresh());
        ticker.Frame += Draw;
        maintenance.Tick += (_, _) => Refresh();
        maintenance.Start();
    }

    public static int Run(string prefix, int owner, string settingsPath)
    {
        using var worker = new WallpaperWorker(prefix, owner, settingsPath);
        Application.Run(worker);
        return worker.Result;
    }

    internal static Screen TargetScreen(string? device, Screen[] screens) =>
        screens.FirstOrDefault(screen => screen.DeviceName == device)
        ?? screens.First(screen => screen.Primary);

    private void Refresh()
    {
        if (disposed)
            return;
        if (stop.WaitOne(0) || owner.HasExited)
        {
            ticker.Stop();
            ExitThread();
            return;
        }

        double now = clock.Elapsed.TotalSeconds;
        DateTime writeTime = File.GetLastWriteTimeUtc(store.FilePath);
        if (writeTime != settingsWriteTime)
        {
            settingsWriteTime = writeTime;
            settings = store.Load();
        }

        var display = TargetScreen(settings.Wallpaper.Monitor, Screen.AllScreens);
        Rectangle wanted = display.Bounds;
        workArea = display.WorkingArea;
        workArea.Offset(-wanted.Left, -wanted.Top);
        if (surface is not { IsAttached: true })
            ReleaseSurface();
        if (session.IsPaused)
        {
            ticker.Stop();
            return;
        }

        try
        {
            if (surface is null)
            {
                if (now < retryAt)
                    return;
                surface = new DesktopSurface(wanted);
                if (!surface.IsBelowIcons)
                    throw new InvalidOperationException("Explorer не принял окно обоев.");
                renderer = new Renderer(surface.Handle);
                bounds = wanted;
            }
            else if (wanted != bounds || !surface.IsBelowIcons)
            {
                surface.Place(wanted);
                if (!surface.IsBelowIcons)
                    throw new InvalidOperationException("Explorer изменил порядок слоёв.");
                bounds = wanted;
            }

            if (readySignaled && DesktopOcclusion.IsCovered(display.WorkingArea, surface.Host))
            {
                ticker.Stop();
                return;
            }
            ticker.Limit = settings.Wallpaper.Fps;
            ticker.Start();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or SharpGen.Runtime.SharpGenException)
        {
            Recover(now);
        }
    }

    private void Draw(double now)
    {
        if (surface is not { IsAttached: true })
        {
            Recover(clock.Elapsed.TotalSeconds);
            return;
        }

        try
        {
            var frame = scene.Update(now, EyeMotion.ReadCursor(), bounds, settings.Eye, settings.Style);
            renderer!.Draw(surface.ClientSize, frame, clock: settings.Clock, reducedMotion: settings.Eye.ReducedMotion,
                clockArea: workArea);
            failedAt = null;
            if (!readySignaled)
            {
                readySignaled = true;
                ready.Set();
            }
        }
        catch (Exception error) when (error is SharpGen.Runtime.SharpGenException or Win32Exception)
        {
            Recover(clock.Elapsed.TotalSeconds);
        }
    }

    private void Recover(double now)
    {
        ReleaseSurface();
        failedAt ??= now;
        retryAt = now + 0.7;
        if (now - failedAt > 9)
        {
            Result = 1;
            ExitThread();
        }
    }

    private void ReleaseSurface()
    {
        ticker.Stop();
        renderer?.Dispose();
        renderer = null;
        surface?.Dispose();
        surface = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            maintenance.Dispose();
            ReleaseSurface();
            ticker.Dispose();
            session.Dispose();
            owner.Dispose();
            ready.Dispose();
            stop.Dispose();
        }
        base.Dispose(disposing);
    }
}
