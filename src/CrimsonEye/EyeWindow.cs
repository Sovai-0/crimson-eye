using System.Runtime.InteropServices;

namespace CrimsonEye;

internal sealed class EyeWindow : Form
{
    private readonly SettingsStore store;
    private AppSettings settings;
    private readonly FrameTicker ticker = new();
    private readonly EyeScene eye = new();
    private readonly MenuStrip menu = new();
    private readonly Surface panel = new();
    private readonly Icon appIcon = new(typeof(EyeWindow), "Assets.CrimsonEye.ico");
    private readonly NotifyIcon tray = new();
    private readonly System.Windows.Forms.Timer saveTimer = new() { Interval = 450 };
    private readonly System.Windows.Forms.Timer occlusionTimer = new() { Interval = 380 };
    private readonly System.Windows.Forms.Timer wallpaperTimer = new() { Interval = 150 };
    private WallpaperProcess? wallpaper;
    private bool wallpaperActive;
    private Renderer? renderer;
    private nint renderHandle;
    private SettingsWindow? settingsWindow;
    private WindowMode? appliedMode;
    private Rectangle windowBounds;
    private double fpsStart;
    private int frameCount;
    private bool adjustingWindow;
    private bool saveFailed;
    private bool disposed;

    public EyeWindow(SettingsStore store)
    {
        this.store = store;
        settings = store.Load();
        Text = "Crimson Eye";
        WindowTheme.Apply(this);
        Icon = appIcon;
        BackColor = Color.Black;
        ClientSize = new Size(1000, 650);
        MinimumSize = new Size(320, 240);
        StartPosition = FormStartPosition.Manual;

        panel.Dock = DockStyle.Fill;
        panel.HandleDestroyed += (_, _) =>
        {
            renderer?.Dispose();
            renderer = null;
        };
        panel.MouseDown += (_, args) =>
        {
            if (args.Button == MouseButtons.Left && args.Y <= 28 && appliedMode == WindowMode.Borderless)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 2, 0);
            }
        };
        panel.ContextMenuStrip = new ContextMenuStrip();
        panel.ContextMenuStrip.Items.Add("Настройки", null, (_, _) => OpenSettings());
        panel.ContextMenuStrip.Items.Add("Сделать обоями", null, (_, _) => StartWallpaper());
        panel.ContextMenuStrip.Items.Add("Обычное окно", null, (_, _) => SetMode(WindowMode.Windowed));
        panel.ContextMenuStrip.Items.Add("Выход", null, (_, _) => Close());
        Controls.Add(panel);
        Controls.Add(menu);
        menu.Items.Add("Сделать обоями", null, (_, _) => StartWallpaper());
        menu.Items.Add("Настройки", null, (_, _) => OpenSettings());
        var viewing = new ToolStripMenuItem("Окно");
        viewing.DropDownItems.Add("Обычное", null, (_, _) => SetMode(WindowMode.Windowed));
        viewing.DropDownItems.Add("Без рамок", null, (_, _) => SetMode(WindowMode.Borderless));
        viewing.DropDownItems.Add("Во весь экран", null, (_, _) => SetMode(WindowMode.Fullscreen));
        menu.Items.Add(viewing);
        MainMenuStrip = menu;

        tray.Icon = Icon;
        tray.Text = "Crimson Eye";
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Сделать обоями", null, (_, _) => StartWallpaper());
        tray.ContextMenuStrip.Items.Add("Показать окно", null, (_, _) => ShowPreview());
        tray.ContextMenuStrip.Items.Add("Настройки", null, (_, _) => OpenSettings());
        tray.ContextMenuStrip.Items.Add("Обычное окно", null, (_, _) => { SetMode(WindowMode.Windowed); ShowPreview(); });
        tray.ContextMenuStrip.Items.Add("Выход", null, (_, _) => Close());
        tray.DoubleClick += (_, _) => ShowPreview();
        tray.Visible = true;

        windowBounds = VisibleBounds(settings.Window.Placement);
        Bounds = windowBounds;
        ApplyWindowSettings();
        ticker.Frame += DrawFrame;
        saveTimer.Tick += (_, _) => FlushSettings();
        occlusionTimer.Tick += (_, _) => UpdatePreviewOcclusion();
        wallpaperTimer.Tick += (_, _) => WatchWallpaper();
        VisibleChanged += (_, _) => SyncRendering();
        Resize += (_, _) => { RememberWindow(); SyncRendering(); };
        Move += (_, _) => RememberWindow();
    }

    private void DrawFrame(double now)
    {
        if (panel.Width < 1 || panel.Height < 1)
            return;
        if (renderer is null || renderHandle != panel.Handle)
        {
            renderer?.Dispose();
            renderHandle = panel.Handle;
            renderer = new Renderer(renderHandle);
        }
        var frame = eye.Update(now, EyeMotion.ReadCursor(), panel.RectangleToScreen(panel.ClientRectangle),
            settings.Eye, settings.Style, Screen.FromHandle(Handle).Bounds);
        try
        {
            renderer.Draw(panel.ClientSize, frame, clock: settings.Clock, reducedMotion: settings.Eye.ReducedMotion);
        }
        catch (SharpGen.Runtime.SharpGenException error) when (error.ResultCode.Code is
            unchecked((int)0x887A0005) or unchecked((int)0x887A0006) or unchecked((int)0x887A0007))
        {
            renderer.Dispose();
            renderer = null;
            return;
        }
        frameCount++;
        if (now - fpsStart >= 1)
        {
            if (settings.Window.ShowFps)
                Text = $"Crimson Eye  ·  {frameCount / (now - fpsStart):F0} FPS";
            fpsStart = now;
            frameCount = 0;
        }
    }

    private void SyncRendering()
    {
        if (disposed)
            return;
        if (Visible && WindowState != FormWindowState.Minimized)
        {
            occlusionTimer.Start();
            UpdatePreviewOcclusion();
        }
        else
        {
            occlusionTimer.Stop();
            PausePreview();
        }
    }

    private void UpdatePreviewOcclusion()
    {
        if (IsHandleCreated && DesktopOcclusion.IsCovered(panel.RectangleToScreen(panel.ClientRectangle), Handle))
            PausePreview();
        else
            ticker.Start();
    }

    private void PausePreview()
    {
        ticker.Stop();
        frameCount = 0;
        fpsStart = ticker.Now;
    }

    internal void ShowPreview()
    {
        StopWallpaper();
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
    }

    internal bool WallpaperActive => wallpaperActive;
    internal int? WallpaperProcessId => wallpaper?.Id;

    internal void StartWallpaper()
    {
        if (wallpaper is not null || !FlushSettings())
            return;

        try
        {
            wallpaper = new WallpaperProcess(store);
            wallpaperTimer.Start();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            ReportWallpaperError();
        }
    }

    private void WatchWallpaper()
    {
        if (wallpaper!.Exited || wallpaper.TimedOut)
        {
            StopWallpaper();
            ReportWallpaperError();
            ShowPreview();
        }
        else if (!wallpaperActive && wallpaper.Ready)
        {
            wallpaperActive = true;
            Hide();
            renderer?.Dispose();
            renderer = null;
        }
    }

    private void StopWallpaper()
    {
        wallpaperTimer.Stop();
        var previous = wallpaper;
        wallpaper = null;
        wallpaperActive = false;
        previous?.Dispose();
    }

    private void ReportWallpaperError() => tray.ShowBalloonTip(4500, "Crimson Eye",
        "Не удалось запустить обои на рабочем столе Explorer.", ToolTipIcon.Warning);

    private void OpenSettings()
    {
        if (settingsWindow is { IsDisposed: false })
        {
            settingsWindow.Activate();
            return;
        }
        settingsWindow = new SettingsWindow(settings, ApplySettings) { Icon = appIcon };
        settingsWindow.Show();
    }

    private void SetMode(WindowMode mode)
    {
        ApplySettings(settings with { Window = settings.Window with { Mode = mode } });
        settingsWindow?.RefreshSettings(settings);
    }

    private void ApplySettings(AppSettings current)
    {
        if (current.Wallpaper.AutoStart != settings.Wallpaper.AutoStart)
        {
            try
            {
                WallpaperProcess.SetAutoStart(current.Wallpaper.AutoStart);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                current = current with { Wallpaper = current.Wallpaper with { AutoStart = settings.Wallpaper.AutoStart } };
                settingsWindow?.RefreshSettings(current);
                tray.ShowBalloonTip(4000, "Crimson Eye", "Windows отклонила изменение автозапуска.", ToolTipIcon.Warning);
            }
        }
        settings = (current with { Window = current.Window with { Placement = Placement.FromRectangle(windowBounds) } }).Validated();
        ApplyWindowSettings();
        ScheduleSave();
    }

    private void ApplyWindowSettings()
    {
        ticker.Limit = settings.Window.Fps;
        TopMost = settings.Window.AlwaysOnTop;
        if (!settings.Window.ShowFps)
            Text = "Crimson Eye";
        if (appliedMode == settings.Window.Mode)
            return;

        adjustingWindow = true;
        try
        {
            var target = Screen.FromRectangle(windowBounds).Bounds;
            appliedMode = settings.Window.Mode;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = appliedMode == WindowMode.Windowed ? FormBorderStyle.Sizable : FormBorderStyle.None;
            menu.Visible = appliedMode == WindowMode.Windowed;
            Bounds = appliedMode == WindowMode.Fullscreen ? target : VisibleBounds(Placement.FromRectangle(windowBounds));
        }
        finally
        {
            adjustingWindow = false;
        }
    }

    private static Rectangle VisibleBounds(Placement? placement)
    {
        var requested = placement?.ToRectangle() ?? Rectangle.Empty;
        var monitor = requested.IsEmpty ? Screen.PrimaryScreen! : Screen.FromRectangle(requested);
        Rectangle work = monitor.WorkingArea;
        if (requested.IsEmpty || !Screen.AllScreens.Any(screen =>
            Rectangle.Intersect(screen.WorkingArea, requested) is { Width: >= 100, Height: >= 60 }))
            requested = new Rectangle(work.X + (work.Width - 1016) / 2, work.Y + (work.Height - 690) / 2, 1016, 690);
        int width = Math.Min(requested.Width, work.Width);
        int height = Math.Min(requested.Height, work.Height);
        return new Rectangle(Math.Clamp(requested.X, work.Left, work.Right - width),
            Math.Clamp(requested.Y, work.Top, work.Bottom - height), width, height);
    }

    private void RememberWindow()
    {
        if (adjustingWindow || !Visible || WindowState != FormWindowState.Normal || appliedMode == WindowMode.Fullscreen)
            return;
        windowBounds = Bounds;
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        saveTimer.Stop();
        saveTimer.Start();
    }

    private bool FlushSettings()
    {
        saveTimer.Stop();
        settings = settings with { Window = settings.Window with { Placement = Placement.FromRectangle(windowBounds) } };
        try
        {
            store.Save(settings);
            saveFailed = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!saveFailed)
                tray.ShowBalloonTip(4000, "Crimson Eye", "Не удалось сохранить настройки.", ToolTipIcon.Warning);
            saveFailed = true;
        }
        return !saveFailed;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        occlusionTimer.Stop();
        ticker.Stop();
        FlushSettings();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            StopWallpaper();
            wallpaperTimer.Dispose();
            occlusionTimer.Dispose();
            ticker.Dispose();
            saveTimer.Dispose();
            settingsWindow?.Dispose();
            renderer?.Dispose();
            tray.Visible = false;
            panel.ContextMenuStrip?.Dispose();
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            appIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class Surface : Panel
    {
        public Surface() => SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        protected override void OnPaint(PaintEventArgs e) { }
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
