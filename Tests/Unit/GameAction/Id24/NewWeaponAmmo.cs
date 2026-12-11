using FluentAssertions;
using Helion.Resources.IWad;
using Helion.Tests.Unit.GameAction.Util;
using Helion.Util.Extensions;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Id24;

[Collection("GameActions")]
public class NewWeaponAmmo
{
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public NewWeaponAmmo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (World) => { }, IWadType.Doom2,
            dehackedPatch: Dehacked);
    }

    [Fact(DisplayName = "Validate new weapons and ammo")]
    public void ValidateNewWeaponsAndAmmo()
    {
        var weaponSlots = World.GameInfo.WeaponSlots;
        weaponSlots.Count.Should().Be(9);

        weaponSlots[1].Should().Equal("Fist", "Chainsaw");
        weaponSlots[2].Should().Equal("Pistol");
        weaponSlots[3].Should().Equal("Shotgun", "SuperShotgun");
        weaponSlots[4].Should().Equal("Chaingun");
        weaponSlots[5].Should().Equal("RocketLauncher");
        weaponSlots[6].Should().Equal("PlasmaRifle", "*deh/weapon70");
        weaponSlots[7].Should().Equal("BFG9000");
        weaponSlots[8].Should().Equal("*deh/weapon69");
        weaponSlots[9].Should().Equal("*deh/weapon420");

        var slot8 = GetEntityDefinitions(weaponSlots[8]);
        slot8.Length.Should().Be(1);
        AssertWeapon(slot8[0], 69, GameActions.GetEntityDefinition(World, "Clip"), 1, 70);

        // Two are mapped to the same id since we need one item for normal ammo and a second for box ammo
        var newAmmoDefs = GetEntityDefinitionsByDehackedId(100);
        newAmmoDefs.Length.Should().Be(2);
        var normalAmmo = newAmmoDefs.First(x => x.Properties.Inventory.Amount == 6);
        var boxAmmo = newAmmoDefs.First(x => x.Properties.Inventory.Amount == 25);
        normalAmmo.Properties.Inventory.Icon.EqualsIgnoreCase("ROCKA0").Should().BeTrue();

        var slot9 = GetEntityDefinitions(weaponSlots[9]);
        slot9.Length.Should().Be(1);
        AssertWeapon(slot9[0], 420, normalAmmo, 2, 8);

        Player.GiveAllWeapons(World.EntityManager.DefinitionComposer);
        var weapons = Player.Inventory.Weapons.GetWeaponsInSelectionOrder();
        weapons.Count.Should().Be(12);

        weapons[0].Definition.Name.Should().Be("Fist");
        weapons[1].Definition.Name.Should().Be("Chainsaw");
        weapons[2].Definition.Name.Should().Be("Pistol");
        weapons[3].Definition.Name.Should().Be("Shotgun");
        weapons[4].Definition.Name.Should().Be("SuperShotgun");
        weapons[5].Definition.Name.Should().Be("Chaingun");
        weapons[6].Definition.Name.Should().Be("RocketLauncher");
        weapons[7].Definition.Name.Should().Be("PlasmaRifle");
        weapons[8].Definition.Name.Should().Be("*deh/weapon70");
        weapons[9].Definition.Name.Should().Be("BFG9000");
        weapons[10].Definition.Name.Should().Be("*deh/weapon69");
        weapons[11].Definition.Name.Should().Be("*deh/weapon420");

        weapons[8].Definition.DehackedId.Should().Be(70);
        weapons[10].Definition.DehackedId.Should().Be(69);
        weapons[11].Definition.DehackedId.Should().Be(420);

        weapons[8].AmmoSprite.Length.Should().Be(0);
        weapons[10].AmmoSprite.EqualsIgnoreCase("CLIPA0").Should().BeTrue();
        weapons[11].AmmoSprite.EqualsIgnoreCase("ROCKA0").Should().BeTrue();
    }

    [Fact(DisplayName = "Player picks up new weapon")]
    public void PlayerPicksUpNewWeapon()
    {
        Player.Inventory.Clear();
        var superChaingun = GameActions.CreateEntity(World, "*deh/entity1502", default);
        var cannon = GameActions.CreateEntity(World, "*deh/entity1503", default);

        World.PerformItemPickup(Player, superChaingun);
        InventoryUtil.AssertHasWeapon(Player, "*deh/weapon69");

        World.PerformItemPickup(Player, cannon);
        InventoryUtil.AssertHasWeapon(Player, "*deh/weapon420");

        var weapons = Player.Inventory.Weapons.GetWeaponsInSelectionOrder();
        weapons.Count.Should().Be(2);
        weapons[0].Definition.DehackedId.Should().Be(69);
        weapons[1].Definition.DehackedId.Should().Be(420);
    }

    [Fact(DisplayName = "Player picks up new ammo")]
    public void PlayerPicksUpNewAmmo()
    {
        var cannonAmmoClip = GameActions.CreateEntity(World, "*deh/entity1599", default);
        var cannonAmmoBox = GameActions.CreateEntity(World, "*deh/entity1600", default);

        Player.Inventory.Clear();
        World.PerformItemPickup(Player, cannonAmmoClip);
        InventoryUtil.AssertAmount(Player, "*deh/ammo100-clip", 6);

        Player.Inventory.Clear();
        World.PerformItemPickup(Player, cannonAmmoBox);
        InventoryUtil.AssertAmount(Player, "*deh/ammo100-clip", 25);
    }

    [Fact(DisplayName = "New weapon with unlimited ammo")]
    public void NewWeaponUnlimitedAmmo()
    {
        Player.Inventory.Clear();
        var cannonUnlimited = GameActions.CreateEntity(World, "*deh/entity1504", default);
        World.PerformItemPickup(Player, cannonUnlimited);
        InventoryUtil.AssertHasWeapon(Player, "*deh/weapon70");
        var weapons = Player.Inventory.Weapons.GetWeaponsInSelectionOrder();
        weapons.Count.Should().Be(1);
        var weapon = weapons[0];
        weapon.AmmoDefinition.Should().BeNull();
        weapon.Definition.Properties.Weapons.AmmoType.Length.Should().Be(0);
    }

    [Fact(DisplayName = "Changing original ammo applies to new weapon")]
    public void ChangingOriginalAmmoAppliestToNewWeapon()
    {
        Player.Inventory.Clear();
        var superChaingun = GameActions.CreateEntity(World, "*deh/entity1502", default);
        World.PerformItemPickup(Player, superChaingun);
        InventoryUtil.AssertHasWeapon(Player, "*deh/weapon69");
        var weapons = Player.Inventory.Weapons.GetWeaponsInSelectionOrder();
        weapons.Count.Should().Be(1);
        var weapon = weapons[0];
        weapon.Definition.Properties.Weapons.AmmoGive.Should().Be(70);
        weapon.Definition.Properties.Weapons.DroppedAmmoGive.Should().Be(30);
    }

    private void AssertWeapon(EntityDefinition def, int dehackedId, EntityDefinition ammoDef, int ammoUse, int ammoGive)
    {
        var weapon = def.Properties.Weapons;
        def.DehackedId.Should().Be(dehackedId);
        weapon.AmmoType.EqualsIgnoreCase(ammoDef.Name).Should().BeTrue();
        weapon.AmmoUse.Should().Be(ammoUse);
        weapon.AmmoGive.Should().Be(ammoGive);

        ammoDef.Should().Be(GameActions.GetEntityDefinition(World, def.Properties.Weapons.AmmoType));
    }

    private EntityDefinition[] GetEntityDefinitionsByDehackedId(int id)
    {
        return [.. World.EntityManager.DefinitionComposer.GetEntityDefinitions().Where(x => x.DehackedId == id)];
    }

    private EntityDefinition[] GetEntityDefinitions(List<string> names)
    {
        var defs = new EntityDefinition[names.Count];
        for (int i = 0; i < names.Count; i++)
        {
            var def = World.EntityManager.DefinitionComposer.GetByName(names[i]);
            def.Should().NotBeNull();
            defs[i] = def;
        }
        return defs;
    }

    readonly string Dehacked = @"
Thing 1500 (Dominus Fireball)
Hit points = 1000
Speed = 1507328
Width = 786432
Height = 524288
Missile damage = 6
Bits = 67088
Initial frame = 1198
Death frame = 1200
Alert sound = 700
Death sound = 701

Thing 1501 ()
Hit points = 1000
Width = 786432
Height = 524288
Bits = 528
Initial frame = 1208
MBF21 Bits = 4

Thing 1502 ()
Hit points = 1000
Speed = 983040
Width = 524288
Height = 524288
Missile damage = 1
Bits = 67088
Initial frame = 1221
Death frame = 1240
Alert sound = 702
Death sound = 702
MBF21 Bits = 131072
Rip sound = 702

Thing 1600 (Cannon Ammo)
ID # = 8002
Bits = SPECIAL
Hit points = 1000
Width = 1310720
Height = 1048576
Bits = 1
Mass = 100
Initial frame = 872
Pickup ammo type = 100
Pickup ammo category = 0
Pickup message = USER_GOTCANNONAMMO
Pickup sound = 33

Thing 1601 (Cannon Ammo Box)
ID # = 8003
Bits = SPECIAL
Hit points = 1000
Width = 1310720
Height = 1048576
Bits = 1
Mass = 100
Initial frame = 873
Pickup ammo type = 100
Pickup ammo category = 1
Pickup message = USER_GOTCANNONBOX
Pickup sound = 33

Thing 1503 (Super Chaingun)
ID # = 8000
Hit points = 1000
Width = 1310720
Height = 1048576
Bits = 1
Mass = 100
Initial frame = 1281
Pickup weapon type = 69
Pickup message = USER_GOTSCHAINGUN
Pickup sound = 33

Thing 1504 (Dominus Cannon)
ID # = 8001
Hit points = 1000
Width = 1310720
Height = 1048576
Bits = 1
Mass = 100
Initial frame = 1282
Pickup weapon type = 420
Pickup message = USER_GOTDOMINUS
Pickup sound = 33

Thing 1505 (Dominus Cannon Unlimited)
ID # = 8004
Hit points = 1000
Width = 1310720
Height = 1048576
Bits = 1
Mass = 100
Initial frame = 1282
Pickup weapon type = 70
Pickup message = USER_GOTSUNLIMITEDDOMINUS
Pickup sound = 33

Ammo 0 (Clip)
Weapon ammo = 70
Dropped weapon ammo = 30

Ammo 100 (Cannon Ammo)
Per Ammo = 6
Max ammo = 450
Initial ammo = 0
Box ammo = 25
Backpack ammo = 6
Weapon ammo = 8
Dropped ammo = 4
Dropped box ammo = 8
Dropped backpack ammo = 4
Dropped weapon ammo = 8
Skill 4 multiplier = 32768
Skill 5 multiplier = 131072
Skill 2 multiplier = 65536
Skill 3 multiplier = 65536
Skill 1 multiplier = 131072

Weapon 69 (Super Chaingun)
Ammo type = 0
Deselect frame = 1103
Select frame = 1102
Bobbing frame = 1100
Shooting frame = 1104
Firing frame = 1194
Slot = 8
Slot Priority = 1
Switch Priority = 11
Carousel icon = SCGGB0

Weapon 70 (Dominus Cannon Unlimited)
Ammo type = -1
Deselect frame = 1265
Select frame = 1264
Bobbing frame = 1263
Shooting frame = 1270
Firing frame = 1276
Slot = 6
Slot Priority = 1
Switch Priority = 11
Carousel icon = SCGGB0

Weapon 420 (Dominus Cannon)
Ammo type = 100
Deselect frame = 1265
Select frame = 1264
Bobbing frame = 1263
Shooting frame = 1266
Firing frame = 1276
Ammo per shot = 2
Slot = 9
Slot Priority = 0
Switch Priority = 5
Carousel icon = DOMGB0

[STRINGS]
USER_GOTDOMINUS = You got the Dominus Cannon!
USER_GOTSCHAINGUN = You got the Super Chaingun!
USER_GOTCANNONAMMO = You picked up Dominus Cannon ammo.
USER_GOTCANNONBOX = You picked up a box of Dominus Cannon ammo.
";
}
