using BenchmarkDotNet.Attributes;
using Helion.Tests.Unit.GameAction;
using Helion.Util.RandomGenerators;
using Helion.World.Impl.SinglePlayer;
using System;

namespace BenchmarkSuite;

public class EntityTick
{
    private readonly SinglePlayerWorld World;

    public EntityTick()
    {
        World = WorldAllocator.LoadMap("Resources/idumea.zip", "idumea.wad", "MAP01", Guid.NewGuid().ToString(), (world) =>
        {
            world.SetRandom(new NoRandom());
        });
    }

    [Benchmark]
    public void TickEntities()
    {
        World.TickEntities();
    }
}
