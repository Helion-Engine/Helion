using FluentAssertions;
using Helion.Resources.IWad;
using Helion.World.Entities;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class GunFlashTo
{
    private readonly SinglePlayerWorld World;
    private readonly EntityFrame TestFrame;
    private Player Player => World.Player;

    public GunFlashTo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: "", cacheWorld: false);
        TestFrame = new EntityFrame(World.ArchiveCollection.EntityFrameTable, "", 0, -1, default, null, 0, "")
        {
            VanillaIndex = 42069
        };
        World.ArchiveCollection.EntityFrameTable.AddFrame(TestFrame);
    }

    [Fact(DisplayName = "GunFlashTo no missile")]
    public void GunFlashToNoMissile()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        var playerState = Player.FrameState.Frame;
        weapon.FlashState.Frame.Should().NotBe(TestFrame);
        ExecuteGunFlashTo(Player, Player.Weapon!.FrameState.Frame, TestFrame, missileState: false);
        weapon.FlashState.Frame.Should().Be(TestFrame);
        Player.FrameState.Frame.Should().Be(playerState);
    }

    [Fact(DisplayName = "GunFlashTo set missile")]
    public void GunFlashToSetMissile()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        var playerState = Player.FrameState.Frame;
        weapon.FlashState.Frame.Should().NotBe(TestFrame);
        ExecuteGunFlashTo(Player, Player.Weapon!.FrameState.Frame, TestFrame, missileState: true);
        weapon.FlashState.Frame.Should().Be(TestFrame);
        Player.Definition.States.TryGetFrameByLabel("missile", out var missileFrame).Should().BeTrue();
        Player.FrameState.Frame.Should().Be(missileFrame);
    }

    private static void ExecuteGunFlashTo(Entity entity, EntityFrame frame, EntityFrame toFrame, bool missileState)
    {
        frame.ActionFunction = EntityActionFunctions.A_GunFlashTo;
        frame.DehackedArgs1 = toFrame.VanillaIndex;
        frame.DehackedArgs2 = missileState ? 0 : 1;
        frame.ActionFunction(entity, ref entity.FrameState);
    }
}