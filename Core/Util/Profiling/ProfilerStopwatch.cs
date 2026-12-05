using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Helion.Util.Profiling;

public class ProfilerStopwatch: ProfileComponent<ProfilerStopwatch>
{
    private static readonly Stopwatch StaticStopwatch = Stopwatch.StartNew();
    public static double ElapsedMilliseconds => StaticStopwatch.ElapsedTicks * TicksToMs;
    public static readonly TimeSpan UpdateFrequency = TimeSpan.FromMilliseconds(100);
    private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

    private readonly Stopwatch m_stopwatch = new();
    private long m_totalTicks;
    private double m_lastElapsed;

    public double FrameMilliseconds => m_stopwatch.ElapsedTicks * TicksToMs;
    public double TotalMilliseconds => m_totalTicks * TicksToMs;

    public double LastFrameMilliseconds { get; private set; }
    // Only updates per UpdateFrequency
    public double DisplayedMilliseconds { get; private set; }

    public override List<ProfilerPath> Profilers { get; } = [];

    public void Start()
    {
        m_stopwatch.Start();
    }

    public void Stop(bool recordDisplay = true)
    {
        m_stopwatch.Stop();
        LastFrameMilliseconds = FrameMilliseconds;

        if (recordDisplay && ElapsedMilliseconds - m_lastElapsed >= UpdateFrequency.Milliseconds)
        {
            DisplayedMilliseconds = FrameMilliseconds;
            m_lastElapsed = ElapsedMilliseconds;
        }

        m_totalTicks += m_stopwatch.ElapsedTicks;
    }

    internal void Reset()
    {
        m_stopwatch.Reset();
    }

    public void Clear()
    {
        Reset();
        Stop();
        DisplayedMilliseconds = 0;
        LastFrameMilliseconds = 0;
    }

    public override string ToString() => $"Frame = {FrameMilliseconds:0.######} ms, LastFrame = {LastFrameMilliseconds:0.######} Total = {TotalMilliseconds:0.####} ms";
}
