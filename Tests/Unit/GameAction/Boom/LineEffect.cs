using FluentAssertions;
using Helion.Resources.IWad;
using Helion.World.Impl.SinglePlayer;
using Helion.World.Special.SectorMovement;
using Helion.World.Special.Specials;
using System.Linq;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Boom;

[Collection("GameActions")]
public class LineEffect
{
    private readonly SinglePlayerWorld World;

    public LineEffect()
    {
        World = WorldAllocator.LoadMap("Resources/lineeffect.zip", "lineeffect.WAD", "MAP01", GetType().Name, WorldInit, IWadType.Doom2, cacheWorld: false);
    }

    private void WorldInit(SinglePlayerWorld world)
    {
    }


    [Fact(DisplayName = "A_LineEffect lift and door")]
    public void LineEffectLiftAndDoor()
    {
        // Dehacked changes look frames to LineEffect with lift specal and then door special
        var liftSector = GameActions.GetSectorByTag(World, 1);
        var doorSector = GameActions.GetSectorByTag(World, 2);
        var impLiftSector = GameActions.GetSectorByTag(World, 3);

        liftSector.Floor.Z.Should().Be(64);
        liftSector.Ceiling.Z.Should().Be(128);

        doorSector.Floor.Z.Should().Be(32);
        doorSector.Ceiling.Z.Should().Be(32);

        impLiftSector.ActiveFloorMove.Should().BeNull();
        impLiftSector.Floor.Z.Should().Be(32);

        GameActions.TickWorld(World, () => { return !liftSector.IsMoving || !doorSector.IsMoving; }, () => { });

        var specials = World.SpecialManager.GetSpecials();
        specials.Count.Should().Be(2);

        var liftSpecial = (SectorMoveSpecial)specials.Single(x => x is SectorMoveSpecial special && special.Sector.Tag == 1);
        var doorSpecial = (SectorMoveSpecial)specials.Single(x => x is SectorMoveSpecial special && special.Sector.Tag == 2);

        liftSpecial.MoveDirection.Should().Be(MoveDirection.Down);
        liftSpecial.DestZ.Should().Be(0);

        doorSpecial.MoveDirection.Should().Be(MoveDirection.Up);
        doorSpecial.DestZ.Should().Be(124);

        // Imps attempt to trigger the lift with a non-repeat activation but both should fail because the previous actions were repeat.
        var imps = GameActions.GetEntities(World, "DoomImp");
        imps.Count.Should().Be(2);
        imps[0].Kill(null);
        GameActions.TickWorld(World, 35);
        impLiftSector.ActiveFloorMove.Should().BeNull();
        imps[1].Kill(null);
        GameActions.TickWorld(World, 35);
        impLiftSector.ActiveFloorMove.Should().BeNull();
    }

    [Fact(DisplayName = "A_LineEffect single activation clears")]
    public void LineEffectSingleActivationClears()
    {
        GameActions.GetEntity(World, "ZombieMan").Kill(null);

        // Single activation effects should reset so the next call can trigger the effect again.
        var impLiftSector = GameActions.GetSectorByTag(World, 3);
        impLiftSector.ActiveFloorMove.Should().BeNull();
        impLiftSector.Floor.Z.Should().Be(32);

        var imps = GameActions.GetEntities(World, "DoomImp");
        imps.Count.Should().Be(2);
        imps[0].Kill(null);
        GameActions.TickWorld(World, 35);
        impLiftSector.ActiveFloorMove.Should().NotBeNull();
        GameActions.RunSectorPlaneSpecial(World, impLiftSector);
        impLiftSector.ActiveFloorMove.Should().BeNull();

        imps[1].Kill(null);
        GameActions.TickWorld(World, 35);
        impLiftSector.ActiveFloorMove.Should().NotBeNull();
    }
}
