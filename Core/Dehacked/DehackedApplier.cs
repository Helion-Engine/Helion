using Helion.Graphics.Palettes;
using Helion.Maps.Shared;
using Helion.Resources.Definitions;
using Helion.Resources.Definitions.Decorate.Properties.Enums;
using Helion.Resources.Definitions.Decorate.States;
using Helion.Resources.Definitions.Language;
using Helion.Resources.Definitions.MapInfo;
using Helion.Resources.Definitions.SoundInfo;
using Helion.Util;
using Helion.Util.Extensions;
using Helion.World.Cheats;
using Helion.World.Entities;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.Composer;
using Helion.World.Entities.Definition.Flags;
using Helion.World.Entities.Definition.Properties;
using Helion.World.Entities.Definition.Properties.Components;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Inventories;
using NLog;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using static Helion.Dehacked.DehackedDefinition;

namespace Helion.Dehacked;

public class DehackedApplier
{
    record struct InitialRaise(EntityDefinition Definition, bool Raise);
    record struct WeaponAmmo(EntityDefinition Definition, int AmmoType);

    private static readonly Regex[] LevelRegex =
    [
        new(@"^level \d+: "),
        new(@"^E\dM\d: ")
    ];

    private static readonly Dictionary<string, string> MusicLookup = new(StringComparer.OrdinalIgnoreCase)
    {
        { "e1m1", "MUSIC_E1M1" },
        { "e1m2", "MUSIC_E1M2" },
        { "e1m3", "MUSIC_E1M3" },
        { "e1m4", "MUSIC_E1M4" },
        { "e1m5", "MUSIC_E1M5" },
        { "e1m6", "MUSIC_E1M6" },
        { "e1m7", "MUSIC_E1M7" },
        { "e1m8", "MUSIC_E1M8" },
        { "e1m9", "MUSIC_E1M9" },
        { "e2m1", "MUSIC_E2M1" },
        { "e2m2", "MUSIC_E2M2" },
        { "e2m3", "MUSIC_E2M3" },
        { "e2m4", "MUSIC_E2M4" },
        { "e2m5", "MUSIC_E2M5" },
        { "e2m6", "MUSIC_E2M6" },
        { "e2m7", "MUSIC_E2M7" },
        { "e2m8", "MUSIC_E2M8" },
        { "e2m9", "MUSIC_E2M9" },
        { "e3m1", "MUSIC_E3M1" },
        { "e3m2", "MUSIC_E3M2" },
        { "e3m3", "MUSIC_E3M3" },
        { "e3m4", "MUSIC_E3M4" },
        { "e3m5", "MUSIC_E3M5" },
        { "e3m6", "MUSIC_E3M6" },
        { "e3m7", "MUSIC_E3M7" },
        { "e3m8", "MUSIC_E3M8" },
        { "e3m9", "MUSIC_E3M9" },
        { "inter", "MUSIC_INTER" },
        { "intro", "MUSIC_INTRO" },
        { "bunny", "MUSIC_BUNNY" },
        { "victor", "MUSIC_VICTOR" },
        { "introa", "MUSIC_INTROA" },
        { "runnin", "MUSIC_RUNNIN" },
        { "stalks", "MUSIC_STALKS" },
        { "countd", "MUSIC_COUNTD" },
        { "betwee", "MUSIC_BETWEE" },
        { "doom", "MUSIC_DOOM" },
        { "the_da", "MUSIC_THE_DA" },
        { "shawn", "MUSIC_SHAWN" },
        { "ddtblu", "MUSIC_DDTBLU" },
        { "in_cit", "MUSIC_IN_CIT" },
        { "dead", "MUSIC_DEAD" },
        { "stlks2", "MUSIC_STLKS2" },
        { "theda2", "MUSIC_THEDA2" },
        { "doom2", "MUSIC_DOOM2" },
        { "ddtbl2", "MUSIC_DDTBL2" },
        { "runni2", "MUSIC_RUNNI2" },
        { "dead2", "MUSIC_DEAD2" },
        { "stlks3", "MUSIC_STLKS3" },
        { "romero", "MUSIC_ROMERO" },
        { "shawn2", "MUSIC_SHAWN2" },
        { "messag", "MUSIC_MESSAG" },
        { "count2", "MUSIC_COUNT2" },
        { "ddtbl3", "MUSIC_DDTBL3" },
        { "ampie", "MUSIC_AMPIE" },
        { "theda3", "MUSIC_THEDA3" },
        { "adrian", "MUSIC_ADRIAN" },
        { "messg2", "MUSIC_MESSG2" },
        { "romer2", "MUSIC_ROMER2" },
        { "tense", "MUSIC_TENSE" },
        { "shawn3", "MUSIC_OPENIN" },
        { "evil", "MUSIC_EVIL" },
        { "ultima", "MUSIC_ULTIMA" },
        { "read_m", "MUSIC_READ_M" },
        { "dm2ttl", "MUSIC_DM2TTL" },
        { "dm2int", "MUSIC_DM2INT" },
    };

    private static readonly Logger Log = LogManager.GetCurrentClassLogger();
    private readonly List<string> RemoveLabels = [];
    private readonly DehackedDefinition m_dehacked;
    private readonly Dictionary<int, EntityFrame> m_newEntityFrameLookup = [];
    private readonly Dictionary<int, string> m_newSpriteLookup = [];
    private readonly List<DehackedThing> m_applyPickupAmmo = [];
    private readonly List<DehackedThing> m_applyPickupWeapon = [];
    private readonly List<WeaponAmmo> m_applyWeaponAmmo = [];
    private EntityDefinition? m_playerDefinition;
    private int m_ammoDefIndex;

    private const int DehExtraSpriteStart = 145;
    private const int DehExtraSoundStart = 500;
    public const float TranslucentValue = 0.38069f;

    const int NoAmmoIndex = -1;
    const int NoAmmoIndexLegacy = 5;

    private static readonly int[] NoAmmoIndices = [NoAmmoIndex, NoAmmoIndexLegacy];

    public DehackedApplier(DefinitionEntries definitionEntries, DehackedDefinition dehacked)
    {
        m_dehacked = dehacked;

        for (int i = 0; i < 100; i++)
            m_newSpriteLookup[DehExtraSpriteStart + i] = $"SP{i.ToString(CultureInfo.InvariantCulture).PadLeft(2, '0')}";

        for (int i = 0; i < 200; i++)
        {
            string name = $"*deh/{i}";
            dehacked.SoundLookup[DehExtraSoundStart + i] = name;
            definitionEntries.SoundInfo.Add(name, new SoundInfo(name, $"dsfre{i.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0')}", 0));
        }
    }

    public void Apply(DehackedDefinition dehacked, DefinitionEntries definitionEntries, EntityDefinitionComposer composer)
    {
        m_playerDefinition = composer.GetByName("DoomPlayer");
        ApplyVanillaIndex(dehacked, definitionEntries.EntityFrameTable);

        ApplyBexSounds(dehacked, definitionEntries.SoundInfo);
        ApplySounds(dehacked, definitionEntries.SoundInfo);
        ApplyBexSprites(dehacked);

        ApplyThings(dehacked, definitionEntries.EntityFrameTable, composer);
        ApplyPointers(dehacked, definitionEntries.EntityFrameTable);
        ApplyFrames(dehacked, definitionEntries.EntityFrameTable);
        ApplyWeapons(dehacked, definitionEntries.EntityFrameTable, composer, definitionEntries.MapInfoDefinition.GameDefinition);
        ApplyAmmo(dehacked, composer);
        ApplyText(dehacked, definitionEntries.EntityFrameTable, definitionEntries.Language);
        ApplyCheats(dehacked);
        ApplyMisc(dehacked, definitionEntries, composer);

        ApplyPickupAmmoType(dehacked, composer, definitionEntries.EntityFrameTable);
        ApplyPickupWeaponType(dehacked, composer);
        ApplyPostWeaponAmmo(dehacked);
        ApplyAmmoWeaponProperties(dehacked, composer);

        ApplyBexText(dehacked, definitionEntries.Language);
        ApplyBexPars(dehacked, definitionEntries.MapInfoDefinition);

        foreach (var definition in composer.GetEntityDefinitions())
            DefinitionStateApplier.SetDefinitionStateIndices(definitionEntries.EntityFrameTable, definition);

        RemoveLabels.Clear();
    }

    private void ApplyPostWeaponAmmo(DehackedDefinition dehacked)
    {
        foreach (var item in m_applyWeaponAmmo)
            SetWeaponAmmo(dehacked, item.Definition, [], item.AmmoType, warn: true);
    }

    private void ApplyPickupWeaponType(DehackedDefinition dehacked, EntityDefinitionComposer composer)
    {
        foreach (var thing in m_applyPickupWeapon)
        {
            var definition = GetEntityDefinition(dehacked, thing, composer);
            if (definition == null || !thing.PickupWeaponType.HasValue)
                continue;

            SetWeaponType(thing, dehacked, composer, definition, thing.PickupWeaponType.Value);
        }
    }

    private void ApplyPickupAmmoType(DehackedDefinition dehacked, EntityDefinitionComposer composer, EntityFrameTable table)
    {
        foreach (var thing in m_applyPickupAmmo)
        {
            if (thing.PickupAmmoType.HasValue && thing.PickupAmmoCategory.HasValue)
            {
                var definition = GetEntityDefinition(dehacked, thing, composer);
                if (definition == null)
                    continue;

                ApplyPickupAmmoType(thing, dehacked, composer, table, definition, thing.PickupAmmoType.Value, thing.PickupAmmoCategory.Value);
            }
        }
    }

    private void ApplySounds(DehackedDefinition dehacked, SoundInfoDefinition soundInfoDef)
    {
        foreach (DehackedSound dehSound in dehacked.Sounds)
        {
            string sound = GetSound(dehSound.Number);
            if (string.IsNullOrEmpty(sound))
                continue;

            if (!soundInfoDef.GetSound(sound, out SoundInfo? soundInfo))
                continue;

            // Not doing anything with this yet...
        }
    }

    public static void ApplyVanillaIndex(DehackedDefinition dehacked, EntityFrameTable table)
    {
        for (int i = 0; i < (int)ThingState.Count; i++)
        {
            if (!GetVanillaFrameIndex(dehacked, table, i, out int frameIndex))
            {
                Warning($"Failed to find vanilla index for: {i}");
                continue;
            }

            table.Frames[frameIndex].VanillaIndex = i;
            table.VanillaFrameMap[i] = table.Frames[frameIndex];
        }
    }

    private void ApplyWeapons(DehackedDefinition dehacked, EntityFrameTable entityFrameTable, EntityDefinitionComposer composer, GameInfoDef gameDef)
    {
        if (dehacked.Weapons.Count == 0)
            return;

        var initialRaise = new List<InitialRaise>();
        var properties = GetWeaponProperties(composer);

        var setWeaponSlot = false;
        var setInitialRaised = false;
        foreach (var weapon in dehacked.Weapons)
        {
            var weaponDef = GetOrCreateWeaponDefinition(weapon, composer);

            if (dehacked.WeaponDefinitionLookup.ContainsKey(weaponDef.DehackedId))
                CheckNewWeaponFrames(weapon);

            // Deselect and select are backwards in dehacked...
            if (weapon.DeselectFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, weaponDef, weapon.DeselectFrame.Value, Constants.FrameStates.Select);
            if (weapon.SelectFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, weaponDef, weapon.SelectFrame.Value, Constants.FrameStates.Deselect);
            if (weapon.BobbingFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, weaponDef, weapon.BobbingFrame.Value, Constants.FrameStates.Ready);
            if (weapon.ShootingFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, weaponDef, weapon.ShootingFrame.Value, Constants.FrameStates.Fire);
            if (weapon.FiringFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, weaponDef, weapon.FiringFrame.Value, Constants.FrameStates.Flash);
            if (weapon.AmmoType.HasValue)
            {
                // This needs to also be applied later when all potential new ammo definitions are setup so don't warn here
                SetWeaponAmmo(dehacked, weaponDef, properties, weapon.AmmoType.Value, warn: false);
                m_applyWeaponAmmo.Add(new WeaponAmmo(weaponDef, weapon.AmmoType.Value));
            }
            if (weapon.AmmoPerShot.HasValue)
            {
                weaponDef.Properties.Weapons.AmmoUse = weapon.AmmoPerShot.Value;
                weaponDef.Properties.Weapons.AmmoUseSet = true;

            }
            if (weapon.Mbf21Bits.HasValue)
                ApplyWeaponMbf21Bits(weaponDef, weapon.Mbf21Bits.Value);

            if (weapon.InitialOwned.HasValue)
            {
                // This also needs to explicitly set the first weapon since Helion by default does this by priority.
                setInitialRaised = true;
                SetInitialOwned(weaponDef, weapon.InitialOwned.Value);
            }

            if (weapon.InitialRaised.HasValue)
            {
                setInitialRaised = true;
                initialRaise.Add(new(weaponDef, weapon.InitialRaised.Value));
            }

            if (weapon.Slot.HasValue)
            {
                SetWeaponSlot(gameDef, weaponDef, weapon.Slot.Value);
                setWeaponSlot = true;
            }

            if (weapon.AllowSwitchWithOwnedWeapon.HasValue)
                weaponDef.Properties.Weapons.AllowSwitchWithOwnedWeapon = GetWeaponByIdDefinition(composer, weapon.AllowSwitchWithOwnedWeapon.Value);
            if (weapon.NoSwitchWithOwnedWeapon.HasValue)
                weaponDef.Properties.Weapons.NoSwitchWithOwnedWeapon = GetWeaponByIdDefinition(composer, weapon.NoSwitchWithOwnedWeapon.Value);
            if (weapon.AllowSwitchWithOwnedItem.HasValue && TryGetId24PickupType(composer, weapon.AllowSwitchWithOwnedItem.Value, out var allowSwitchItemDef))
                weaponDef.Properties.Weapons.AllowSwitchWithOwnedItem = allowSwitchItemDef;
            if (weapon.NoSwitchWithOwnedItem.HasValue && TryGetId24PickupType(composer, weapon.NoSwitchWithOwnedItem.Value, out var noSwitchItemDef))
                weaponDef.Properties.Weapons.NoSwitchWithOwnedItem = noSwitchItemDef;
        }

        if (setWeaponSlot)
            RemapWeaponSlotPriorities(dehacked, composer, gameDef);

        if (setInitialRaised)
        {
            // Adding a new weapon will change which one helion selects by default.
            // This needs to be forced since if the shotgun is added but initial raise is set to pistol Helion would select the shotgun.
            var pistol = composer.GetByName("Pistol");
            if (pistol != null)
                SetInitialRaise(pistol, true);

            foreach (var item in initialRaise)
                SetInitialRaise(item.Definition, item.Raise);

            if (m_playerDefinition != null && m_playerDefinition.Properties.Player.StartItem.Count(x => x.ForceInitialWeaponRaise) > 1)
                Log.Error("More than one initial raise weapon set");
        }
    }

    private static void CheckNewWeaponFrames(DehackedWeapon weapon)
    {
        if (!weapon.DeselectFrame.HasValue)
            Warning(GetMissingWeaponFrameWarning(weapon, "deselect"));
        if (!weapon.SelectFrame.HasValue)
            Warning(GetMissingWeaponFrameWarning(weapon, "select"));
        if (!weapon.BobbingFrame.HasValue)
            Warning(GetMissingWeaponFrameWarning(weapon, "bobbing"));
        if (!weapon.ShootingFrame.HasValue)
            Warning(GetMissingWeaponFrameWarning(weapon, "shooting"));
        if (!weapon.FiringFrame.HasValue)
            Warning(GetMissingWeaponFrameWarning(weapon, "firing"));
    }

    static string GetMissingWeaponFrameWarning(DehackedWeapon weapon, string frame)
    {
        return $"Weapon {weapon.WeaponNumber} missing {frame}";
    }

    private List<WeaponProperty> GetWeaponProperties(EntityDefinitionComposer composer)
    {
        var properties = new List<WeaponProperty>();
        for (int i = 0; i < 8; i++)
        {
            var weaponDef = GetWeaponDefinition(i, composer);
            if (weaponDef == null)
                continue;
            properties.Add(weaponDef.Properties.Weapons);
        }

        return properties;
    }

    private EntityDefinition CreateNewWeapon(DehackedWeapon dehackedWeapon, EntityDefinitionComposer composer)
    {
        if (m_dehacked.WeaponDefinitionLookup.TryGetValue(dehackedWeapon.WeaponNumber, out var weapon))
            return weapon;

        var name = GetDehackedName(dehackedWeapon.WeaponNumber, "weapon");
        weapon = new EntityDefinition(composer.GetNextId(), name, null, [Inventory.WeaponClassName])
        {
            DehackedName = $"Weapon ({dehackedWeapon.WeaponNumber})",
            DehackedId = dehackedWeapon.WeaponNumber
        };

        composer.Add(weapon);
        m_dehacked.WeaponDefinitionLookup[dehackedWeapon.WeaponNumber] = weapon;
        return weapon;
    }

    private static EntityDefinition? GetWeaponByIdDefinition(EntityDefinitionComposer composer, int id)
    {
        if (!Constants.Id24WeaponsById.TryGetValue(id, out var name))
            return null;

        return composer.GetByName(name);
    }

    private void RemapWeaponSlotPriorities(DehackedDefinition dehacked, EntityDefinitionComposer composer, GameInfoDef gameDef)
    {
        foreach (var weaponName in Constants.Id24WeaponsById.Values)
        {
            var weaponDef = composer.GetByName(weaponName);
            if (weaponDef == null)
                continue;

            if (weaponName.Equals("Fist", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            if (weaponName.Equals("Chainsaw", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 1;
            else if (weaponName.Equals("Pistol", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            else if (weaponName.Equals("Shotgun", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            else if (weaponName.Equals("SuperShotgun", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 1;
            else if (weaponName.Equals("Chaingun", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            else if (weaponName.Equals("RocketLauncher", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            else if (weaponName.Equals("PlasmaRifle", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            else if (weaponName.Equals("BFG9000", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            else if (weaponName.Equals("ID24Incinerator", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
            else if (weaponName.Equals("ID24CalamityBlade", StringComparison.OrdinalIgnoreCase))
                weaponDef.Properties.Weapons.SlotPriority = 0;
        }

        foreach (var weapon in dehacked.Weapons)
        {
            if (!weapon.SlotPriority.HasValue)
                continue;

            var weaponDef = GetWeaponDefinition(weapon.WeaponNumber, composer);
            if (weaponDef == null)
                continue;

            weaponDef.Properties.Weapons.SlotPriority = weapon.SlotPriority.Value;
        }

        foreach (var weaponSlot in gameDef.WeaponSlots)
        {
            if (weaponSlot.Value.Count == 0)
                continue;

            var weaponDefs = weaponSlot.Value.Select(x => composer.GetByName(x.AsSpan())).Where(x => x != null).OrderBy(x => x!.Properties.Weapons.SlotPriority).ToArray();
            for (int i = 0; i < weaponDefs.Length; i++)
            {
                var weaponDef = weaponDefs[i];
                if (weaponDef == null)
                {
                    weaponSlot.Value[i] = string.Empty;
                    continue;
                }
                weaponSlot.Value[i] = weaponDef.Name;
                weaponDef.Properties.Weapons.SelectionOrder = weaponSlot.Key * 1000 + i;
            }
        }
    }

    private static void SetWeaponSlot(GameInfoDef gameDef, EntityDefinition weaponDef, int slot)
    {
        foreach (var weaponSlot in gameDef.WeaponSlots)
        {
            int index = weaponSlot.Value.FindIndex(x => x.Equals(weaponDef.Name, StringComparison.OrdinalIgnoreCase));
            if (index == -1)
                continue;

            weaponSlot.Value.RemoveAt(index);
        }

        if (!gameDef.WeaponSlots.TryGetValue(slot, out var weapons))
        {
            weapons = [];
            gameDef.WeaponSlots[slot] = weapons;
        }

        weapons.Add(weaponDef.Name);
    }

    private void SetInitialRaise(EntityDefinition weaponDef, bool set)
    {
        if (m_playerDefinition == null)
            return;

        var item = m_playerDefinition.Properties.Player.StartItem.FirstOrDefault(x => x.Name.EqualsIgnoreCase(weaponDef.Name));
        item?.ForceInitialWeaponRaise = set;
    }

    private void SetInitialOwned(EntityDefinition weaponDef, bool owned)
    {
        if (m_playerDefinition == null)
            return;

        var startItems = m_playerDefinition.Properties.Player.StartItem;
        var itemIndex = startItems.FindIndex(x => x.Name.EqualsIgnoreCase(weaponDef.Name));

        if (owned)
        {
            if (itemIndex != -1)
                return;
            startItems.Add(new(weaponDef.Name, 1));
        }
        else
        {
            if (itemIndex == -1)
                return;
            startItems.RemoveAt(itemIndex);
        }
    }

    private static void ApplyWeaponMbf21Bits(EntityDefinition weaponDef, uint value)
    {
        Mbf21WeaponFlags flags = (Mbf21WeaponFlags)value;
        if ((flags & Mbf21WeaponFlags.NOTHRUST) != 0)
        {
            weaponDef.Properties.Weapons.DefaultKickBack = false;
            weaponDef.Properties.Weapons.KickBack = 0;
        }

        weaponDef.Properties.Weapons.NoAlert = (flags & Mbf21WeaponFlags.SILENT) != 0;
        weaponDef.Properties.Weapons.NoAutoFire = (flags & Mbf21WeaponFlags.NOAUTOFIRE) != 0;
        weaponDef.Properties.Weapons.Melee = (flags & Mbf21WeaponFlags.FLEEMELEE) != 0;
        weaponDef.Properties.Weapons.Wimpy = (flags & Mbf21WeaponFlags.AUTOSWITCHFROM) != 0;
        weaponDef.Properties.Weapons.NoAutoSwitchTo = (flags & Mbf21WeaponFlags.NOAUTOSWITCHTO) != 0;
    }

    private static void SetWeaponAmmo(DehackedDefinition dehacked, EntityDefinition weaponDef, List<WeaponProperty> properties, int ammoType, bool warn)
    {
        switch (ammoType)
        {
            case 0:
                weaponDef.Properties.Weapons.AmmoType = "Clip";
                break;
            case 1:
                weaponDef.Properties.Weapons.AmmoType = "Shell";
                break;
            case 2:
                weaponDef.Properties.Weapons.AmmoType = "Cell";
                break;
            case 3:
                weaponDef.Properties.Weapons.AmmoType = "RocketAmmo";
                break;
            case NoAmmoIndex:
            case NoAmmoIndexLegacy:
                weaponDef.Properties.Weapons.AmmoType = string.Empty;
                break;
            default:
                if (dehacked.AmmoDefinitionLookup.TryGetValue(new AmmoKey(ammoType, false), out var ammoDef))
                {
                    weaponDef.Properties.Weapons.AmmoType = ammoDef.Name;
                    weaponDef.Properties.Weapons.AmmoTypeDef = ammoDef;
                }
                else if (warn)
                {
                    Warning($"Invalid ammo type {ammoType}");
                }
                break;
        }

        // Need to carry over ammo use and give when changing weapon ammo types
        foreach (var property in properties)
        {
            if (property.AmmoType != weaponDef.Properties.Weapons.AmmoType)
                continue;
            weaponDef.Properties.Weapons.AmmoUse = property.AmmoUse;
            weaponDef.Properties.Weapons.AmmoGive = property.AmmoGive;
        }
    }

    private EntityDefinition GetOrCreateWeaponDefinition(DehackedWeapon weapon, EntityDefinitionComposer composer)
    {
        return GetWeaponDefinition(weapon.WeaponNumber, composer, warn: false) ?? CreateNewWeapon(weapon, composer);
    }

    private EntityDefinition? GetWeaponDefinition(int weaponNumber, EntityDefinitionComposer composer, bool warn = true)
    {
        switch (weaponNumber)
        {
            case 0:
                return composer.GetByName("Fist");
            case 1:
                return composer.GetByName("Pistol");
            case 2:
                return composer.GetByName("Shotgun");
            case 3:
                return composer.GetByName("Chaingun");
            case 4:
                return composer.GetByName("RocketLauncher");
            case 5:
                return composer.GetByName("PlasmaRifle");
            case 6:
                return composer.GetByName("BFG9000");
            case 7:
                return composer.GetByName("Chainsaw");
            case 8:
                return composer.GetByName("SuperShotgun");
        }

        if (m_dehacked.WeaponDefinitionLookup.TryGetValue(weaponNumber, out var weapon))
            return weapon;

        if (warn)
            Warning($"Invalid weapon {weaponNumber}");

        return null;
    }

    private void ApplyPointers(DehackedDefinition dehacked, EntityFrameTable entityFrameTable)
    {
        foreach (var pointer in dehacked.Pointers)
        {
            if (!LookupFrameIndex(entityFrameTable, pointer.Frame, out int frameIndex))
            {
                Warning($"Invalid pointer frame {pointer.Frame}");
                continue;
            }

            var entityFrame = entityFrameTable.Frames[frameIndex];
            if (pointer.CodePointerMnemonic != null)
            {
                if (pointer.CodePointerMnemonic.Equals("NULL", StringComparison.OrdinalIgnoreCase))
                {
                    entityFrame.ActionFunction = null;
                }
                else
                {
                    string functionName = "A_" + pointer.CodePointerMnemonic;
                    var function = EntityActionFunctions.Find(functionName);
                    if (function != null)
                        entityFrame.ActionFunction = function;
                    else
                        Warning($"Invalid pointer mnemonic {pointer.CodePointerMnemonic}");
                }
                continue;
            }

            ThingState fromState = (ThingState)pointer.CodePointerFrame;
            if (fromState == ThingState.NULL)
            {
                entityFrame.ActionFunction = null;
                continue;
            }

            if (dehacked.ActionFunctionLookup.TryGetValue(fromState, out string? findFunction))
                entityFrame.ActionFunction = EntityActionFunctions.Find(findFunction);
            else
                Warning($"Invalid pointer frame {pointer.CodePointerFrame}");
        }
    }

    private void ApplyFrames(DehackedDefinition dehacked, EntityFrameTable entityFrameTable)
    {
        foreach (var frame in dehacked.Frames)
        {
            if (!LookupFrameIndex(entityFrameTable, frame.Frame, out int frameIndex))
            {
                Warning($"Invalid frame {frame.Frame}");
                continue;
            }

            var entityFrame = entityFrameTable.Frames[frameIndex];

            if (frame.SpriteNumber.HasValue && frame.SpriteNumber >= 0)
                SetSprite(entityFrame, dehacked, frame.SpriteNumber.Value);
            if (frame.Duration.HasValue)
                entityFrame.Ticks = frame.Duration.Value;

            if (frame.SpriteSubNumber.HasValue)
            {
                entityFrame.Frame = frame.SpriteSubNumber.Value & FrameMask;
                entityFrame.Properties.Bright = (frame.SpriteSubNumber.Value & FullBright) > 0;
            }

            if (frame.NextFrame.HasValue)
            {
                if (LookupFrameIndex(entityFrameTable, frame.NextFrame.Value, out int nextFrameIndex))
                {
                    entityFrame.NextFrameIndex = nextFrameIndex;
                    entityFrame.BranchType = ActorStateBranch.None;
                }
                else
                {
                    Warning($"Invalid next frame {frame.NextFrame.Value}");
                }
            }

            if (entityFrame.ActionFunction != null && DefaultFrameArgs.TryGetValue(entityFrame.ActionFunction, out DefaultArgs defaultArgs))
                ApplyDefaultArgs(frame, defaultArgs);

            entityFrame.DehackedMisc1 = frame.Unknown1;
            entityFrame.DehackedMisc2 = frame.Unknown2;
            entityFrame.DehackedArgs1 = frame.Args1 ?? 0;
            entityFrame.DehackedArgs2 = frame.Args2 ?? 0;
            entityFrame.DehackedArgs3 = frame.Args3 ?? 0;
            entityFrame.DehackedArgs4 = frame.Args4 ?? 0;
            entityFrame.DehackedArgs5 = frame.Args5 ?? 0;
            entityFrame.DehackedArgs6 = frame.Args6 ?? 0;
            entityFrame.DehackedArgs7 = frame.Args7 ?? 0;
            entityFrame.DehackedArgs8 = frame.Args8 ?? 0;

            if (frame.Mbf21Bits.HasValue)
                ApplyFrameMbf21Bits(entityFrame, frame.Mbf21Bits.Value);
        }
    }

    private static void ApplyDefaultArgs(DehackedFrame frame, in DefaultArgs defaultArgs)
    {
        if (!frame.Args1.HasValue)
            frame.Args1 = defaultArgs.Args1;
        if (!frame.Args2.HasValue)
            frame.Args2 = defaultArgs.Args2;
        if (!frame.Args3.HasValue)
            frame.Args3 = defaultArgs.Args3;
        if (!frame.Args4.HasValue)
            frame.Args4 = defaultArgs.Args4;
        if (!frame.Args5.HasValue)
            frame.Args5 = defaultArgs.Args5;
        if (!frame.Args6.HasValue)
            frame.Args6 = defaultArgs.Args6;
        if (!frame.Args7.HasValue)
            frame.Args7 = defaultArgs.Args7;
        if (!frame.Args8.HasValue)
            frame.Args8 = defaultArgs.Args8;
    }

    private static void ApplyFrameMbf21Bits(EntityFrame entityFrame, uint value)
    {
        Mbf21FrameFlags flags = (Mbf21FrameFlags)value;
        entityFrame.Properties.Fast = (flags & Mbf21FrameFlags.SKILL5FAST) != 0;
    }

    private void SetSprite(EntityFrame entityFrame, DehackedDefinition dehacked, int spriteNumber)
    {
        if (spriteNumber < dehacked.Sprites.Length)
            entityFrame.SetSprite(dehacked.Sprites[spriteNumber]);
        else if (m_newSpriteLookup.TryGetValue(spriteNumber, out string? sprite))
            entityFrame.SetSprite(sprite);
        else
            Warning($"Invalid sprite number {spriteNumber}");
    }

    private bool LookupFrameIndex(EntityFrameTable entityFrameTable, int frame, out int frameIndex)
    {
        if (entityFrameTable.VanillaFrameMap.TryGetValue(frame, out EntityFrame? entityFrame))
        {
            frameIndex = entityFrame.MasterFrameIndex;
            return true;
        }

        if (m_newEntityFrameLookup.TryGetValue(frame, out entityFrame))
        {
            frameIndex = entityFrame.MasterFrameIndex;
            return true;
        }

        // Null frame that loops to itself
        frameIndex = entityFrameTable.Frames.Count;

        EntityFrame newFrame = new(entityFrameTable, Constants.InvisibleSprite, 0, -1,
            EntityFrameProperties.Default, null, Constants.NullFrameIndex, string.Empty);
        m_newEntityFrameLookup[frame] = newFrame;
        newFrame.VanillaIndex = frame;
        newFrame.NextFrameIndex = frameIndex;

        entityFrameTable.AddFrame(newFrame);
        return true;
    }

    private static bool GetVanillaFrameIndex(DehackedDefinition dehacked, EntityFrameTable entityFrameTable, int frame, out int frameIndex)
    {
        frameIndex = -1;
        if (frame < 0 || frame >= dehacked.ThingStateLookups.Length)
            return false;

        var lookup = dehacked.ThingStateLookups[frame];
        int baseFrame = -1;

        for (int i = 0; i < entityFrameTable.Frames.Count; i++)
        {
            var frameItem = entityFrameTable.Frames[i];
            if (lookup.Frame != null && lookup.Frame != frameItem.Frame)
                continue;

            if (lookup.ActorName != null && !lookup.ActorName.Equals(frameItem.VanillaActorName, StringComparison.Ordinal))
                continue;

            if (frameItem.OriginalSprite.Equals(lookup.Sprite, StringComparison.OrdinalIgnoreCase))
            {
                baseFrame = i;
                break;
            }
        }

        if (baseFrame == -1)
            return false;

        frameIndex = baseFrame + lookup.Offset;
        return true;
    }

    private void ApplyThings(DehackedDefinition dehacked, EntityFrameTable entityFrameTable, EntityDefinitionComposer composer)
    {
        // Create new thing lookup first. Required for finding DroppedItem
        CreateNewThingLookup(dehacked, composer);

        foreach (var thing in dehacked.Things)
        {
            var definition = GetEntityDefinition(dehacked, thing, composer);
            if (definition == null)
            {
                Warning($"Invalid thing {thing.Number}");
                continue;
            }

            var properties = definition.Properties;
            if (thing.Bits.HasValue)
            {
                ClearEntityFlags(ref definition.Flags);
                SetEntityFlags(properties, null, ref definition.Flags, thing.Bits.Value, false);
            }
            if (thing.Mbf21Bits.HasValue)
            {
                ClearEntityFlagsMbf21(ref definition.Flags);
                SetEntityFlagsMbf21(properties, null, ref definition.Flags, thing.Mbf21Bits.Value, false);
            }
            if (thing.Id24Bits.HasValue)
            {
                ClearEntityFlagsId24(ref definition.Flags);
                SetEntityFlagsId24(ref definition.Flags, thing.Id24Bits.Value, false);
            }

            if (thing.ID.HasValue)
                composer.ChangeEntityEditorID(definition, thing.ID.Value);
            if (thing.Hitpoints.HasValue)
                properties.Health = thing.Hitpoints.Value;
            if (thing.ReactionTime.HasValue)
                properties.ReactionTime = thing.ReactionTime.Value;
            if (thing.PainChance.HasValue)
                properties.PainChance = thing.PainChance.Value;
            if (thing.Speed.HasValue)
            {
                properties.MonsterMovementSpeed = thing.Speed.Value;
                properties.MissileMovementSpeed = GetDouble(thing.Speed.Value);
            }
            if (thing.Width.HasValue)
                properties.Radius = GetDouble(thing.Width.Value);
            if (thing.Height.HasValue)
            {
                var height = GetDouble(thing.Height.Value);
                properties.Height = height;
                properties.ProjectilePassHeight = height;
            }
            if (thing.Mass.HasValue)
                properties.Mass = thing.Mass.Value;
            if (thing.MisileDamage.HasValue)
                properties.Damage.Value = thing.MisileDamage.Value;
            if (thing.MeleeRange.HasValue)
                properties.MeleeRange = GetDouble(thing.MeleeRange.Value);
            if (thing.FastSpeed.HasValue)
                properties.FastSpeed = thing.FastSpeed.Value;
            if (thing.GibHealth.HasValue)
                properties.GibHealth = thing.GibHealth.Value;

            if (thing.AlertSound.HasValue)
                properties.SeeSound = GetSound(thing.AlertSound.Value);
            if (thing.AttackSound.HasValue)
                properties.AttackSound = GetSound(thing.AttackSound.Value);
            if (thing.PainSound.HasValue)
                properties.PainSound = GetSound(thing.PainSound.Value);
            if (thing.DeathSound.HasValue)
                properties.DeathSound = GetSound(thing.DeathSound.Value);
            if (thing.ActionSound.HasValue)
                properties.ActiveSound = GetSound(thing.ActionSound.Value);
            if (thing.RipSound.HasValue)
                properties.RipSound = GetSound(thing.RipSound.Value);

            if (thing.CloseAttackFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.CloseAttackFrame.Value, Constants.FrameStates.Melee);
            if (thing.FarAttackFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.FarAttackFrame.Value, Constants.FrameStates.Missile);
            if (thing.DeathFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.DeathFrame.Value, Constants.FrameStates.Death);
            if (thing.ExplodingFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.ExplodingFrame.Value, Constants.FrameStates.XDeath);
            if (thing.InitFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.InitFrame.Value, Constants.FrameStates.Spawn);
            if (thing.InjuryFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.InjuryFrame.Value, Constants.FrameStates.Pain);
            if (thing.FirstMovingFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.FirstMovingFrame.Value, Constants.FrameStates.See);
            if (thing.RespawnFrame.HasValue)
                ApplyThingFrame(dehacked, entityFrameTable, definition, thing.RespawnFrame.Value, Constants.FrameStates.Raise);
            if (thing.DroppedItem.HasValue)
                SetDroppedItem(thing.DroppedItem.Value, dehacked, definition);

            if (IsGroupValid(properties.InfightingGroup))
                properties.InfightingGroup = thing.InfightingGroup;
            if (IsGroupValid(properties.ProjectileGroup))
                properties.ProjectileGroup = thing.ProjectileGroup;
            if (IsGroupValid(properties.SplashGroup))
                properties.SplashGroup = thing.SplashGroup;

            properties.RespawnTicks = thing.MinRespawnTicks;
            if (thing.RespawnDice.HasValue)
                properties.RespawnDice = thing.RespawnDice.Value;
            if (thing.PickupBonusCount.HasValue)
                properties.Inventory.PickupBonusCount = thing.PickupBonusCount.Value;
            if (thing.PickupItemType.HasValue)
                SetPickupItemType(thing, dehacked, composer, definition, (int)thing.PickupItemType.Value);
            if (thing.PickupWeaponType.HasValue)
                m_applyPickupWeapon.Add(thing);
            if (thing.PickupSound.HasValue)
                properties.Inventory.PickupSound = GetSound(thing.PickupSound.Value);
            if (!string.IsNullOrEmpty(thing.PickupMessage))
                properties.Inventory.PickupMessage = GetDehackedMessageLookup(thing.PickupMessage, true);
            if (thing.PickupAmmoType.HasValue || thing.PickupAmmoCategory.HasValue)
                m_applyPickupAmmo.Add(thing);
            if (thing.SelfDamageFactor.HasValue)
                properties.SelfDamageFactor = thing.SelfDamageFactor.Value;
            if (thing.BloodColor.HasValue)
                properties.BloodPaletteColor = (PaletteColor)thing.BloodColor.Value;

            // id24 pickup types override dehacked vanilla sprite lookup
            definition.IgnoreVanillaSpriteLookup = thing.PickupItemType.HasValue || thing.PickupWeaponType.HasValue || thing.PickupAmmoType.HasValue;

            properties.TranslationEntry = thing.TranslationLump;
        }
    }

    private void CreateNewThingLookup(DehackedDefinition dehacked, EntityDefinitionComposer composer)
    {
        foreach (var thing in dehacked.Things)
            GetEntityDefinition(dehacked, thing, composer);
    }

    private void ApplyPickupAmmoType(DehackedThing thing, DehackedDefinition dehacked, EntityDefinitionComposer composer, EntityFrameTable table, EntityDefinition definition,
        int type, Id24AmmoCategory category)
    {
        Id24AmmoCategory categoryFlags = (Id24AmmoCategory)((int)category & 0xC);
        category = (Id24AmmoCategory)((int)category & ~(int)categoryFlags);

        if ((int)categoryFlags == -1)
        {
            definition.Properties.Inventory.NoItem = true;
            return;
        }

        var isBox = category != Id24AmmoCategory.Default;
        var isNewAmmo = dehacked.AmmoDefinitionLookup.TryGetValue(new AmmoKey(type, isBox), out var ammoDef);
        if (!isNewAmmo)
        {
            var ammoLookup = isBox ? dehacked.AmmoDoubleNames : dehacked.AmmoNames;
            if (type < 0 || type >= ammoLookup.Length)
            {
                Warning($"Invalid pickup ammo type {type} for {thing.Number} {thing.Name}");
                return;
            }

            ammoDef = composer.GetByName(ammoLookup[type]);
        }

        if (ammoDef == null)
        {
            Warning($"Failed to find definition for ammo type {type} for {thing.Number} {thing.Name}");
            return;
        }

        // Use the sprite from the normal non-box pickup as the potential HUD icon
        if (isNewAmmo && !isBox && ammoDef.Properties.Inventory.Icon.Length == 0 &&
            definition.States.Labels.TryGetValue(Constants.FrameStates.Spawn, out int frame) && frame < table.Frames.Count)
        {
            ammoDef.Properties.Inventory.Icon = table.Frames[frame].Sprite + "A0";
        }

        EntityDefinition newAmmo;
        if (isNewAmmo)
        {
            newAmmo = ammoDef;
        }
        else
        {
            newAmmo = new EntityDefinition(composer.GetNextId(), $"*deh/{thing.Number}/AmmoPickup{m_ammoDefIndex++}", null, ammoDef.ParentClassNames);
            newAmmo.Properties.Inventory.Amount = ammoDef.Properties.Inventory.Amount;
            newAmmo.Properties.Inventory.MaxAmount = ammoDef.Properties.Inventory.MaxAmount;
            newAmmo.Properties.Ammo = ammoDef.Properties.Ammo;
        }

        definition.Properties.AddTranslatedPickup(newAmmo);

        if (category == Id24AmmoCategory.Weapon)
        {
            var weaponDef = composer.GetByName(dehacked.AmmoToWeaponNames[type][0]);
            if (weaponDef == null)
                return;

            newAmmo.Properties.Inventory.Amount = weaponDef.Properties.Weapons.AmmoGive;
        }
        else if (category == Id24AmmoCategory.Backpack)
        {
            newAmmo.Properties.Inventory.Amount = ammoDef.Properties.Ammo.BackpackAmount;
        }

        switch (categoryFlags)
        {
            case Id24AmmoCategory.Default:
                newAmmo.Properties.Inventory.AmountModifier = AmountModifier.Default;
                break;
            case Id24AmmoCategory.Dropped:
                newAmmo.Properties.Inventory.AmountModifier = AmountModifier.Dropped;
                break;
            case Id24AmmoCategory.Deathmatch:
                newAmmo.Properties.Inventory.AmountModifier = AmountModifier.Deathmatch;
                break;
            default:
                newAmmo.Properties.Inventory.NoItem = true;
                break;
        }
    }

    private static void SetPickupItemType(DehackedThing thing, DehackedDefinition dehacked, EntityDefinitionComposer composer, EntityDefinition definition, int pickupItemType)
    {
        if (pickupItemType == (int)Id24PickupType.NoItem)
        {
            definition.Properties.Inventory.NoItem = true;
            return;
        }

        if (pickupItemType == (int)Id24PickupType.MessageOnly)
        {
            definition.Properties.Inventory.MessageOnly = true;
            return;
        }

        if (!TryGetId24PickupType(composer, pickupItemType, out var itemDef))
        {
            Log.Warn("Invalid item pickup type {type} for {number} {name}", pickupItemType, thing.Number, thing.Name);
            return;
        }

        definition.Properties.AddTranslatedPickup(itemDef);

        if (itemDef.States.Labels.TryGetValue(Constants.FrameStates.Pickup, out int frame))
            definition.States.Labels[Constants.FrameStates.Pickup] = frame;
    }

    private static void SetWeaponType(DehackedThing thing, DehackedDefinition dehacked, EntityDefinitionComposer composer, EntityDefinition definition, int weaponType)
    {
        if (dehacked.WeaponDefinitionLookup.TryGetValue(weaponType, out var newWeaponDef))
        {
            definition.Properties.AddTranslatedPickup(newWeaponDef);
            return;
        }

        if (!Constants.Id24WeaponsById.TryGetValue(weaponType, out var weaponName))
        {
            Log.Warn("Invalid weapon pickup type {type} for {number} {name}", weaponType, thing.Number, thing.Name);
            return;
        }

        var weaponDef = composer.GetByName(weaponName);
        if (weaponDef == null)
            return;

        definition.Properties.AddTranslatedPickup(weaponDef);
    }

    private static void SetDroppedItem(int thingNumber, DehackedDefinition dehacked, EntityDefinition definition)
    {
        if (dehacked.GetEntityDefinition(thingNumber, out var def))
            definition.Properties.DropItem = new(def.Name);
    }

    // DSDA Doom doesn't count zero
    private static bool IsGroupValid(int? value) =>
         value == null || value.Equals(Constants.DefaultGroupNumber);

    private void ApplyThingFrame(DehackedDefinition dehacked, EntityFrameTable entityFrameTable,
        EntityDefinition definition, int frame, string actionLabel)
    {
        int frameIndex;
        bool isNull = false;
        if (frame >= (int)ThingState.Count && LookupFrameIndex(entityFrameTable, frame, out int newFrameIndex))
        {
            frameIndex = newFrameIndex;
        }
        else
        {
            if (!dehacked.FrameLookup.TryGetValue((ThingState)frame, out FrameStateLookup? frameLookup))
            {
                Warning($"Invalid thing frame {frame} for {definition.Name}");
                return;
            }

            if (!entityFrameTable.FrameSets.TryGetValue(frameLookup.Label, out FrameSet? frameSet))
            {
                Warning($"Invalid thing frame {frame} for {definition.Name}");
                return;
            }

            frameIndex = frameSet.StartFrameIndex + frameLookup.Offset;
            isNull = frameLookup.Label.Equals("Actor::null", StringComparison.OrdinalIgnoreCase);
        }

        RemoveActionLabels(definition, actionLabel);

        if (isNull && actionLabel.Equals(Constants.FrameStates.Spawn, StringComparison.OrdinalIgnoreCase))
            Log.Warn($"Dehacked removed spawn state for: {definition.Name}");

        if (!isNull)
        {
            definition.States.Labels[actionLabel] = frameIndex;
            definition.States.Labels[$"{definition.Name}::{actionLabel}"] = frameIndex;
        }
    }

    private void RemoveActionLabels(EntityDefinition definition, string actionLabel)
    {
        RemoveLabels.Clear();
        foreach (var pair in definition.States.Labels)
        {
            int index = pair.Key.IndexOf("::", StringComparison.Ordinal);
            if (index == -1 && !pair.Key.Equals(actionLabel, StringComparison.OrdinalIgnoreCase))
                continue;
            else if (index != -1 && !pair.Key[(index + 2)..].Equals(actionLabel, StringComparison.OrdinalIgnoreCase))
                continue;
            RemoveLabels.Add(pair.Key);
        }

        RemoveLabels.ForEach(x => definition.States.Labels.Remove(x));
    }

    private EntityDefinition? GetEntityDefinition(DehackedDefinition dehacked, DehackedThing thing, EntityDefinitionComposer composer)
    {
        var index = thing.Number - 1;
        if (index < 0)
            return null;

        if (index < dehacked.ActorNames.Length)
            return composer.GetByName(dehacked.ActorNames[index]);
        
        return GetNewActorDefinition(index, composer, thing);
    }

    private EntityDefinition GetNewActorDefinition(int index, EntityDefinitionComposer composer, DehackedThing thing)
    {
        if (m_dehacked.EntityDefinitionLookup.TryGetValue(index, out var existingDef))
            return existingDef;

        var newName = GetDehackedActorName(index);
        var definition = new EntityDefinition(composer.GetNextId(), newName, 0, [])
        {
            DehackedName = thing.Name,
            DehackedId = index
        };

        // This wasn't an option in the original game, needs to be applied to all potential projectile spawns.
        definition.Flags.SetRandomizeProjectile();
        definition.Properties.Height = 0;
        definition.Properties.Radius = 0;
        definition.Properties.Health = 0;
        definition.Properties.Mass = 0;
        definition.Properties.MonsterMovementSpeed = 0;
        definition.Properties.MissileMovementSpeed = 0;
        composer.Add(definition);
        m_dehacked.EntityDefinitionLookup[index] = definition;
        return definition;
    }

    public static string GetDehackedActorName(int index) =>
        GetDehackedName(index, "entity");

    public static string GetDehackedName(int index, string type) =>
        $"*deh/{type}{index}";

    private static string GetDehackedMessageLookup(string mnemonic, bool prefix)
    {
        if (prefix)
            return $"$*deh/{mnemonic}";
        else
            return $"*deh/{mnemonic}";
    }

    private static void ApplyAmmoWeaponProperties(DehackedDefinition dehacked, EntityDefinitionComposer composer)
    {
        var weaponDefs = GetAmmoWeaponDefinitions(dehacked, composer);

        foreach (var ammo in dehacked.Ammo)
        {
            if (NoAmmoIndices.Contains(ammo.AmmoNumber))
                continue;

            var weapons = new List<string>();
            var ammoWeaponDefs = new List<EntityDefinition>();
            string? ammoTypeName = null;

            if (ammo.AmmoNumber >= 0 && ammo.AmmoNumber < dehacked.AmmoNames.Length)
            {
                if (ammo.AmmoNumber < dehacked.AmmoToWeaponNames.Length)
                    weapons = [.. dehacked.AmmoToWeaponNames[ammo.AmmoNumber]];
                if (ammo.AmmoNumber < weaponDefs.Count)
                    ammoWeaponDefs = [.. weaponDefs[ammo.AmmoNumber]];
                ammoTypeName = dehacked.AmmoNames[ammo.AmmoNumber];
            }

            if (ammoTypeName == null && dehacked.AmmoDefinitionLookup.TryGetValue(new AmmoKey(ammo.AmmoNumber, false), out var ammoTypeDef))
                ammoTypeName = ammoTypeDef.Name;
            
            if (ammoTypeName == null)
                Warning($"Failed to find ammo definition for new ammo: {ammo.AmmoNumber}");

            if (ammoTypeName != null)
            {
                foreach (var item in dehacked.WeaponDefinitionLookup)
                {
                    if (item.Value.Properties.Weapons.AmmoType.EqualsIgnoreCase(ammoTypeName))
                    {
                        weapons.Add(item.Value.Name);
                        ammoWeaponDefs.Add(item.Value);
                    }
                }
            }

            foreach (var weaponName in weapons)
            {
                var weapon = composer.GetByName(weaponName);
                if (ammo.PerAmmo.HasValue && weapon != null)
                    weapon.Properties.Weapons.AmmoGive = ammo.PerAmmo.Value * 2;
            }

            if (ammo.WeaponAmmo.HasValue)
            {
                foreach (var weaponDef in ammoWeaponDefs)
                    weaponDef.Properties.Weapons.AmmoGive = ammo.WeaponAmmo.Value;
            }

            if (ammo.DroppedWeaponAmmo.HasValue)
            {
                foreach (var weaponDef in ammoWeaponDefs)
                    weaponDef.Properties.Weapons.DroppedAmmoGive = ammo.DroppedWeaponAmmo.Value;
            }

            if (ammo.DeathmatchWeaponAmmo.HasValue)
            {
                foreach (var weaponDef in ammoWeaponDefs)
                    weaponDef.Properties.Weapons.DeathmatchAmmoGive = ammo.DeathmatchWeaponAmmo.Value;
            }
        }
    }

    private static void ApplyAmmo(DehackedDefinition dehacked, EntityDefinitionComposer composer)
    {
        foreach (var ammo in dehacked.Ammo)
        {
            EntityDefinition? normalAmmo;
            EntityDefinition? boxAmmo;

            if (NoAmmoIndices.Contains(ammo.AmmoNumber))
            {
                Error($"Ammo number {ammo.AmmoNumber} is reserved for no ammo.");
                continue;
            }

            if (ammo.AmmoNumber < 0 || ammo.AmmoNumber >= dehacked.AmmoNames.Length)
            {
                CreateNewAmmoDefinitions(dehacked, composer, ammo, out normalAmmo, out boxAmmo);
            }
            else
            {
                normalAmmo = composer.GetByName(dehacked.AmmoNames[ammo.AmmoNumber]);
                boxAmmo = composer.GetByName(dehacked.AmmoDoubleNames[ammo.AmmoNumber]);
            }

            ApplyAmmo(normalAmmo, ammo, 1);
            ApplyAmmo(boxAmmo, ammo, 5);
            ApplyId24Ammo(composer, normalAmmo, boxAmmo, ammo);
        }
    }

    private static void CreateNewAmmoDefinitions(DehackedDefinition dehacked, EntityDefinitionComposer composer, DehackedAmmo ammo, out EntityDefinition normalAmmo, out EntityDefinition boxAmmo)
    {
        normalAmmo = CreateNewAmmo(dehacked, composer, ammo, [Inventory.AmmoClassName], false);
        boxAmmo = CreateNewAmmo(dehacked, composer, ammo, [Inventory.AmmoClassName], true);
        boxAmmo.BaseInventoryDefinition = normalAmmo;
        boxAmmo.BaseInventoryName = normalAmmo.Name;
    }

    private static EntityDefinition CreateNewAmmo(DehackedDefinition dehacked, EntityDefinitionComposer composer, DehackedAmmo dehackedAmmo, IList<string> parentClassNames, bool isBox)
    {
        var ammoKey = new AmmoKey(dehackedAmmo.AmmoNumber, isBox);
        if (dehacked.AmmoDefinitionLookup.TryGetValue(ammoKey, out var ammo))
            return ammo;

        var name = $"{GetDehackedName(dehackedAmmo.AmmoNumber, "ammo")}-{(isBox ? "box" : "clip")}";
        ammo = new EntityDefinition(composer.GetNextId(), name, null, parentClassNames)
        {
            DehackedName = $"Ammo ({dehackedAmmo.AmmoNumber})",
            DehackedId = dehackedAmmo.AmmoNumber,
            IsAmmo = true
        };

        composer.Add(ammo);
        dehacked.AmmoDefinitionLookup[ammoKey] = ammo;
        return ammo;
    }

    private static List<EntityDefinition[]> GetAmmoWeaponDefinitions(DehackedDefinition dehacked, EntityDefinitionComposer composer)
    {
        List<EntityDefinition[]> weaponDefs = [];
        foreach (var weaponNames in dehacked.AmmoToWeaponNames)
            weaponDefs.Add([.. weaponNames.Select(x => composer.GetByNameOrDefault(x.AsSpan()))]);
        return weaponDefs;
    }

    private static void ApplyId24Ammo(EntityDefinitionComposer composer, EntityDefinition? normalAmmo, EntityDefinition? boxAmmo, DehackedAmmo ammo)
    {
        if (normalAmmo != null)
        {
            if (ammo.InitialAmmo.HasValue)
                SetInitialAmmo(composer, normalAmmo, ammo.InitialAmmo.Value);

            if (ammo.MaxUpgradedAmmo.HasValue)
                normalAmmo.Properties.Ammo.BackpackMaxAmount = ammo.MaxUpgradedAmmo.Value;

            if (ammo.BackpackAmmo.HasValue)
                normalAmmo.Properties.Ammo.BackpackAmount = ammo.BackpackAmmo.Value;

            if (ammo.DroppedAmmo.HasValue)
                normalAmmo.Properties.Ammo.DropAmount = ammo.DroppedAmmo.Value;

            if (ammo.DroppedBackpackAmmo.HasValue)
                normalAmmo.Properties.Ammo.DropBackpackAmmo = ammo.DroppedBackpackAmmo.Value;

            if (ammo.Skill1Multiplier.HasValue && ammo.Skill1Multiplier.Value != 0)
                normalAmmo.Properties.Ammo.SetSkillMultiplier(SkillLevel.VeryEasy, ammo.Skill1Multiplier.Value);

            if (ammo.Skill2Multiplier.HasValue && ammo.Skill2Multiplier.Value != 0)
                normalAmmo.Properties.Ammo.SetSkillMultiplier(SkillLevel.Easy, ammo.Skill2Multiplier.Value);

            if (ammo.Skill3Multiplier.HasValue && ammo.Skill3Multiplier.Value != 0)
                normalAmmo.Properties.Ammo.SetSkillMultiplier(SkillLevel.Medium, ammo.Skill3Multiplier.Value);

            if (ammo.Skill4Multiplier.HasValue && ammo.Skill4Multiplier.Value != 0)
                normalAmmo.Properties.Ammo.SetSkillMultiplier(SkillLevel.Hard, ammo.Skill4Multiplier.Value);

            if (ammo.Skill5Multiplier.HasValue && ammo.Skill5Multiplier.Value != 0)
                normalAmmo.Properties.Ammo.SetSkillMultiplier(SkillLevel.Nightmare, ammo.Skill5Multiplier.Value);
        }

        if (boxAmmo != null)
        {
            if (ammo.BoxAmmo.HasValue)
                boxAmmo.Properties.Inventory.Amount = ammo.BoxAmmo.Value;

            if (ammo.DroppedBoxAmmo.HasValue)
                boxAmmo.Properties.Ammo.DropAmount = ammo.DroppedBoxAmmo.Value;
        }
    }

    private static void ApplyAmmo(EntityDefinition? definition, DehackedAmmo ammo, int multiplier)
    {
        if (definition == null)
            return;

        var inventory = definition.Properties.Inventory;
        if (ammo.PerAmmo.HasValue)
        {
            inventory.Amount = ammo.PerAmmo.Value * multiplier;
            definition.Properties.Ammo.BackpackAmount = ammo.PerAmmo.Value;
        }

        if (ammo.MaxAmmo.HasValue)
        {
            inventory.MaxAmount = ammo.MaxAmmo.Value;
            definition.Properties.Ammo.BackpackMaxAmount = ammo.MaxAmmo.Value * 2;
        }
    }

    private static void SetInitialAmmo(EntityDefinitionComposer composer, EntityDefinition definition, int startAmount)
    {
        var playerDef = composer.GetByName("DoomPlayer");
        if (playerDef == null)
            return;

        var startItems = playerDef.Properties.Player.StartItem;
        var item = startItems.FirstOrDefault(x => x.Name.Equals(definition.Name, StringComparison.OrdinalIgnoreCase));
        if (item != null)
        {
            item.Amount = startAmount;
            return;
        }

        startItems.Add(new(definition.Name, startAmount));
    }

    private static readonly List<string> IgnoreTextNames = new()
    {
        "The Ultimate DOOM Startup v%i.%i",
        "DOOM 2: Hell on Earth v%i.%i",
        "DOOM System Startup v%i.%i",
        "You cannot -file with the shareware version. Register!",
        "This is not the registered version.",
        "ATTENTION:  This version of DOOM has been modified."
    };

    private static bool ShouldIgnoreText(string text)
    {
        for (int i = 0; i < IgnoreTextNames.Count; i++)
        {
            if (text.Contains(IgnoreTextNames[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void ApplyText(DehackedDefinition dehacked, EntityFrameTable entityFrameTable, LanguageDefinition language)
    {
        foreach (var text in dehacked.Strings)
        {
            if (ShouldIgnoreText(text.OldString))
                continue;

            if (dehacked.SpriteNames.Contains(text.OldString))
            {
                UpdateSpriteText(dehacked, entityFrameTable, text);
                continue;
            }

            if (UpdateLevelString(text, language))
                continue;

            if (UpdateMusicString(text, language))
                continue;

            if (language.GetKeyByValue(text.OldString, out string? key))
                language.SetValue(key, text.NewString);
            else
                Warning($"Invalid text {text.OldString}");
        }
    }

    private static bool UpdateMusicString(DehackedString text, LanguageDefinition language)
    {
        if (!MusicLookup.TryGetValue(text.OldString, out var lookup))
            return false;

        return language.SetValue(lookup, "D_" + text.NewString);
    }

    private static bool UpdateLevelString(DehackedString text, LanguageDefinition language)
    {
        bool success = false;
        foreach (var regex in LevelRegex)
        {
            var match = regex.Match(text.OldString);
            success = success || match.Success;
            if (match.Success)
                text.OldString = text.OldString.Replace(match.Value, string.Empty);

            match = regex.Match(text.NewString);
            success = success || match.Success;
            if (match.Success)
                text.NewString = text.NewString.Replace(match.Value, string.Empty);
        }

        if (success && language.GetKeyByValue(text.OldString, out var key))
        {
            language.SetValue(key, text.NewString);
            return true;
        }

        return false;
    }

    private static void UpdateSpriteText(DehackedDefinition dehacked, EntityFrameTable entityFrameTable, DehackedString text)
    {
        if (dehacked.PickupLookup.TryGetValue(text.OldString, out string? value))
        {
            dehacked.PickupLookup.Remove(text.OldString);
            dehacked.PickupLookup[text.NewString] = value;
        }

        foreach (var frame in entityFrameTable.Frames)
        {
            if (!frame.Sprite.Equals(text.OldString, StringComparison.Ordinal))
                continue;

            frame.SetSprite(text.NewString);
        }
    }

    private static void ClearEntityFlagsMbf21(ref EntityFlags flags)
    {
        flags.ClearNoTarget();
        flags.ClearNoRadiusDmg();
        flags.ClearForceRadiusDmg();
        flags.ClearMissileMore();
        flags.ClearQuickToRetaliate();
        flags.ClearBoss();
        flags.ClearMap07Boss1();
        flags.ClearMap07Boss2();
        flags.ClearE1M8Boss();
        flags.ClearE2M8Boss();
        flags.ClearE3M8Boss();
        flags.ClearE4M6Boss();
        flags.ClearE4M8Boss();
        flags.ClearRipper();
        flags.ClearFullVolSee();
        flags.ClearFullVolDeath();
    }

    public const double LowGravity = 1 / 8.0;
    public const int ShortMissileRange = 896;
    public const int HigherMissileProb = 160;
    public const int DefaultMissileProb = 200;
    public const int LongMeleeRange = 196;

    public static void SetEntityFlagsMbf21(EntityProperties? properties, Entity? entity, ref EntityFlags flags, uint value, bool opAnd)
    {
        var thingProperties = (Mbf21ThingFlags)value;
        
        if (entity != null)
        {
            entity.Gravity = GetNewFlagValue(entity.Gravity == LowGravity, (thingProperties & Mbf21ThingFlags.LOGRAV) != 0, opAnd) ? LowGravity : 1.0; // Lower gravity (1/8)
            entity.MaxTargetRange = GetNewFlagValue(entity.MaxTargetRange == ShortMissileRange, (thingProperties & Mbf21ThingFlags.SHORTMRANGE) != 0, opAnd) ? ShortMissileRange : 0; // Short missile range (archvile)
            entity.MinMissileChance = GetNewFlagValue(entity.MinMissileChance == HigherMissileProb, (thingProperties & Mbf21ThingFlags.HIGHERMPROB) != 0, opAnd) ? HigherMissileProb : DefaultMissileProb; // Higher missile attack probability (cyberdemon)
            entity.MeleeThreshold = GetNewFlagValue(entity.MeleeThreshold == LongMeleeRange, (thingProperties & Mbf21ThingFlags.LONGMELEE) != 0, opAnd) ? LongMeleeRange : 0; // Has long melee range (revenant)
        }
        else if (properties != null)
        {
            properties.Gravity = GetNewFlagValue(properties.Gravity == LowGravity, (thingProperties & Mbf21ThingFlags.LOGRAV) != 0, opAnd) ? LowGravity : 1.0; // Lower gravity (1/8)
            properties.MaxTargetRange = GetNewFlagValue(properties.MaxTargetRange == ShortMissileRange, (thingProperties & Mbf21ThingFlags.SHORTMRANGE) != 0, opAnd) ? ShortMissileRange : 0; // Short missile range (archvile)
            properties.MinMissileChance = GetNewFlagValue(properties.MinMissileChance == HigherMissileProb, (thingProperties & Mbf21ThingFlags.HIGHERMPROB) != 0, opAnd) ? HigherMissileProb : DefaultMissileProb; // Higher missile attack probability (cyberdemon)
            properties.MeleeThreshold = GetNewFlagValue(properties.MeleeThreshold == LongMeleeRange, (thingProperties & Mbf21ThingFlags.LONGMELEE) != 0, opAnd) ? LongMeleeRange : 0; // Has long melee range (revenant)
        }

        flags.SetNoTarget(GetNewFlagValue(flags.NoTarget(), (thingProperties & Mbf21ThingFlags.DMGIGNORED) != 0, opAnd));
        flags.SetNoRadiusDmg(GetNewFlagValue(flags.NoRadiusDmg(), (thingProperties & Mbf21ThingFlags.NORADIUSDMG) != 0, opAnd));
        flags.SetForceRadiusDmg(GetNewFlagValue(flags.ForceRadiusDmg(), (thingProperties & Mbf21ThingFlags.FORCERADIUSDMG) != 0, opAnd));
        flags.SetMissileMore(GetNewFlagValue(flags.MissileMore(), (thingProperties & Mbf21ThingFlags.RANGEHALF) != 0, opAnd));
        flags.SetQuickToRetaliate(GetNewFlagValue(flags.QuickToRetaliate(), (thingProperties & Mbf21ThingFlags.NOTHRESHOLD) != 0, opAnd));
        flags.SetBoss(GetNewFlagValue(flags.Boss(), (thingProperties & Mbf21ThingFlags.BOSS) != 0, opAnd));
        flags.SetMap07Boss1(GetNewFlagValue(flags.Map07Boss1(), (thingProperties & Mbf21ThingFlags.MAP07BOSS1) != 0, opAnd));
        flags.SetMap07Boss2(GetNewFlagValue(flags.Map07Boss2(), (thingProperties & Mbf21ThingFlags.MAP07BOSS2) != 0, opAnd));
        flags.SetE1M8Boss(GetNewFlagValue(flags.E1M8Boss(), (thingProperties & Mbf21ThingFlags.E1M8BOSS) != 0, opAnd));
        flags.SetE2M8Boss(GetNewFlagValue(flags.E2M8Boss(), (thingProperties & Mbf21ThingFlags.E2M8BOSS) != 0, opAnd));
        flags.SetE3M8Boss(GetNewFlagValue(flags.E3M8Boss(), (thingProperties & Mbf21ThingFlags.E3M8BOSS) != 0, opAnd));
        flags.SetE4M6Boss(GetNewFlagValue(flags.E4M6Boss(), (thingProperties & Mbf21ThingFlags.E4M6BOSS) != 0, opAnd));
        flags.SetE4M8Boss(GetNewFlagValue(flags.E4M8Boss(), (thingProperties & Mbf21ThingFlags.E4M8BOSS) != 0, opAnd));
        flags.SetRipper(GetNewFlagValue(flags.Ripper(), (thingProperties & Mbf21ThingFlags.RIP) != 0, opAnd));
        flags.SetFullVolSee(GetNewFlagValue(flags.FullVolSee(), (thingProperties & Mbf21ThingFlags.FULLVOLSOUNDS) != 0, opAnd));
        flags.SetFullVolDeath(GetNewFlagValue(flags.FullVolDeath(), (thingProperties & Mbf21ThingFlags.FULLVOLSOUNDS) != 0, opAnd));
    }

    private static void ClearEntityFlagsId24(ref EntityFlags flags)
    {
        flags.ClearNoRespawn();
        flags.ClearSpecialStaySingle();
        flags.ClearSpecialStayCooperative();
        flags.ClearSpecialStayCooperative();
    }

    public static void SetEntityFlagsId24(ref EntityFlags flags, uint value, bool opAnd)
    {
        Id24ThingFlags thingProperties = (Id24ThingFlags)value;
        flags.SetNoRespawn(GetNewFlagValue(flags.NoRespawn(), (thingProperties & Id24ThingFlags.NORESPAWN) != 0, opAnd));
        flags.SetSpecialStaySingle(GetNewFlagValue(flags.SpecialStaySingle(), (thingProperties & Id24ThingFlags.SPECIALSTAYSSINGLE) != 0, opAnd));
        flags.SetSpecialStayCooperative(GetNewFlagValue(flags.SpecialStayCooperative(), (thingProperties & Id24ThingFlags.SPECIALSTAYSCOOP) != 0, opAnd));
        flags.SetSpecialStayDeathmatch(GetNewFlagValue(flags.SpecialStayDeathmatch(), (thingProperties & Id24ThingFlags.SPECIALSTAYSDM) != 0, opAnd));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool GetNewFlagValue(bool existingFlag, bool newFlag, bool opAnd)
    {
        if (opAnd)
            return newFlag && existingFlag;

        return newFlag || existingFlag;
    }

    private static void ClearEntityFlags(ref EntityFlags flags)
    {
        flags.ClearSpecial();
        flags.ClearSolid();
        flags.ClearShootable();
        flags.ClearNoSector();
        flags.ClearNoBlockmap();
        flags.ClearAmbush();
        flags.ClearJustHit();
        flags.ClearJustAttacked();
        flags.ClearSpawnCeiling();
        flags.ClearNoGravity();
        flags.ClearDropoff();
        flags.ClearPickup();
        flags.ClearNoClip();
        flags.ClearSlide();
        flags.ClearFloat();
        flags.ClearTeleport();
        flags.ClearMissile();
        flags.ClearDropped();
        flags.ClearShadow();
        flags.ClearNoBlood();
        flags.ClearCorpse();
        flags.ClearCountKill();
        flags.ClearCountItem();
        flags.ClearSkullfly();
        flags.ClearNotDMatch();
        flags.ClearTouchy();
        flags.ClearMbfBouncer();
        flags.ClearFriendly();
        flags.ClearInFloat();
    }

    public static void SetEntityFlags(EntityProperties? properties, Entity? entity, ref EntityFlags flags, uint value, bool opAnd)
    {
        ThingProperties thingProperties = (ThingProperties)value;
        flags.SetSpecial(GetNewFlagValue(flags.Special(), (thingProperties & ThingProperties.SPECIAL) != 0, opAnd));
        flags.SetSolid(GetNewFlagValue(flags.Solid(), (thingProperties & ThingProperties.SOLID) != 0, opAnd));
        flags.SetShootable(GetNewFlagValue(flags.Shootable(), (thingProperties & ThingProperties.SHOOTABLE) != 0, opAnd));
        flags.SetNoSector(GetNewFlagValue(flags.NoSector(), (thingProperties & ThingProperties.NOSECTOR) != 0, opAnd));
        flags.SetNoBlockmap(GetNewFlagValue(flags.NoBlockmap(), (thingProperties & ThingProperties.NOBLOCKMAP) != 0, opAnd));
        flags.SetAmbush(GetNewFlagValue(flags.Ambush(), (thingProperties & ThingProperties.AMBUSH) != 0, opAnd));
        flags.SetJustHit(GetNewFlagValue(flags.JustHit(), (thingProperties & ThingProperties.JUSTHIT) != 0, opAnd));
        flags.SetJustAttacked(GetNewFlagValue(flags.JustAttacked(), (thingProperties & ThingProperties.JUSTATTACKED) != 0, opAnd));
        flags.SetSpawnCeiling(GetNewFlagValue(flags.SpawnCeiling(), (thingProperties & ThingProperties.SPAWNCEILING) != 0, opAnd));
        flags.SetNoGravity(GetNewFlagValue(flags.NoGravity(), (thingProperties & ThingProperties.NOGRAVITY) != 0, opAnd));
        flags.SetDropoff(GetNewFlagValue(flags.Dropoff(), (thingProperties & ThingProperties.DROPOFF) != 0, opAnd));
        flags.SetPickup(GetNewFlagValue(flags.Pickup(), (thingProperties & ThingProperties.PICKUP) != 0, opAnd));
        flags.SetNoClip(GetNewFlagValue(flags.NoClip(), (thingProperties & ThingProperties.NOCLIP) != 0, opAnd));
        flags.SetSlide(GetNewFlagValue(flags.Slide(), (thingProperties & ThingProperties.SLIDE) != 0, opAnd));
        flags.SetFloat(GetNewFlagValue(flags.Float(), (thingProperties & ThingProperties.FLOAT) != 0, opAnd));
        flags.SetTeleport(GetNewFlagValue(flags.Teleport(), (thingProperties & ThingProperties.TELEPORT) != 0, opAnd));
        flags.SetMissile(GetNewFlagValue(flags.Missile(), (thingProperties & ThingProperties.MISSILE) != 0, opAnd));
        flags.SetDropped(GetNewFlagValue(flags.Dropped(), (thingProperties & ThingProperties.DROPPED) != 0, opAnd));
        flags.SetShadow(GetNewFlagValue(flags.Shadow(), (thingProperties & ThingProperties.SHADOW) != 0, opAnd));
        flags.SetNoBlood(GetNewFlagValue(flags.NoBlood(), (thingProperties & ThingProperties.NOBLOOD) != 0, opAnd));
        flags.SetCorpse(GetNewFlagValue(flags.Corpse(), (thingProperties & ThingProperties.CORPSE) != 0, opAnd));
        flags.SetCountKill(GetNewFlagValue(flags.CountKill(), (thingProperties & ThingProperties.COUNTKILL) != 0, opAnd));
        flags.SetCountItem(GetNewFlagValue(flags.CountItem(), (thingProperties & ThingProperties.COUNTITEM) != 0, opAnd));
        flags.SetSkullfly(GetNewFlagValue(flags.Skullfly(), (thingProperties & ThingProperties.SKULLFLY) != 0, opAnd));
        flags.SetNotDMatch(GetNewFlagValue(flags.NotDMatch(), (thingProperties & ThingProperties.NOTDMATCH) != 0, opAnd));
        flags.SetTouchy(GetNewFlagValue(flags.Touchy(), (thingProperties & ThingProperties.TOUCHY) != 0, opAnd));
        flags.SetMbfBouncer(GetNewFlagValue(flags.MbfBouncer(), (thingProperties & ThingProperties.BOUNCES) != 0, opAnd));
        flags.SetFriendly(GetNewFlagValue(flags.Friendly(), (thingProperties & ThingProperties.FRIEND) != 0, opAnd));
        flags.SetTranslation1(GetNewFlagValue(flags.Translation1(), (thingProperties & ThingProperties.TRANSLATION1) != 0, opAnd));
        flags.SetTranslation2(GetNewFlagValue(flags.Translation2(), (thingProperties & ThingProperties.TRANSLATION2) != 0, opAnd));
        flags.SetInFloat(GetNewFlagValue(flags.InFloat(), (thingProperties & ThingProperties.INFLOAT) != 0, opAnd));

        if (entity != null)
        {
            var newValue = GetNewFlagValue(entity.Alpha == TranslucentValue, (thingProperties & ThingProperties.TRANSLUCENT) != 0, opAnd);
            entity.Alpha = newValue ? TranslucentValue : 1;
            entity.RenderStyle = newValue ? RenderStyle.ColorAddFullBright : RenderStyle.Normal;
        }
        else if (properties != null)
        {
            var newValue = GetNewFlagValue(properties.Alpha == TranslucentValue, (thingProperties & ThingProperties.TRANSLUCENT) != 0, opAnd);
            properties.Alpha = newValue ? TranslucentValue: 1;
            properties.RenderStyle = newValue ? RenderStyle.ColorAddFullBright : RenderStyle.Normal;
        }
    }

    public static bool CheckEntityFlags(Entity entity, uint flags)
    {
        // This could have been a lookup but it would have to to map to a property, invoking would likely be slow and this happens at runtime.
        ThingProperties thingProperties = (ThingProperties)flags;
        if ((thingProperties & ThingProperties.SPECIAL) != 0 && !entity.Flags.Special())
            return false;
        if ((thingProperties & ThingProperties.SOLID) != 0 && !entity.Flags.Solid())
            return false;
        if ((thingProperties & ThingProperties.SHOOTABLE) != 0 && !entity.Flags.Shootable())
            return false;
        if ((thingProperties & ThingProperties.NOSECTOR) != 0 && !entity.Flags.NoSector())
            return false;
        if ((thingProperties & ThingProperties.NOBLOCKMAP) != 0 && !entity.Flags.NoBlockmap())
            return false;
        if ((thingProperties & ThingProperties.AMBUSH) != 0 && !entity.Flags.Ambush())
            return false;
        if ((thingProperties & ThingProperties.JUSTHIT) != 0 && !entity.Flags.JustHit())
            return false;
        if ((thingProperties & ThingProperties.JUSTATTACKED) != 0 && !entity.Flags.JustAttacked())
            return false;
        if ((thingProperties & ThingProperties.SPAWNCEILING) != 0 && !entity.Flags.SpawnCeiling())
            return false;
        if ((thingProperties & ThingProperties.NOGRAVITY) != 0 && !entity.Flags.NoGravity())
            return false;
        if ((thingProperties & ThingProperties.DROPOFF) != 0 && !entity.Flags.Dropoff())
            return false;
        if ((thingProperties & ThingProperties.PICKUP) != 0 && !entity.Flags.Pickup())
            return false;
        if ((thingProperties & ThingProperties.NOCLIP) != 0 && !entity.Flags.NoClip())
            return false;
        if ((thingProperties & ThingProperties.SLIDE) != 0 && !entity.Flags.Slide())
            return false;
        if ((thingProperties & ThingProperties.FLOAT) != 0 && !entity.Flags.Float())
            return false;
        if ((thingProperties & ThingProperties.TELEPORT) != 0 && !entity.Flags.Teleport())
            return false;
        if ((thingProperties & ThingProperties.MISSILE) != 0 && !entity.Flags.Missile())
            return false;
        if ((thingProperties & ThingProperties.DROPPED) != 0 && !entity.Flags.Dropped())
            return false;
        if ((thingProperties & ThingProperties.SHADOW) != 0 && !entity.Flags.Shadow())
            return false;
        if ((thingProperties & ThingProperties.NOBLOOD) != 0 && !entity.Flags.NoBlood())
            return false;
        if ((thingProperties & ThingProperties.CORPSE) != 0 && !entity.Flags.Corpse())
            return false;
        if ((thingProperties & ThingProperties.COUNTKILL) != 0 && !entity.Flags.CountKill())
            return false;
        if ((thingProperties & ThingProperties.COUNTITEM) != 0 && !entity.Flags.CountItem())
            return false;
        if ((thingProperties & ThingProperties.SKULLFLY) != 0 && !entity.Flags.Skullfly())
            return false;
        if ((thingProperties & ThingProperties.NOTDMATCH) != 0 && !entity.Flags.NotDMatch())
            return false;
        if ((thingProperties & ThingProperties.TOUCHY) != 0 && !entity.Flags.Touchy())
            return false;
        if ((thingProperties & ThingProperties.BOUNCES) != 0 && !entity.Flags.MbfBouncer())
            return false;
        if ((thingProperties & ThingProperties.FRIEND) != 0 && !entity.Flags.Friendly())
            return false;
        if ((thingProperties & ThingProperties.TRANSLUCENT) != 0 && entity.Properties.Alpha != TranslucentValue)
            return false;
        if ((thingProperties & ThingProperties.INFLOAT) != 0 && !entity.Flags.InFloat())
            return false;

        return true;
    }

    public static bool CheckEntityFlagsMbf21(Entity entity, uint flags)
    {
        Mbf21ThingFlags thingProperties = (Mbf21ThingFlags)flags;
        if ((thingProperties & Mbf21ThingFlags.LOGRAV) != 0 && entity.Gravity != 1 / 8.0)
            return false;
        if ((thingProperties & Mbf21ThingFlags.SHORTMRANGE) != 0 && entity.MaxTargetRange != ShortMissileRange)
            return false;
        if ((thingProperties & Mbf21ThingFlags.HIGHERMPROB) != 0 && entity.MinMissileChance != HigherMissileProb)
            return false;
        if ((thingProperties & Mbf21ThingFlags.LONGMELEE) != 0 && entity.MeleeThreshold != LongMeleeRange)
            return false;
        if ((thingProperties & Mbf21ThingFlags.DMGIGNORED) != 0 && !entity.Flags.NoTarget())
            return false;
        if ((thingProperties & Mbf21ThingFlags.NORADIUSDMG) != 0 && !entity.Flags.NoRadiusDmg())
            return false;
        if ((thingProperties & Mbf21ThingFlags.FORCERADIUSDMG) != 0 && !entity.Flags.ForceRadiusDmg())
            return false;
        if ((thingProperties & Mbf21ThingFlags.RANGEHALF) != 0 && !entity.Flags.MissileMore())
            return false;
        if ((thingProperties & Mbf21ThingFlags.NOTHRESHOLD) != 0 && !entity.Flags.QuickToRetaliate())
            return false;
        if ((thingProperties & Mbf21ThingFlags.BOSS) != 0 && !entity.Flags.Boss())
            return false;
        if ((thingProperties & Mbf21ThingFlags.MAP07BOSS1) != 0 && !entity.Flags.Map07Boss1())
            return false;
        if ((thingProperties & Mbf21ThingFlags.MAP07BOSS2) != 0 && !entity.Flags.Map07Boss2())
            return false;
        if ((thingProperties & Mbf21ThingFlags.E1M8BOSS) != 0 && !entity.Flags.E1M8Boss())
            return false;
        if ((thingProperties & Mbf21ThingFlags.E2M8BOSS) != 0 && !entity.Flags.E2M8Boss())
            return false;
        if ((thingProperties & Mbf21ThingFlags.E3M8BOSS) != 0 && !entity.Flags.E3M8Boss())
            return false;
        if ((thingProperties & Mbf21ThingFlags.E4M6BOSS) != 0 && !entity.Flags.E4M6Boss())
            return false;
        if ((thingProperties & Mbf21ThingFlags.E4M8BOSS) != 0 && !entity.Flags.E4M8Boss())
            return false;
        if ((thingProperties & Mbf21ThingFlags.RIP) != 0 && !entity.Flags.Ripper())
            return false;
        if ((thingProperties & Mbf21ThingFlags.FULLVOLSOUNDS) != 0 && !entity.Flags.FullVolSee() && !entity.Flags.FullVolDeath())
            return false;

        return true;
    }

    private static void ApplyCheats(DehackedDefinition dehacked)
    {
        if (dehacked.Cheat == null)
            return;

        var cheat = dehacked.Cheat;
        if (cheat.Chainsaw != null)
            CheatManager.SetCheatCode(CheatType.Chainsaw, cheat.Chainsaw);
        if (cheat.God != null)
            CheatManager.SetCheatCode(CheatType.God, cheat.God);
        if (cheat.AmmoAndKeys != null)
            CheatManager.SetCheatCode(CheatType.GiveAll, cheat.AmmoAndKeys);
        if (cheat.Ammo != null)
            CheatManager.SetCheatCode(CheatType.GiveAllNoKeys, cheat.Ammo);
        if (cheat.NoClip1 != null)
            CheatManager.SetCheatCode(CheatType.NoClip, cheat.NoClip1, 0);
        if (cheat.NoClip2 != null)
            CheatManager.SetCheatCode(CheatType.NoClip, cheat.NoClip2, 1);
        if (cheat.Behold != null)
            CheatManager.SetCheatCode(CheatType.Behold, cheat.Behold);
        if (cheat.Invincibility != null)
            CheatManager.SetCheatCode(CheatType.BeholdInvulnerability, cheat.Invincibility);
        if (cheat.Invisibility != null)
            CheatManager.SetCheatCode(CheatType.BeholdPartialInvisibility, cheat.Invisibility);
        if (cheat.RadSuit != null)
            CheatManager.SetCheatCode(CheatType.BeholdRadSuit, cheat.RadSuit);
        if (cheat.AutoMap != null)
            CheatManager.SetCheatCode(CheatType.BeholdComputerAreaMap, cheat.AutoMap);
        if (cheat.LiteAmp != null)
            CheatManager.SetCheatCode(CheatType.BeholdLightAmp, cheat.LiteAmp);
        if (cheat.LevelWarp != null)
            CheatManager.SetCheatCode(CheatType.ChangeLevel, cheat.LevelWarp);
        if (cheat.PlayerPos != null)
            CheatManager.SetCheatCode(CheatType.ShowPosition, cheat.PlayerPos);
    }

    private void ApplyMisc(DehackedDefinition dehacked, DefinitionEntries definitionEntries, EntityDefinitionComposer composer)
    {
        if (dehacked.Misc == null)
            return;

        if (m_playerDefinition != null)
        {
            if (dehacked.Misc.InitialHealth.HasValue)
                m_playerDefinition.Properties.Health = dehacked.Misc.InitialHealth.Value;

            if (dehacked.Misc.MaxHealth.HasValue)
                m_playerDefinition.Properties.Player.MaxHealth = dehacked.Misc.MaxHealth.Value;

            if (dehacked.Misc.InitialBullets.HasValue)
            {
                var startItem = m_playerDefinition.Properties.Player.StartItem.FirstOrDefault(x => x.Name.Equals("Clip", StringComparison.OrdinalIgnoreCase));
                if (startItem != null)
                    startItem.Amount = dehacked.Misc.InitialBullets.Value;
            }
        }

        // Only appears to work for health bonus, powerups are will still max at 200
        if (dehacked.Misc.MaxHealth.HasValue)
            SetMaxAmount(composer, HealthBonusClass, dehacked.Misc.MaxHealth.Value);

        // Only appears to work for armor bonus, blue armor will still max at 200
        if (dehacked.Misc.MaxArmor.HasValue)
        {
            var armorBonus = composer.GetByName(ArmorBonusClass);
            if (armorBonus != null)
                armorBonus.Properties.Armor.MaxSaveAmount = dehacked.Misc.MaxArmor.Value;
        }

        if (dehacked.Misc.GreenArmorClass.HasValue && dehacked.Misc.GreenArmorClass.Value == BlueArmorClassNum)
            SetArmorClass(composer, GreenArmorClassName, dehacked.Misc.GreenArmorClass.Value);
        if (dehacked.Misc.BlueArmorClass.HasValue && dehacked.Misc.BlueArmorClass.Value == GreenArmorClassNum)
            SetArmorClass(composer, BlueArmorClassName, dehacked.Misc.BlueArmorClass.Value);

        if (dehacked.Misc.SoulsphereHealth.HasValue)
            SetAmount(composer, SoulsphereClass, dehacked.Misc.SoulsphereHealth.Value);
        if (dehacked.Misc.MaxSoulsphere.HasValue)
            SetMaxAmount(composer, SoulsphereClass, dehacked.Misc.MaxSoulsphere.Value);

        if (dehacked.Misc.MegasphereHealth.HasValue)
            SetAmount(composer, MegasphereHealthClass, dehacked.Misc.MegasphereHealth.Value);

        if (dehacked.Misc.BfgCellsPerShot.HasValue)
        {
            var bfg = composer.GetByName(BFG900Class);
            if (bfg != null)
            {
                bfg.Properties.Weapons.AmmoUse = dehacked.Misc.BfgCellsPerShot.Value;
                bfg.Properties.Weapons.AmmoUseSet = true;
            }
        }

        if (dehacked.Misc.MonstersInfight.HasValue)
        {
            // Enabling this option allows monsters of the same species to injure each other.
            bool set = dehacked.Misc.MonstersInfight.Value == MonsterInfightType.Enable;
            foreach (var mapInfo in definitionEntries.MapInfoDefinition.MapInfo.Maps)
                mapInfo.SetOption(MapOptions.TotalInfighting, set);
        }

        if (dehacked.Misc.MonstersIgnoreEachOther.HasValue)
        {
            foreach (var mapInfo in definitionEntries.MapInfoDefinition.MapInfo.Maps)
                mapInfo.SetOption(MapOptions.NoInfighting, dehacked.Misc.MonstersIgnoreEachOther.Value);
        }
    }

    private static void SetArmorClass(EntityDefinitionComposer composer, string armor, int classNumber)
    {
        var def = composer.GetByName(armor);
        if (def == null)
            return;

        def.Properties.Armor.SaveAmount = classNumber == GreenArmorClassNum ? 100 : 200;
        def.Properties.Armor.SavePercent = classNumber == GreenArmorClassNum ? 33.335 : 50;
    }

    private static void SetAmount(EntityDefinitionComposer composer, string name, int amount)
    {
        var set = composer.GetByName(name);
        if (set != null)
            set.Properties.Inventory.Amount = amount;
    }

    private static void SetMaxAmount(EntityDefinitionComposer composer, string name, int amount)
    {
        var set = composer.GetByName(name);
        if (set != null)
            set.Properties.Inventory.MaxAmount = amount;
    }

    private static void ApplyBexText(DehackedDefinition dehacked, LanguageDefinition language)
    {
        foreach (var text in dehacked.BexStrings)
        {
            if (text.Mnemonic.StartsWith("USER_", StringComparison.OrdinalIgnoreCase))
                language.Add(GetDehackedMessageLookup(text.Mnemonic, false), text.Value);
            else if (!language.SetValue(text.Mnemonic, text.Value))
                Log.Warn($"Unknown bex string mnemonic:{text.Mnemonic}");
        }
    }

    private static void ApplyBexPars(DehackedDefinition dehacked, MapInfoDefinition mapInfoDefinition)
    {
        foreach (var par in dehacked.BexPars)
        {
            string mapName;
            if (par.Episode.HasValue)
                mapName = $"e{par.Episode.Value}m{par.Map}";
            else
                mapName = $"map{par.Map.ToString(CultureInfo.InvariantCulture).PadLeft(2, '0')}";

            var findMapInfo = mapInfoDefinition.MapInfo.GetMap(mapName);
            if (!string.IsNullOrEmpty(findMapInfo.Error))
                Log.Warn($"Failed to find map:{mapName} for par.");
            if (findMapInfo.MapInfo != null)
                findMapInfo.MapInfo.ParTime = par.Par;
        }
    }

    private void ApplyBexSounds(DehackedDefinition dehacked, SoundInfoDefinition soundInfoDef)
    {
        foreach (var sound in dehacked.BexSounds)
        {
            if (sound.Index == null)
                continue;

            string id = $"*deh/sound{sound.Index}";
            string entryName = sound.EntryName;
            if (!entryName.StartsWith("DS", StringComparison.OrdinalIgnoreCase))
                entryName = "DS" + entryName;

            soundInfoDef.Add(id, new SoundInfo(id, entryName, 0));
            m_dehacked.SoundLookup[sound.Index.Value] = id;
        }
    }

    private void ApplyBexSprites(DehackedDefinition dehacked)
    {
        foreach (var sprite in dehacked.BexSprites)
        {
            if (sprite.Index != null)
            {
                m_newSpriteLookup[sprite.Index.Value] = sprite.EntryName;
                continue;
            }

            if (sprite.Mnemonic == null)
                continue;

            foreach (var item in m_newSpriteLookup)
            {
                if (item.Value.EqualsIgnoreCase(sprite.Mnemonic))
                    m_newSpriteLookup[item.Key] = sprite.EntryName;
            }
        }
    }

    private static double GetDouble(int value) => value / 65536.0;

    private string GetSound(int sound)
    {
        if (!m_dehacked.SoundLookup.TryGetValue(sound, out string? value))
        {
            Warning($"Invalid sound {sound}");
            return string.Empty;
        }

        return value;
    }

    private static void Warning(string warning)
    {
        Log.Warn($"Dehacked: {warning}");
    }

    private static void Error(string error)
    {
        Log.Error($"Dehacked: {error}");
    }
}
