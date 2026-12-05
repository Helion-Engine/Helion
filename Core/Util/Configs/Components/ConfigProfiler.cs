using Helion.Util.Configs.Impl;
using Helion.Util.Configs.Options;
using Helion.Util.Configs.Values;
using static Helion.Util.Configs.Values.ConfigFilters;

namespace Helion.Util.Configs.Components;

public class ConfigDeveloperProfiler : ConfigElement<ConfigDeveloperProfiler>
{
    [ConfigInfo("", save: false, legacy: true)]
    [OptionMenu(OptionSectionType.Misc, "", disabled: true, spacer: true)]
    public readonly ConfigValueHeader ProfilerHeader = new("Profiler");

    [ConfigInfo("Shows all values for profilers and render counts.")]
    [OptionMenu(OptionSectionType.Misc, "Show")]
    public readonly ConfigValue<bool> All = new(false);

    [ConfigInfo("Shows values for adaptive render mode.")]
    public readonly ConfigValue<bool> AdaptiveMode = new(false);

    [ConfigInfo("Shows values for draw counts.")]
    public readonly ConfigValue<bool> Draw = new(false);

    [ConfigInfo("Shows values for vertex counts.")]
    public readonly ConfigValue<bool> Vertex = new(false);

    [ConfigInfo("Shows values times from the world profiler.")]
    public readonly ConfigValue<bool> World = new(false);

    [ConfigInfo("Shows values times from the render profiler.")]
    public readonly ConfigValue<bool> Render = new(false);

    [ConfigInfo("Shows values times from miscellaneous profilers.")]
    public readonly ConfigValue<bool> Misc = new(false);

    [ConfigInfo("The threshold for marking time values in red.")]
    public readonly ConfigValue<double> TimeMarkThreshold = new(2, Greater(0.0));
}
