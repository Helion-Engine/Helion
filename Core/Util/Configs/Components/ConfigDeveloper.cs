using Helion.Util.Configs.Impl;
using Helion.Util.Configs.Values;
using static Helion.Util.Configs.Values.ConfigFilters;

namespace Helion.Util.Configs.Components;

public class ConfigDeveloperProfiler : ConfigElement<ConfigDeveloperProfiler>
{
    [ConfigInfo("Shows values for adaptive render mode.")]
    public readonly ConfigValue<bool> AdaptiveMode = new(false);

    [ConfigInfo("Shows all values for profilers and render counts.")]
    public readonly ConfigValue<bool> ShowAll = new(false);

    [ConfigInfo("Shows values for draw counts.")]
    public readonly ConfigValue<bool> DrawCounts = new(false);

    [ConfigInfo("Shows values for vertex counts.")]
    public readonly ConfigValue<bool> VertexCounts = new(false);

    [ConfigInfo("Shows values times from the world profiler.")]
    public readonly ConfigValue<bool> World = new(false);

    [ConfigInfo("Shows values times from the render profiler.")]
    public readonly ConfigValue<bool> Render = new(false);

    [ConfigInfo("Shows values times from miscellaneous profilers.")]
    public readonly ConfigValue<bool> Misc = new(false);

    [ConfigInfo("The threshold for marking time values in red.")]
    public readonly ConfigValue<double> TimeMarkThreshold = new(2, Greater(0.0));
}

public class ConfigDeveloperRender : ConfigElement<ConfigDeveloperRender>
{
    [ConfigInfo("Draw rendering debug information.", save: false)]
    public readonly ConfigValue<bool> Debug = new(false);

    [ConfigInfo("Draw the tracers from autoaim and shooting for the player.", save: false)]
    public readonly ConfigValue<bool> Tracers = new(false);

    [ConfigInfo("Locks rendering to current state.", save: false)]
    public readonly ConfigValue<bool> Lock = new(false);
}

public class ConfigDeveloper: ConfigElement<ConfigDeveloper>
{
    public readonly ConfigDeveloperRender Render = new();
    public readonly ConfigDeveloperProfiler Profiler = new();

    [ConfigInfo("Mark flooded areas on the automap.", save: true)]
    public readonly ConfigValue<bool> MarkFlood = new(false);

    [ConfigInfo("Log marked special info.", save: true)]
    public readonly ConfigValue<bool> LogMarkSpecials = new(false);

    [ConfigInfo("Use ReversedZ.", save: true, restartRequired: true)]
    public readonly ConfigValue<bool> UseReversedZ = new(false);

    [ConfigInfo("Force usage of ReversedZ. Only used if Developer.ReversedZ is set.", save: true, restartRequired: true)]
    public readonly ConfigValue<bool> ReversedZ = new(false);

    [ConfigInfo("Log garbage collection events.", save: true)]
    public readonly ConfigValue<bool> LogGC = new(false);

    [ConfigInfo("Logs profiled execution times that take longer than the provided millisecond value. 0=off", save: true)]
    public readonly ConfigValue<double> ProfilerTimeTrigger = new(0);

    [ConfigInfo("Adds debug labels to GL objects.", save: true, restartRequired: true)]
    public readonly ConfigValue<bool> DebugLabel = new(false);
}
