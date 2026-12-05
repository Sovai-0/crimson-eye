using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CrimsonEye;

internal sealed class FrameTicker : IDisposable
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 4 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double nextFrame;
    private bool highResolution;
    public int Limit { get; set; } = 60;
    public double Now => clock.Elapsed.TotalSeconds;
    public event Action<double>? Frame;

    public FrameTicker()
    {
        timer.Tick += (_, _) =>
        {
            double now = Now;
            if (now < nextFrame)
                return;
            nextFrame = Math.Max(now - 1.0 / Limit, nextFrame) + 1.0 / Limit;
            Frame?.Invoke(now);
        };
    }

    public void Start()
    {
        if (timer.Enabled)
            return;
        nextFrame = Now;
        highResolution = TimeBeginPeriod(1) == 0;
        timer.Start();
    }

    public void Stop()
    {
        timer.Stop();
        if (highResolution)
            TimeEndPeriod(1);
        highResolution = false;
    }

    public void Dispose()
    {
        Stop();
        timer.Dispose();
    }

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")] private static extern uint TimeBeginPeriod(uint period);
    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")] private static extern uint TimeEndPeriod(uint period);
}
