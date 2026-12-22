using FluentAssertions;
using Helion.Geometry.Vectors;
using Helion.Resources.IWad;
using Helion.Util;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class WeaponProjectile
{
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public WeaponProjectile()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: Dehacked, cacheWorld: false);
    }

    [Fact(DisplayName = "WeaponProjectile")]
    public void FireWeaponProjectile()
    {
        ExecuteWeaponProjectile();
        var ball = GameActions.GetEntity(World, "DoomImpBall");
        ball.Position.Should().Be(new Vec3D(-756.7447591582016, -441.13477762978994, 110.11759700308288));
        ball.Velocity.Should().Be(new Vec3D(8.039457744141705, 5.2608731215786015, -2.7731449977979468));
        ball.AngleRadians.Should().BeApproximately(33.2 / 180.0 * MathHelper.Pi, 0.00001);
    }

    private void ExecuteWeaponProjectile()
    {
        var index = World.ArchiveCollection.Definitions.EntityFrameTable.VanillaFrameMap[100].MasterFrameIndex;
        Player.Weapon!.FrameState.SetFrameIndex(Player, index);
    }

    private static readonly string Dehacked =
@"
FRAME 100
Args1 = 32
Args2 = 2175795
Args3 = 1055129
Args4 = 4227072
Args5 = 5373952

[CODEPTR]
FRAME 100 = WeaponProjectile
";
}
