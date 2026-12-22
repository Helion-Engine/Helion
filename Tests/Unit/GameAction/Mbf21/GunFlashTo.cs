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
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: Dehacked, cacheWorld: false);
        TestFrame = new EntityFrame(World.ArchiveCollection.EntityFrameTable, "", 0, -1, default, null, 0, "")
        {
            VanillaIndex = 42069
        };
        World.ArchiveCollection.EntityFrameTable.AddFrame(TestFrame);
    }

    [Fact(DisplayName = "GunFlashTo no missile")]
    public void GunFlashToNoMissile()
    {
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        var playerState = Player.FrameState.Frame;
        weapon.FlashState.Frame.Should().NotBe(TestFrame);
        ExecuteGunFlashTo(missileState: false);
        weapon.FlashState.Frame.Should().Be(TestFrame);
        Player.FrameState.Frame.Should().Be(playerState);
    }

    [Fact(DisplayName = "GunFlashTo set missile")]
    public void GunFlashToSetMissile()
    {
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        weapon.FlashState.Frame.Should().NotBe(TestFrame);
        ExecuteGunFlashTo(missileState: true);
        weapon.FlashState.Frame.Should().Be(TestFrame);
        Player.Definition.States.TryGetFrameByLabel("missile", out var missileFrame).Should().BeTrue();
        Player.FrameState.Frame.Should().Be(missileFrame);
    }

    private void ExecuteGunFlashTo(bool missileState)
    {
        var weapon = Player.Weapon!;

        if (missileState)
            weapon.FrameState.SetFrameIndex(Player, World.ArchiveCollection.Definitions.EntityFrameTable.VanillaFrameMap[100].MasterFrameIndex);
        else
            weapon.FrameState.SetFrameIndex(Player, World.ArchiveCollection.Definitions.EntityFrameTable.VanillaFrameMap[101].MasterFrameIndex);

        weapon.FrameState.Frame.ActionFunction?.Invoke(Player, ref weapon.FrameState);
    }

    private static readonly string Dehacked =
@"
FRAME 100
Args1 = 42069
Args2 = 0

FRAME 101
Args1 = 42069
Args2 = 1

[CODEPTR]
FRAME 100 = GunFlashTo
FRAME 101 = GunFlashTo
";
}