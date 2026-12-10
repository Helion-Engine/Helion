using Helion.Util.Configs.Impl;
using Helion.Util.Configs.Values;

namespace Helion.Util.Configs.Components;

public enum ConfigVersion
{
    Default,
    Version_1_2_WeaponBinds,
}

public class ConfigInternal : ConfigElement<ConfigInternal>
{
    [ConfigInfo("Version", appInternal: true)]
    public readonly ConfigValue<int> Version = new(0);
}
