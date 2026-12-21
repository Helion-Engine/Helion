using FluentAssertions;
using Helion.Resources.IWad;
using Helion.World.Entities;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class CheckAmmo
{
    private readonly SinglePlayerWorld World;
    private readonly EntityFrame TestFrame;
    private Player Player => World.Player;

    public CheckAmmo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: "");
        World.Player.SetDefaultInventory();
        TestFrame = new EntityFrame(World.ArchiveCollection.EntityFrameTable, "", 0, -1, default, null, 0, "")
        {
            VanillaIndex = 42069
        };
        World.ArchiveCollection.EntityFrameTable.AddFrame(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo 0 fail")]
    public void CheckAmmoZeroFail()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(Player, weapon.FrameState.Frame, TestFrame, 0);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo 0 success")]
    public void CheckAmmoZero()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        Player.Inventory.SetAmount(GetClip(), 0);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(Player, weapon.FrameState.Frame, TestFrame, 0);
        weapon.FrameState.Frame.Should().Be(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo amount 10 fail")]
    public void CheckAmmountAmountTen()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        Player.Inventory.SetAmount(GetClip(), 10);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(Player, Player.Weapon!.FrameState.Frame, TestFrame, 10);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo amount 10 success")]
    public void CheckAmmountAmountTenFail()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        Player.Inventory.SetAmount(GetClip(), 9);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(Player, Player.Weapon!.FrameState.Frame, TestFrame, 10);
        weapon.FrameState.Frame.Should().Be(TestFrame);
    }

    private EntityDefinition GetClip()
    {
        return World.EntityManager.DefinitionComposer.GetByName("Clip")!;
    }

    private static void ExecuteCheckAmmo(Entity entity, EntityFrame frame, EntityFrame toFrame, int amount)
    {
        frame.ActionFunction = EntityActionFunctions.A_CheckAmmo;
        frame.DehackedArgs1 = toFrame.VanillaIndex;
        frame.DehackedArgs2 = amount;
        frame.ActionFunction(entity, ref entity.FrameState);
    }
}
