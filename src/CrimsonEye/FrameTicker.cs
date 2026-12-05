using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CrimsonEye;

internal sealed class FrameTicker : IDisposable
{
    private readonly AutoResetEvent wake = new(false);
    private readonly EventWaitHandle deadline;
    private readonly WindowsFormsSynchronizationContext ui = new();
    private readonly Thread scheduler;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private volatile bool running;
    private volatile bool disposed;
    private int pending;
    private int generation;
    private volatile int limit = 60;
    public int Limit { get => limit; set => limit = value; }
    public double Now => clock.Elapsed.TotalSeconds;
    public event Action<double>? Frame;

    public FrameTicker()
    {
        nint timer = CreateWaitableTimerEx(0, null, 2, 0x00100002); // High resolution, synchronize and modify.
        if (timer == 0)
            timer = CreateWaitableTimerEx(0, null, 0, 0x00100002);
        if (timer == 0)
            throw new Win32Exception();
        deadline = new AutoResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(timer, ownsHandle: true) };
        scheduler = new Thread(Schedule) { IsBackground = true, Name = "Crimson Eye frame clock" };
        scheduler.Start();
    }

    public void Start()
    {
        if (running || disposed)
            return;
        running = true;
        wake.Set();
    }

    public void Stop()
    {
        if (!running || disposed)
            return;
        running = false;
        Interlocked.Increment(ref generation);
        wake.Set();
    }

    private void Schedule()
    {
        WaitHandle[] signals = [wake, deadline];
        double next = Now;
        while (!disposed)
        {
            if (!running)
            {
                wake.WaitOne();
                next = Now;
                continue;
            }

            double now = Now;
            if (now < next)
            {
                long due = -(long)Math.Ceiling((next - now) * TimeSpan.TicksPerSecond);
                if (SetWaitableTimerEx(deadline.SafeWaitHandle, ref due, 0, 0, 0, 0, 0))
                {
                    if (WaitHandle.WaitAny(signals) == 0)
                        next = Now;
                }
                else
                {
                    wake.WaitOne(Math.Max(1, (int)((next - now) * 1000)));
                }
                continue;
            }

            double period = 1.0 / limit;
            next = Math.Max(now + period * 0.7, next + period);
            if (Interlocked.CompareExchange(ref pending, 1, 0) == 0)
                ui.Post(Deliver, Volatile.Read(ref generation));
        }
    }

    private void Deliver(object? scheduledGeneration)
    {
        try
        {
            if (!disposed && running && scheduledGeneration is int value && value == Volatile.Read(ref generation))
                Frame?.Invoke(Now);
        }
        finally
        {
            Interlocked.Exchange(ref pending, 0);
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        wake.Set();
        scheduler.Join();
        deadline.Dispose();
        wake.Dispose();
        ui.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWaitableTimerEx(nint attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimerEx(SafeWaitHandle timer, ref long due, int period, nint completion,
        nint argument, nint wakeContext, uint tolerableDelay);
}
