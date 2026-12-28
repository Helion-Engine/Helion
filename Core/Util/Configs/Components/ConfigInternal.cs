using Helion.Util.Configs.Impl;
using Helion.Util.Configs.Values;

namespace Helion.Util.Configs.Components;

public enum ConfigVersion
{
    Default = 0,
    Version_1_2_WeaponBinds = 1,
    Version_1_2_SoundDefault = 2,
    Current = Version_1_2_SoundDefault
}

public class ConfigInternal : ConfigElement<ConfigInternal>
{
    [ConfigInfo("Version", appInternal: true)]
    public readonly ConfigValue<int> Version = new(0);
}
