using FluentAssertions;
using Helion.Geometry.Vectors;
using Helion.Resources.IWad;
using Helion.Util;
using Helion.World.Entities;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class WeaponProjectile
{
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    const double Angle = 33.2;
    const double Pitch = 16.1;
    const double OffsetXY = 64.5;
    const double OffsetZ = 82;

    public WeaponProjectile()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: "", cacheWorld: false);
    }

    [Fact(DisplayName = "WeaponProjectile")]
    public void FireWeaponProjectile()
    {
        ExecuteWeaponProjectile(Player, Player.Weapon!.FrameState.Frame);
        var ball = GameActions.GetEntity(World, "DoomImpBall");
        ball.Position.Should().Be(new Vec3D(-756.7447591582016, -441.13477762978994, 110.11759700308288));
        ball.Velocity.Should().Be(new Vec3D(8.039457744141705, 5.2608731215786015, -2.7731449977979468));
        ball.AngleRadians.Should().BeApproximately(Angle / 180.0 * MathHelper.Pi, 0.00001);
    }

    private static void ExecuteWeaponProjectile(Entity entity, EntityFrame frame)
    {
        frame.DehackedArgs1 = 32;
        frame.DehackedArgs2 = MathHelper.ToFixed(Angle);
        frame.DehackedArgs3 = MathHelper.ToFixed(Pitch);
        frame.DehackedArgs4 = MathHelper.ToFixed(OffsetXY);
        frame.DehackedArgs5 = MathHelper.ToFixed(OffsetZ);
        frame.ActionFunction = EntityActionFunctions.A_WeaponProjectile;
        frame.ActionFunction(entity, ref entity.FrameState);
    }
}
