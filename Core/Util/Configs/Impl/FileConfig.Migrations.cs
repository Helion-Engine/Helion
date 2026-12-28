using Helion.Util.Configs.Components;
using Helion.Window.Input;
using Helion.World.StatusBar;
using System;

namespace Helion.Util.Configs.Impl;

public partial class FileConfig
{
    private void MigrateValues()
    {
        if (Internal.Version >= (int)ConfigVersion.Current)
            return;

        if (Internal.Version == (int)ConfigVersion.Default)
            LegacyMigrations();

        (ConfigVersion, Action)[] migrations =
        [
           (ConfigVersion.Version_1_2_WeaponBinds, SetWeaponBinds),
           (ConfigVersion.Version_1_2_SoundDefault, UpdateSoundDefaults)
        ];

        foreach ((var version, var action) in migrations)
        {
            if (Internal.Version >= (int)version)
                continue;

            action();
        }

        Internal.Version.Set((int)ConfigVersion.Current);
    }

    private void SetWeaponBinds()
    {
        Keys.Add(Key.Zero, Constants.Input.WeaponSlot0);
        Keys.Add(Key.Eight, Constants.Input.WeaponSlot8);
        Keys.Add(Key.Nine, Constants.Input.WeaponSlot9);
    }

    private void UpdateSoundDefaults()
    {
        if (Audio.MaxSounds.Value == 32)
            Audio.MaxSounds.Set(128);
        if (Audio.SameSoundLimit.Value == 0)
            Audio.SameSoundLimit.Set(4);
    }

    private void LegacyMigrations()
    {
        if (string.IsNullOrEmpty(Hud.StatusBarLayout.Value))
        {
            var oldSize = Hud.StatusBarSize.Value;
            string migratedName = oldSize switch
            {
                StatusBarSizeType.Full => "Full",
                StatusBarSizeType.Hidden => "Hidden",
                _ => "Minimal"
            };
            Hud.StatusBarLayout.Set(migratedName);
        }

        if (Hud.MoveBob.Value != 1.0)
        {
            Hud.ViewBob.Set(Hud.MoveBob.Value);
            Hud.WeaponBob.Set(Hud.MoveBob.Value);
            Hud.MoveBob.Set(1.0);
        }

        if (Render.FakeContrast == false)
        {
            Render.ContrastMode.Set(RenderContrastMode.Off);
            Render.FakeContrast.Set(true);
        }
    }
}
