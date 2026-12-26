using FluentAssertions;
using Helion.Resources.IWad;
using Helion.Tests.Unit.GameAction.Util;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Id24;


[Collection("GameActions")]
public class NewWeaponOwnProperties
{
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public NewWeaponOwnProperties()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (World) => { }, IWadType.Doom2,
            dehackedPatch: Dehacked);
    }

    [Fact(DisplayName = "Owned weapon / item properties set on new weapon")]
    public void OwnedWeaponsPropertiesWithNewWeapon()
    {
        var superChaingunPickup = GameActions.CreateEntity(World, "*deh/entity1502", default);
        var cannonPickup = GameActions.CreateEntity(World, "*deh/entity1503", default);

        World.PerformItemPickup(Player, superChaingunPickup);
        InventoryUtil.AssertHasWeapon(Player, "*deh/weapon69");

        World.PerformItemPickup(Player, cannonPickup);
        InventoryUtil.AssertHasWeapon(Player, "*deh/weapon420");

        var superChaingun = Player.Inventory.Weapons.GetWeapon("*deh/weapon69");
        superChaingun.Should().NotBeNull();

        var cannon = Player.Inventory.Weapons.GetWeapon("*deh/weapon420");
        cannon.Should().NotBeNull();

        superChaingun.Definition.Properties.Weapons.NoSwitchWithOwnedWeapon.Should().NotBeNull();
        superChaingun.Definition.Properties.Weapons.NoSwitchWithOwnedWeapon.Should().Be(cannon.Definition);

        cannon.Definition.Properties.Weapons.AllowSwitchWithOwnedWeapon.Should().NotBeNull();
        cannon.Definition.Properties.Weapons.AllowSwitchWithOwnedWeapon.Should().Be(superChaingun.Definition);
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
No switch with owned weapon = 420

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
Allow switch with owned weapon = 69

[STRINGS]
USER_GOTDOMINUS = You got the Dominus Cannon!
USER_GOTSCHAINGUN = You got the Super Chaingun!
USER_GOTCANNONAMMO = You picked up Dominus Cannon ammo.
USER_GOTCANNONBOX = You picked up a box of Dominus Cannon ammo.
";
}
