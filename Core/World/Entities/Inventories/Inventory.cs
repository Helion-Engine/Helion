using System;
using System.Collections.Generic;
using System.Linq;
using Helion.Models;
using Helion.Util.Container;
using Helion.Util.Extensions;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.Composer;
using Helion.World.Entities.Definition.Flags;
using Helion.World.Entities.Definition.Properties.Components;
using Helion.World.Entities.Inventories.Powerups;
using Helion.World.Entities.Players;

namespace Helion.World.Entities.Inventories;

public sealed class Inventory
{
    public const string AmmoClassName = "AMMO";
    public const string BackPackBaseClassName = "BACKPACKITEM";
    public const string WeaponClassName = "WEAPON";
    public const string HealthClassName = "HEALTH";
    public const string ArmorClassName = "ARMOR";
    public const string BasicArmorBonusClassName = "BASICARMORBONUS";
    public const string BasicArmorPickupClassName = "BASICARMORPICKUP";
    public const string KeyClassName = "KEY";
    public const string PowerupGiverClassName = "POWERUPGIVER";
    public const string PowerupClassName = "POWERUP";
    public const string RadSuitClassName = "RADSUIT";

    private static string[]? s_powerEnumValues;
    private static readonly string[] PowerupEnumStringValues = GetPowerEnumValues();
    private static readonly Dictionary<string, string> PowerupLookup = [];
    private static readonly string PowerString = "Power";

    private readonly List<string> m_addedBaseNames = [];
    private readonly Comparison<InventoryItem> m_sortKeyCompare = new(CompareKeys);

    private static string[] GetPowerEnumValues()
    {
        if (s_powerEnumValues != null)
            return s_powerEnumValues;

        var enumValues = Enum.GetValues<PowerupType>();
        s_powerEnumValues = new string[enumValues.Length];
        for (int i = 0; i < enumValues.Length; i++)
            s_powerEnumValues[i] = enumValues[i].ToString();
        return s_powerEnumValues;
    }

    /// <summary>
    /// All of the items owned by the player that are not a special type of
    /// item (ex: weapons, which need more logic).
    /// </summary>
    private readonly Dictionary<string, InventoryItem> Items = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, InventoryItem>.AlternateLookup<ReadOnlySpan<char>> ItemsBySpan;
    private readonly LookupArray<InventoryItem?> ItemsById = new();
    private readonly List<InventoryItem> ItemList = [];
    private readonly List<InventoryItem> Keys = [];
    private readonly EntityDefinitionComposer EntityDefinitionComposer;
    private readonly Player Owner;

    /// <summary>
    /// All of the weapons owned by the player.
    /// </summary>
    public Weapons Weapons;

    public List<IPowerup> Powerups = [];

    public IPowerup? PowerupEffectColor;
    public IPowerup? PowerupEffectColorMap;

    public Inventory(Player owner, EntityDefinitionComposer composer)
    {
        Owner = owner;
        EntityDefinitionComposer = composer;
        Weapons = new Weapons(this, WorldStatic.World.GameInfo.WeaponSlots, composer);
        ItemsBySpan = Items.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public Inventory(PlayerModel playerModel, Player owner, EntityDefinitionComposer composer)
    {
        Owner = owner;
        EntityDefinitionComposer = composer;
        Weapons = new Weapons(this, WorldStatic.World.GameInfo.WeaponSlots, composer);
        ItemsBySpan = Items.GetAlternateLookup<ReadOnlySpan<char>>();

        for (int i = 0; i < playerModel.Inventory.Items.Count; i++)
        {
            InventoryItemModel item = playerModel.Inventory.Items[i];
            EntityDefinition? definition = EntityDefinitionComposer.GetByName(item.Name);
            if (definition != null)
            {
                InventoryItem inventoryItem = new(definition, item.Amount);
                AddItem(definition, inventoryItem);
            }
        }

        for (int i = 0; i < playerModel.Inventory.Weapons.Count; i++)
        {
            string weaponName = playerModel.Inventory.Weapons[i];
            EntityDefinition? definition = EntityDefinitionComposer.GetByName(weaponName);
            if (definition != null)
            {
                if (weaponName.Equals(playerModel.AnimationWeapon, StringComparison.OrdinalIgnoreCase))
                    Weapons.Add(definition, owner, playerModel.AnimationWeaponFrame, playerModel.WeaponFlashFrame);
                else
                    Weapons.Add(definition, owner);
            }
        }

        for (int i = 0; i < playerModel.Inventory.Powerups.Count; i++)
        {
            var powerupModel = playerModel.Inventory.Powerups[i];
            var definition = EntityDefinitionComposer.GetByName(powerupModel.Name);
            if (definition == null)
                continue;

            var itemDefinition = powerupModel.ItemName.Length > 0 ? EntityDefinitionComposer.GetByName(powerupModel.ItemName) : null;
            Powerups.Add(new PowerupBase(owner, definition, itemDefinition, powerupModel));
        }

        SortKeys();
        SetPriorityPowerupEffects();
    }

    public void ToInventoryModel(InventoryModel model)
    {
        model.Items.Clear();
        model.Weapons.Clear();
        model.Powerups.Clear();

        model.Items.EnsureCapacity(ItemList.Count);
        for (int i = 0; i < ItemList.Count; i++)
        {
            var item = ItemList[i];
            model.Items.Add(new InventoryItemModel()
            {
                Name = item.Definition.Name,
                Amount = item.Amount
            });
        }

        var weapons = Weapons.GetOwnedWeapons();
        model.Weapons.EnsureCapacity(weapons.Count);
        for (int i = 0; i < weapons.Count; i++)
            model.Weapons.Add(weapons[i].Definition.Name);

        for (int i = 0; i < Powerups.Count; i++)
            model.Powerups.Add(Powerups[i].ToPowerupModel());
    }

    public static EntityDefinition? GetBaseInventoryDefinition(EntityDefinition definition)
    {
        if (definition.BaseInventoryName == null)
            GetBaseInventoryName(definition);

        return definition.BaseInventoryDefinition;
    }

    public static string GetBaseInventoryName(EntityDefinition definition)
    {
        if (definition.BaseInventoryName != null)
            return definition.BaseInventoryName;

        int index = -1;
        for (int i = 0; i < definition.ParentClassNames.Count; i++)
        {
            if (definition.ParentClassNames[i].Equals(AmmoClassName, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index > 0 && index < definition.ParentClassNames.Count - 1)
        {
            definition.BaseInventoryName = definition.ParentClassNames[index + 1];
            return definition.BaseInventoryName;
        }

        definition.BaseInventoryDefinition = definition;
        definition.BaseInventoryName = definition.Name;
        return definition.BaseInventoryName;
    }

    public static bool IsPowerup(EntityDefinition def) =>
        def.IsType(PowerupGiverClassName) ||
        !string.IsNullOrEmpty(def.Properties.Powerup.Type) ||
        def.IsType("Powerup") ||
        def.IsType("MapRevealer");

    public int ItemCount() => Items.Count;

    public bool IsPowerupActive(PowerupType type)
    {
        if (type == PowerupType.ComputerAreaMap)
            return HasItemOfClass("MapRevealer");

        return GetPowerup(type) != null;
    }

    public IPowerup? GetPowerup(PowerupType type)
    {
        for (int i = 0; i < Powerups.Count; i++)
        {
           if (Powerups[i].PowerupType == type)
                return Powerups[i];
        }

        return null;
    }

    public void RemovePowerup(IPowerup powerup)
    {
        Powerups.Remove(powerup);
        if (powerup.ItemDefinition != null)
            Remove(powerup.ItemDefinition.Name, 1);
        SetPriorityPowerupEffects();
        powerup.Destroy();
    }

    public void ClearPowerups()
    {
        for (int i = 0; i < Powerups.Count; i++)
        {
            var powerup = Powerups[i];
            if (powerup.ItemDefinition != null)
                Remove(powerup.ItemDefinition.Name, 1);
        }
        Powerups.Clear();
        PowerupEffectColor = null;
        PowerupEffectColorMap = null;
    }

    public void Tick()
    {
        bool setPriority = false;
        for (int i = 0; i < Powerups.Count; i++)
        {
            IPowerup powerup = Powerups[i];
            if (powerup.Tick(Owner) == InventoryTickStatus.Destroy)
            {
                if (powerup.ItemDefinition != null)
                    Remove(powerup.ItemDefinition.Name, 1);
                Powerups.RemoveAt(i);
                i--;
                setPriority = true;
            }

            if (!powerup.DrawEffectActive && (ReferenceEquals(powerup, PowerupEffectColor) || ReferenceEquals(powerup, PowerupEffectColorMap)))
                setPriority = true;
        }

        if (setPriority)
            SetPriorityPowerupEffects();
    }

    public bool Add(EntityDefinition definition, int amount, EntityFlags? flags = null)
    {
        if (amount <= 0)
            return false;

        if (definition.IsType(PowerupGiverClassName))
            AddPowerupGiver(definition);
        else if (definition.IsType(PowerupClassName))
            AddPowerup(definition);        

        string name = GetBaseInventoryName(definition);
        int maxAmount = definition.Properties.Inventory.MaxAmount;
        var baseAmmoDef = EntityDefinitionComposer.GetByName(name);
        if (baseAmmoDef != null)
            definition = baseAmmoDef;
        if (definition.IsType(AmmoClassName) && HasItemOfClass(BackPackBaseClassName) && definition.Properties.Ammo.BackpackMaxAmount > maxAmount)
            maxAmount = definition.Properties.Ammo.BackpackMaxAmount;

        bool isKey = definition.IsType(KeyClassName);

        if (Items.TryGetValue(name, out InventoryItem? item))
        {
            // If the player is maxed on this item, return true if AlwaysPickup is set to remove from the world
            bool alwaysPickup = flags != null && definition.Properties.Inventory.AlwaysPickup;
            if (isKey || item.Amount >= maxAmount)
                return alwaysPickup;

            item.Amount += amount;
            if (item.Amount > maxAmount)
                item.Amount = maxAmount;

            return true;
        }
        else
        {
            var findDefinition = EntityDefinitionComposer.GetByName(name);
            if (findDefinition == null)
                return false;

            InventoryItem inventoryItem = new(findDefinition, isKey ? 1 : amount);
            AddItem(findDefinition, inventoryItem);

            if (isKey)
                SortKeys();
        }

        return true;
    }

    public bool SetAmount(EntityDefinition definition, int amount)
    {
        if (!ItemsById.TryGetValue(definition.Id, out InventoryItem? item) || amount < 0)
            return false;

        item.Amount = amount;
        return true;
    }

    private void AddPowerup(EntityDefinition definition)
    {
        if (definition.ParentClassNames.Count == 0)
            return;

        var powerupDef = EntityDefinitionComposer.GetByName(definition.ParentClassNames[^1]);
        if (powerupDef == null)
            return;

        int index = definition.Name.StartsWith(PowerString, StringComparison.OrdinalIgnoreCase) ? PowerString.Length : 0;
        DoGivePowerup(powerupDef, definition, definition.Name.AsSpan(index));
    }

    private void AddPowerupGiver(EntityDefinition definition)
    {
        var typeKey = definition.Properties.Powerup.Type;
        if (!PowerupLookup.TryGetValue(typeKey, out var powerupName))
        {
            powerupName = PowerString + typeKey;
            PowerupLookup[typeKey] = powerupName;
        }

        var powerupDef = EntityDefinitionComposer.GetByName(powerupName);
        if (powerupDef == null)
            return;

        DoGivePowerup(powerupDef, definition, typeKey);
    }

    private void DoGivePowerup(EntityDefinition powerupDef, EntityDefinition itemDef, ReadOnlySpan<char> type)
    {
        PowerupType powerupType = GetPowerupType(type);
        if (powerupType == PowerupType.None)
            return;

        IPowerup? existingPowerup = GetPowerup(powerupType);
        if (existingPowerup != null)
        {
            existingPowerup.Reset();
            SetPriorityPowerupEffects();
            return;
        }

        Powerups.Add(new PowerupBase(Owner, powerupDef, itemDef, powerupType));
        SetPriorityPowerupEffects();
    }

    private static PowerupType GetPowerupType(ReadOnlySpan<char> type)
    {
        for (int i = 0; i < PowerupEnumStringValues.Length; i++)
        {
            if (MemoryExtensions.Equals(type, PowerupEnumStringValues[i], StringComparison.OrdinalIgnoreCase))
                return (PowerupType)i;
        }

        return PowerupType.None;
    }

    private void SetPriorityPowerupEffects()
    {
        PowerupEffectColor = GetPriorityPowerupColor(PowerupEffectType.Color, checkActive: true);
        PowerupEffectColorMap = GetPriorityPowerupColor(PowerupEffectType.ColorMap, checkActive: false);
    }

    private IPowerup? GetPriorityPowerupColor(PowerupEffectType effectType, bool checkActive)
    {
        IPowerup? color = null;
        int type = int.MaxValue;
        foreach(var powerup in Powerups)
        {
            if (powerup.EffectType == effectType && (!checkActive || powerup.DrawEffectActive) && (int)powerup.PowerupType < type)
            {
                color = powerup;
                type = (int)powerup.PowerupType;
            }
        }
        return color;
    }

    public static EntityDefinition GetBaseAmmoDef(EntityDefinition ammoDef)
    {
        string name = GetBaseInventoryName(ammoDef);
        var def = WorldStatic.EntityManager.DefinitionComposer.GetByName(name);
        if (def != null)
            return def;
        return ammoDef;
    }

    public static int GetAmmoGiveAmount(EntityDefinition ammoDef, EntityDefinition baseAmmoDef, EntityDefinition? weaponDef, int amount, EntityFlags? flags)
    {
        double? multiplier = baseAmmoDef.Properties.Ammo.GetSkillMultiplier(WorldStatic.World.SkillLevel);

        int giveAmount = amount;
        bool isDropped = flags.HasValue && flags.Value.Dropped() || ammoDef.Properties.Inventory.AmountModifier == AmountModifier.Dropped;
        if (isDropped && ammoDef.Properties.Ammo.DropAmount.HasValue)
        {
            // Null flags for SkillDefinition to not apply 0.5 dropped multiplier
            flags = null;
            giveAmount = ammoDef.Properties.Ammo.DropAmount.Value;
        }

        if (ammoDef.Properties.Inventory.AmountModifier == AmountModifier.Deathmatch)
            giveAmount = (int)(giveAmount * 2.5);
        else if (weaponDef != null && weaponDef.Properties.Weapons.DeathmatchAmmoGive.HasValue && WorldStatic.World.WorldType == WorldType.Deathmatch)
            giveAmount = weaponDef.Properties.Weapons.DeathmatchAmmoGive.Value;

        if (multiplier.HasValue)
            giveAmount = (int)(giveAmount * multiplier);
        else
        {
            // Don't apply 0.5 skill dropped multiplier for ammo drops set by dehacked. Only weapons were hard coded to give half when dropped.
            if (weaponDef == null && ammoDef.Properties.Inventory.IgnoreAmmoDroppedModifier)
                flags = null;
            giveAmount = WorldStatic.World.SkillDefinition.GetAmmoAmount(giveAmount, 1, flags);
        }

        return giveAmount;
    }

    public void AddBackPackAmmo(EntityDefinitionComposer definitionComposer, bool dropped)
    {
        m_addedBaseNames.Clear();
        var ammoDefinitions = definitionComposer.GetAmmoDefinitions();
        foreach (EntityDefinition ammo in ammoDefinitions)
        {
            int amount = dropped && ammo.Properties.Ammo.DropBackpackAmmo.HasValue ? ammo.Properties.Ammo.DropBackpackAmmo.Value : ammo.Properties.Ammo.BackpackAmount;
            if (amount <= 0)
                continue;

            string baseName = GetBaseInventoryName(ammo);
            if (m_addedBaseNames.Contains(baseName))
                continue;

            amount = GetAmmoGiveAmount(ammo, GetBaseAmmoDef(ammo), null, amount, null);
            Add(ammo, amount);
            m_addedBaseNames.Add(baseName);
        }
    }

    public void GiveAllAmmo(EntityDefinitionComposer definitionComposer)
    {
        EntityDefinition? backpackDef = definitionComposer.GetByName(BackPackBaseClassName);
        if (backpackDef != null)
            Add(backpackDef, 1);
        var ammoDefinitions = definitionComposer.GetAmmoDefinitions();
        foreach (var ammo in ammoDefinitions)
        {
            if (ammo.Name.EqualsIgnoreCase(AmmoClassName))
                continue;
            Add(ammo, Math.Max(ammo.Properties.Ammo.BackpackMaxAmount, ammo.Properties.Inventory.Amount));
        }
    }

    public void GiveAllKeys(EntityDefinitionComposer definitionComposer)
    {
        var keys = definitionComposer.GetKeyDefinitions();
        foreach (var key in keys)
        {
            if (key.EditorId.HasValue)
                Add(key, 1);
        }
    }

    public void ClearKeys()
    {
        for (int i = 0; i < Keys.Count; i++)
            RemoveItem(Keys[i].Definition.Name);
        Keys.Clear();
    }

    public void Clear()
    {
        Items.Clear();
        ItemsById.SetAll(null);

        ItemList.Clear();
        Keys.Clear();
        Weapons.Clear();
    }

    public bool HasItem(EntityDefinition definition) => ItemsById.TryGetValue(definition.Id, out _);

    public bool HasItem(string name) => Items.ContainsKey(name);

    public bool HasAnyItem(IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            if (HasItem(name))
                return true;
        }

        return false;
    }

    public bool HasItemOfClass(string name)
    {
        foreach (var item in ItemList)
        {
            if (item.Definition.IsType(name))
                return true;
        }

        return false;
    }

    // Returns the amount owned. If it's an owned weapon then 1 is returned.
    public int CheckInventory(ReadOnlySpan<char> name)
    {
        if (ItemsBySpan.TryGetValue(name, out var item))
            return item.Amount;

        var weapon = Weapons.GetWeapon(name);
        return weapon == null ? 0 : 1;
    }

    public int Amount(string name) => Items.TryGetValue(name, out var item) ? item.Amount : 0;

    public int Amount(EntityDefinition definition)
    {
        if (!ItemsById.TryGetValue(definition.Id, out InventoryItem? item))
            return 0;

        return item.Amount;
    }

    public void Remove(ReadOnlySpan<char> name, int amount)
    {
        if (amount <= 0)
            return;

        if (ItemsBySpan.TryGetValue(name, out InventoryItem? item))
        {
            if (amount < item.Amount)
                item.Amount -= amount;
            else
                RemoveItem(name);

            if (item.Definition.IsType(KeyClassName))
            {
                Keys.Remove(item);
                SortKeys();
            }

            return;
        }

        // If we didn't find it, then it's possibly indexed in some other
        // data structure (ex: weapons).
        Weapons.Remove(name);
    }

    public bool CheckAmmo(Weapon weapon, int ammoCount = -1)
    {
        // Inifinite if no ammo type (fist, chainsaw)
        string ammoType = weapon.Definition.Properties.Weapons.AmmoType;
        if (ammoType.Length == 0)
            return true;

        if (ammoCount == -1)
            ammoCount = Amount(weapon.Definition.Properties.Weapons.AmmoType);

        return ammoCount >= weapon.Definition.Properties.Weapons.AmmoUse;
    }

    public List<InventoryItem> GetInventoryItems() => ItemList;
    public List<InventoryItem> GetKeys() => Keys;

    private void SortKeys() => Keys.Sort(m_sortKeyCompare);

    private static int CompareKeys(InventoryItem i1, InventoryItem i2)
    {
        if (!i1.Definition.EditorId.HasValue || !i2.Definition.EditorId.HasValue)
            return 1;

        return i1.Definition.EditorId.Value.CompareTo(i2.Definition.EditorId.Value);
    }

    private void RemoveItem(ReadOnlySpan<char> name)
    {
        if (!ItemsBySpan.TryGetValue(name, out InventoryItem? item))
            return;

        ItemsById.Set(item.Definition.Id, null);
        ItemsBySpan.Remove(name);
        ItemList.Remove(item);
    }

    private void AddItem(EntityDefinition definition, InventoryItem item)
    {
        ItemsById.Set(definition.Id, item);
        Items[definition.Name] = item;
        ItemList.Add(item);
        if (definition.IsType(KeyClassName))
            Keys.Add(item);
    }

    public override bool Equals(object? obj)
    {
        if (obj is not Inventory inventory)
            return false;

        if (inventory.ItemList.Count != ItemList.Count)
            return false;

        if (inventory.Powerups.Count != Powerups.Count)
            return false;

        if (inventory.Keys.Count != Keys.Count)
            return false;

        foreach (var item in ItemList)
        {
            if (inventory.Amount(item.Definition) != Amount(item.Definition))
                return false;
        }

        foreach (var powerup in Powerups)
        {
            var find = inventory.Powerups.FirstOrDefault(x => x.PowerupDefinition == powerup.PowerupDefinition);
            if (find == null)
                return false;

            if (!find.Equals(powerup))
                return false;
        }

        foreach (var key in Keys)
        {
            if (!inventory.Keys.Exists(x => x.Definition == key.Definition))
                return false;
        }

        var weapons = Weapons.GetWeaponsInSelectionOrder();
        var otherWeapons = inventory.Weapons.GetWeaponsInSelectionOrder();

        if (weapons.Count != otherWeapons.Count)
            return false;

        for (int i = 0; i < weapons.Count; i++)
        {
            if (weapons[i].Definition != otherWeapons[i].Definition)
                return false;
        }

        return true;
    }

    public override int GetHashCode()
    {
        return base.GetHashCode();
    }
}
