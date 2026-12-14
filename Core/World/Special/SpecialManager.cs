using Helion.Geometry.Segments;
using Helion.Geometry.Vectors;
using Helion.Maps.Shared;
using Helion.Maps.Specials;
using Helion.Maps.Specials.Compatibility;
using Helion.Maps.Specials.Vanilla;
using Helion.Maps.Specials.ZDoom;
using Helion.Models;
using Helion.Resources;
using Helion.Resources.Definitions;
using Helion.Util;
using Helion.Util.Assertion;
using Helion.Util.Configs.Components;
using Helion.Util.Container;
using Helion.Util.RandomGenerators;
using Helion.World.Entities;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Players;
using Helion.World.Geometry.Lines;
using Helion.World.Geometry.Sectors;
using Helion.World.Geometry.Sides;
using Helion.World.Geometry.Walls;
using Helion.World.Physics;
using Helion.World.Special.SectorMovement;
using Helion.World.Special.Specials;
using Helion.World.Special.Switches;
using Helion.World.Static;
using Helion.World.Stats;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using static Helion.World.Entities.EntityManager;

namespace Helion.World.Special;

public sealed class SpecialManager : ITickable, IDisposable
{ 
    // Doom used speeds 1/8 of map unit, Helion uses map units so doom speeds have to be multiplied by 1/8
    public const double SpeedFactor = 0.125;
    public const double VisualScrollFactor = 0.015625;

    public const int MaxDest = 32000;
    public const int MinDest = -32000;

    public readonly Dictionary<int, Sector3D> Sectors3D = [];

    private readonly LinkedList<ISpecial> m_specials = new();
    private readonly List<ISectorSpecial> m_destroyedMoveSpecials = [];
    private readonly List<Sector> m_sectorList = [];
    private readonly List<(Sector, SectorPlane)> m_sectorPlanes = [];
    private readonly List<(Player, QuakeIntensity)> m_playerQuakes = [];
    private readonly List<Line> m_staticInitLines = new(128);
    private readonly Line m_dummyLine;
    private IRandom m_random;
    private WorldBase m_world;
    private DataCache m_dataCache;
    private TextureManager TextureManager => m_world.ArchiveCollection.TextureManager;

    public static SectorSoundData GetDoorSound(double speed, bool reverse = false)
    {
        // This speed is already translated into map units - 64 * 0.125 = 8
        if (speed >= 8)
            return reverse ? DoorFastSoundReverse : DoorFastSound;
        else
            return reverse ? DoorSlowSoundReverse : DoorSlowSound;
    }

    private static readonly SectorSoundData DoorFastSound = new(Constants.DoorOpenFastSound, Constants.DoorCloseFastSound, null);
    private static readonly SectorSoundData DoorFastSoundReverse = new(Constants.DoorCloseFastSound, Constants.DoorOpenFastSound, null);
    private static readonly SectorSoundData DoorSlowSound = new(Constants.DoorOpenSlowSound, Constants.DoorCloseSlowSound, null);
    private static readonly SectorSoundData DoorSlowSoundReverse = new(Constants.DoorCloseSlowSound, Constants.DoorOpenSlowSound, null);
    private static readonly SectorSoundData DefaultFloorSound = new(null, null, Constants.PlatStopSound, Constants.PlatMoveSound);
    private static readonly SectorSoundData DefaultCeilingSound = new(null, null, null, Constants.PlatMoveSound);
    private static readonly SectorSoundData LiftSound = new(Constants.PlatStartSound, Constants.PlatStartSound, Constants.PlatStopSound);
    private static readonly SectorSoundData PlatSound = new(null, Constants.PlatStartSound, Constants.PlatStopSound, Constants.PlatMoveSound);
    private static readonly SectorSoundData CrusherSoundNoRepeat = new(null, null, Constants.PlatStopSound, Constants.PlatMoveSound);
    private static readonly SectorSoundData CrusherSoundRepeat = new(null, null, null, Constants.PlatMoveSound);
    private static readonly SectorSoundData SilentCrusherSound = new(null, null, Constants.PlatStopSound);
    private static readonly SectorSoundData NoSound = new();
    private const int DefaultCrushLip = 8;
    private const double CrushReturnFactor = 0.5;

    public LinkedList<ISpecial> GetSpecials() => m_specials;

    public EventHandler<SectorPlane>? SectorMoveComplete;

    public SpecialManager(WorldBase world, IRandom random)
    {
        m_world = world;
        m_random = random;
        m_dataCache = m_world.DataCache;

        m_dummyLine = CreateDummyLine(new LineFlags(MapLineFlags.Doom(0)),
            new(ZDoomLineSpecialType.None, LineActivationType.Tag, LineSpecialCompatibility.Default), default, Sector.CreateDefault());
    }

    public static Line CreateDummyLine(LineFlags flags, LineSpecial special, SpecialArgs args, Sector sector)
    {
        var wall = new Wall(Constants.NoTextureIndex, WallLocation.Middle);
        var side = new Side(0, default, wall, wall, wall, sector);
        var seg = new Seg2D(Vec2D.Zero, Vec2D.One);
        return new Line(0, seg, side, null, flags, special, args);
    }

    public void UpdateTo(WorldBase world, IRandom random)
    {
        Clear();
        m_world = world;
        m_random = random;
        m_dataCache = m_world.DataCache;
    }

    public void Clear()
    {
        foreach (var special in m_specials)
            FreeSpecial(special);

        foreach (var special in m_destroyedMoveSpecials)
            FreeSpecial(special);

        m_specials.Clear();
        m_destroyedMoveSpecials.Clear();
    }

    private void FreeSpecial(ISpecial special)
    {
        if (special is SectorMoveSpecial move)
            m_dataCache.FreeSectorMoveSpecial(move);
        else if (special is LightChangeSpecial light)
            m_dataCache.FreeLightChangeSpecial(light);
        else if (special is SwitchChangeSpecial switchChange)
            m_dataCache.FreeSwitchChangeSpecial(switchChange);
    }

    public void Dispose()
    {
        Clear();
        GC.SuppressFinalize(this);
    }

    public void RegisterQuake(Player player, QuakeIntensity intensity)
    {
        m_playerQuakes.Add((player, intensity));
    }

    public Vec3D GetQuakeIntensity(Player player)
    {
        Vec3D amount = Vec3D.Zero;
        double largest = 0;
        for (int i = 0; i < m_playerQuakes.Count; i++)
        {
            (var p, var intensity) = m_playerQuakes[i];
            if (p == player && intensity.Intensity > largest)
            {
                amount = intensity.Amount;
                largest = intensity.Intensity;
            }
        }
        return amount;
    }

    public void GetSpecialModels(SpecialModelData data)
    {
        for (var node = m_specials.First; node != null; node = node.Next)
        {
            var special = node.Value;
            if (special is ScrollSpecial scroll)
                data.ScrollSpecials.Add(scroll.ToSpecialModel());
            else if (special is LightChangeSpecial lightChange)
                data.LightChangeSpecials.Add(lightChange.ToSpecialModel());
            else if (special is LightFireFlickerDoom fireFlickerDoom)
                data.LightFireFlickerDoomSpecials.Add(fireFlickerDoom.ToSpecialModel());
            else if (special is LightFlickerDoomSpecial lightFlickerDoom)
                data.LightFlickerDoomSpecials.Add(lightFlickerDoom.ToSpecialModel());
            else if (special is LightPulsateSpecial pulsate)
                data.LightPulsateSpecials.Add(pulsate.ToSpecialModel());
            else if (special is LightStrobeSpecial strobe)
                data.LightStrobeSpecials.Add(strobe.ToSpecialModel());
            else if (special is PushSpecial push)
                data.PushSpecials.Add(push.ToSpecialModel());
            else if (special is StairSpecial stair)
                data.StairSpecials.Add(stair.ToStairSpecialModel());
            else if (special is ElevatorSpecial elevator)
                data.ElevatorSpecials.Add(elevator.ToSpecialElevatorModel());
            else if (special is SwitchChangeSpecial switchChange)
                data.SwitchSpecials.Add(switchChange.ToSpecialModel());
            else if (special is SectorMoveSpecial move)
                data.MoveSpecials.Add(move.ToSpecialModel());
            else if (special is QuakeSpecial quake)
                data.QuakeSpecials.Add(quake.ToSpecialModel());
            else
                SpecialModelNotImplemented(special);
        }
    }

    [Conditional("DEBUG")]
    private static void SpecialModelNotImplemented(ISpecial special)
    {
        throw new Exception($"{special} doesn't implement model generation.");
    }

    public void AddSpecialModels(WorldModel worldModel, IEntityIdLookup entityIdLookup)
    {
        for (int i = 0; i < worldModel.MoveSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.MoveSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.ScrollSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.ScrollSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.LightChangeSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.LightChangeSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.LightFireFlickerDoomSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.LightFireFlickerDoomSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.LightFlickerDoomSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.LightFlickerDoomSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.LightPulsateSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.LightPulsateSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.LightStrobeSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.LightStrobeSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.PushSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.PushSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.StairSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.StairSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.ElevatorSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.ElevatorSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.SwitchSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.SwitchSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        for (int i = 0; i < worldModel.QuakeSpecials.Count; i++)
            AddSpecialNodeNotNull(worldModel.QuakeSpecials[i].ToWorldSpecial(m_world, entityIdLookup));

        // Kept for legacy purposes. Old versions used generic list.
        for (int i = 0; i < worldModel.Specials.Count; i++)
            AddSpecialNodeNotNull(worldModel.Specials[i].ToWorldSpecial(m_world, entityIdLookup));
    }

    private void AddSpecialNodeNotNull(ISpecial? special)
    {
        if (special != null)
            AddSpecial(special);
    }

    public void ResetInterpolation()
    {
        foreach (ISpecial special in m_specials)
            special.ResetInterpolation();

        for (int i = 0; i < m_destroyedMoveSpecials.Count; i++)
        {
            var sectorSpecial = m_destroyedMoveSpecials[i];
            sectorSpecial.ResetInterpolation();
            if (sectorSpecial is SectorMoveSpecial move)
                InvokeSectorMoveComplete(move);
        }
    }

    public bool AddActivatedLineSpecial(Entity activator, ZDoomLineSpecialType specialType, in SpecialArgs specialArgs, LineSpecialCompatibility? compat = null, bool resetActivation = true)
    {
        if (resetActivation)
            m_dummyLine.SetActivated(false);
        m_dummyLine.Args = specialArgs;
        m_dummyLine.Special.Set(specialType, LineActivationType.Tag, compat ?? LineSpecialCompatibility.Default);
        return TryAddActivatedLineSpecial(new(ActivationContext.CrossLine, activator, m_dummyLine, true));
    }

    public bool TryAddActivatedLineSpecial(in EntityActivateSpecial args)
    {
        if (args.ActivateLineSpecial == null || (args.ActivateLineSpecial.Activated && !args.ActivateLineSpecial.Flags.Repeat))
            return false;

        var special = args.ActivateLineSpecial.Special;
        bool specialActivateSuccess;

        if (special.IsSectorSpecial())
            specialActivateSuccess = HandleSectorLineSpecial(args, special);
        else
            specialActivateSuccess = HandleDefault(args, special, m_world);

        if (!specialActivateSuccess)
            return false;
        
        if (ShouldCreateSwitchSpecial(args))
        {
            var switchSpecial = GetExistingSwitchSpecial(args.ActivateLineSpecial);
            if (switchSpecial == null)
            {
                switchSpecial = m_dataCache.GetSwitchChangeSpecial(m_world, args.ActivateLineSpecial, GetSwitchType(args.ActivateLineSpecial.Special));
                if (switchSpecial.Tick() == SpecialTickStatus.Destroy)
                    FreeSpecial(switchSpecial);
                else
                    AddSpecial(switchSpecial);
            }
            else
            {
                switchSpecial.Toggle();
            }
        }

        args.ActivateLineSpecial.SetActivated(true);
        return true;
    }

    private SwitchChangeSpecial? GetExistingSwitchSpecial(Line line)
    {
        var node = m_specials.First;
        while (node != null)
        {
            if (node.Value is SwitchChangeSpecial switchChangeSpecial && switchChangeSpecial.Line.Id == line.Id)
            {
                switchChangeSpecial.ResetDelay();
                return switchChangeSpecial;
            }

            node = node.Next;
        }

        return null;
    }

    private bool ShouldCreateSwitchSpecial(in EntityActivateSpecial args)
    {
        if (args.ActivationContext == ActivationContext.CrossLine)
            return false;

        return SwitchManager.IsLineSwitch(m_world.ArchiveCollection, args.ActivateLineSpecial);
    }

    private static SwitchType GetSwitchType(LineSpecial lineSpecial)
    {
        if (lineSpecial.IsExitSpecial())
            return SwitchType.Exit;
        return SwitchType.Default;
    }

    public SectorMoveSpecial CreateFloorRaiseSpecialMatchTextureAndType(Sector sector, Line line, double amount, double speed)
    {
        TriggerSpecials.PlaneTransferChange(m_world, sector, line, SectorPlaneFace.Floor, PlaneTransferType.Trigger);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, sector.Floor.Z + amount,
            new SectorMoveData(SectorPlaneFace.Floor, MoveDirection.Up, MoveRepetition.None, speed, 0), DefaultFloorSound);
    }

    public SectorMoveSpecial CreateFloorRaiseSpecialMatchTexture(Sector sector, Line line, double amount, double speed)
    {
        TriggerSpecials.PlaneTransferChange(m_world, sector, line, SectorPlaneFace.Floor, PlaneTransferType.Trigger, transferSpecial: false);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, sector.Floor.Z + amount,
            new SectorMoveData(SectorPlaneFace.Floor, MoveDirection.Up, MoveRepetition.None, speed, 0), DefaultFloorSound);
    }

    public SectorMoveSpecial CreateFloorRaiseByTextureSpecial(Sector sector, double speed)
    {
        double destZ = sector.Floor.Z + sector.GetShortestTexture(TextureManager, true, m_world.Config.Compatibility);
        var moveData = new SectorMoveData(SectorPlaneFace.Floor, MoveDirection.Up, MoveRepetition.None, speed, 0);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, moveData, DefaultFloorSound);
    }

    public void Tick()
    {
        m_playerQuakes.Clear();

        if (m_destroyedMoveSpecials.Count > 0)
            FinalizeDestroyedMoveSpecials();

        if (m_world.WorldState == WorldState.Exit)
        {
            var node = m_specials.First;
            while (node != null)
            {
                var nextNode = node.Next;
                if (node.Value is SwitchChangeSpecial switchSpecial && node.Value.Tick() == SpecialTickStatus.Destroy)
                {
                    FreeSpecial(switchSpecial);
                    RemoveSpecialNode(node);
                }

                node = nextNode;
            }
        }
        else
        {
            LinkedListNode<ISpecial>? node = m_specials.First;
            LinkedListNode<ISpecial>? nextNode;
            while (node != null)
            {
                nextNode = node.Next;
                if (node.Value.Tick() == SpecialTickStatus.Destroy)
                {
                    var special = node.Value;
                    if (special is ISectorSpecial sectorSpecial)
                        m_destroyedMoveSpecials.Add(sectorSpecial);

                    special.Destroy();
                    RemoveSpecialNode(node);

                    if (special is SwitchChangeSpecial switchSpecial)
                        FreeSpecial(switchSpecial);
                }

                node = nextNode;
            }
        }
    }

    private void FinalizeDestroyedMoveSpecials()
    {
        for (int i = 0; i < m_destroyedMoveSpecials.Count; i++)
        {
            var sectorSpecial = m_destroyedMoveSpecials[i];
            sectorSpecial.FinalizeDestroy();
            if (sectorSpecial.GetType() == typeof(LightChangeSpecial))
                FreeSpecial(sectorSpecial);
        }

        // Only invoke after all specials have been destroyed on this tick. Otherwise interpolation values can be off
        for (int i = 0; i < m_destroyedMoveSpecials.Count; i++)
        {
            var sectorSpecial = m_destroyedMoveSpecials[i];
            if (sectorSpecial is not SectorMoveSpecial moveSpecial)
                continue;

            if (!sectorSpecial.MultiSector)
            {
                InvokeSectorMoveComplete(moveSpecial);
                FreeSpecial(moveSpecial);
                continue;
            }

            sectorSpecial.GetSectors(m_sectorPlanes);

            foreach ((Sector sector, SectorPlane plane) in m_sectorPlanes)
            {
                moveSpecial.Sector = sector;
                moveSpecial.SectorPlane = plane;
                InvokeSectorMoveComplete(moveSpecial);
            }

            m_sectorPlanes.Clear();
        }

        m_destroyedMoveSpecials.Clear();
    }

    private void InvokeSectorMoveComplete(SectorMoveSpecial moveSpecial)
    {
        Assert.Precondition(moveSpecial.SectorPlane != null, "SectorMoveSpecial was null. Most likely was released to DataCache before invoking.");
        if (moveSpecial.SectorPlane != null)
            SectorMoveComplete?.Invoke(this, moveSpecial.SectorPlane);
    }

    public SectorMoveSpecial AddDelayedSpecial(SectorMoveSpecial special, int delayTics)
    {
        special.SetDelayTics(delayTics);
        AddSpecial(special);
        return special;
    }

    public void AddSpecial(ISpecial special)
    {
        if (special.SectorBaseSpecialType == SectorBaseSpecialType.ScrollPlane && special is ScrollSpecial scrollSpecial &&
            scrollSpecial.SectorPlane != null && (scrollSpecial.Options & ScrollPlaneOptions.Textures) != 0)
        {
            StaticDataApplier.SetSectorDynamic(m_world, scrollSpecial.SectorPlane.Sector, 
                scrollSpecial.SectorPlane.Facing.ToSectorPlanes(), SectorDynamic.Scroll);
        }

        m_specials.AddLast(m_world.DataCache.GetSpecialNode(special));
    }

    public ISpecial? FindSpecialBySector(Sector sector)
    {
        var node = m_specials.First;
        while (node != null)
        {
            if (node.Value is SectorSpecialBase sectorSpecial && sectorSpecial.Sector.Id == sector.Id)
                return sectorSpecial;
            else if (node.Value is SectorMoveSpecial moveSpecial && moveSpecial.Sector.Id == sector.Id)
                return moveSpecial;

            node = node.Next;
        }

        return null;
    }

    public ScrollSpecial? FindLineScrollSpecial(Line line)
    {
        var node = m_specials.First;
        while (node != null)
        {
            if (node.Value is ScrollSpecial scrollSpecial && scrollSpecial.Line != null && scrollSpecial.Line.Id == line.Id)
                return scrollSpecial;

            node = node.Next;
        }

        return null;
    }

    public bool RemoveSpecial(ISpecial special)
    {
        var node = m_specials.Find(special);
        if (node == null)
            return false;

        RemoveSpecialNode(node);

        if (special is ISectorSpecial sectorSpecial)
        {
            m_destroyedMoveSpecials.Add(sectorSpecial);
            sectorSpecial.Sector.ClearActiveMoveSpecial();
        }

        return true;
    }

    public SectorMoveSpecial CreateLiftSpecial(Sector sector, double speed, int delay, SectorDest dest = SectorDest.LowestAdjacentFloor, int lip = 0,
        bool liftSound = true)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Floor, dest) + lip;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, new SectorMoveData(SectorPlaneFace.Floor,
            MoveDirection.Down, MoveRepetition.DelayReturn, speed, delay), liftSound ? LiftSound : PlatSound);
    }

    public SectorMoveSpecial CreateDoorOpenStaySpecial(Sector sector, double speed, int lightTag = 0)
    {
        return CreateDoorOpenCloseSpecial(sector, speed, 0, lightTag);
    }

    private SectorMoveSpecial CreateDoorOpenCloseSpecial(Sector sector, double speed, int delay, int lightTag = 0)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Ceiling, SectorDest.LowestAdjacentCeiling) - VanillaConstants.DoorDestOffset;
        var spec = m_dataCache.GetEmptySectorMoveSpecial();
        spec.IsDoor = true;
        spec.Set(m_world, sector, sector.Floor.Z, destZ,
              new SectorMoveData(SectorPlaneFace.Ceiling, MoveDirection.Up, delay > 0 ? MoveRepetition.DelayReturn : MoveRepetition.None, speed, delay,
                flags: SectorMoveFlags.Door, lightTag: lightTag), GetDoorSound(speed));
        return spec;
    }

    public SectorMoveSpecial CreateDoorCloseOpenSpecial(Sector sector, double speed, int delay, int lightTag = 0)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Ceiling, SectorDest.Floor);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, destZ, new SectorMoveData(SectorPlaneFace.Ceiling,
            MoveDirection.Down, delay > 0 ? MoveRepetition.DelayReturn : MoveRepetition.None, speed, delay,
            flags: SectorMoveFlags.Door, lightTag: lightTag), GetDoorSound(speed, true));
    }

    public SectorMoveSpecial CreateDoorCloseSpecial(Sector sector, double speed, int lightTag = 0)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Ceiling, SectorDest.Floor);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, destZ, new SectorMoveData(SectorPlaneFace.Ceiling,
            MoveDirection.Down, MoveRepetition.None, speed, 0, 
            flags: SectorMoveFlags.Door, lightTag: lightTag), GetDoorSound(speed, true));
    }

    public SectorMoveSpecial CreateFloorLowerSpecial(Sector sector, SectorDest sectorDest, double speed, int adjust = 0, LineSpecialCompatibility? compat = null)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Floor, sectorDest);
        // Oof, ZDoom
        if (compat?.IsVanilla == false)
            destZ += adjust - 128;
        else if (adjust != 0)
            destZ = destZ + adjust - 128;

        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, new SectorMoveData(SectorPlaneFace.Floor,
            MoveDirection.Down, MoveRepetition.None, speed, 0), DefaultFloorSound);
    }

    public SectorMoveSpecial CreateFloorLowerSpecial(Sector sector, double amount, double speed)
    {
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, sector.Floor.Z - amount, new SectorMoveData(SectorPlaneFace.Floor,
            MoveDirection.Down, MoveRepetition.None, speed, 0), DefaultFloorSound);
    }

    public SectorMoveSpecial CreateFloorLowerSpecialChangeTextureAndType(Sector sector, SectorDest sectorDest, double speed)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Floor, sectorDest);
        TriggerSpecials.GetNumericModelChange(m_world, sector, SectorPlaneFace.Floor, destZ, sectorDest,
            out var changes);

        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, new SectorMoveData(SectorPlaneFace.Floor,
            MoveDirection.Down, MoveRepetition.None, speed, 0, floorChangeTextureHandle: changes.Texture,
            damageSpecial: changes.DamageSpecial, sectorEffect: changes.SectorEffect, killEffect: changes.KillEffect),
            DefaultFloorSound);
    }

    public SectorMoveSpecial CreatePlaneSpecial(Sector sector, SectorPlaneFace planeType, Line line, MoveDirection start, SectorDest sectorDest,
        double amount, double speed, ZDoomGenericFlags flags)
    {
        double startZ = planeType == SectorPlaneFace.Floor ? sector.Floor.Z : sector.Ceiling.Z;
        double destZ;
        if (sectorDest == SectorDest.None)
            destZ = startZ + amount;
        else
            destZ = GetDestZ(sector, planeType, sectorDest, start);

        // Ugh... why
        if (start == MoveDirection.Down && sectorDest == SectorDest.HighestAdjacentFloor)
            destZ -= amount;

        TriggerChanges triggerChanges = new();
        CrushData? crush = null;

        if ((flags & ZDoomGenericFlags.CopyTxAndSpecial) != 0)
        {
            if ((flags & ZDoomGenericFlags.TriggerNumericModel) != 0)
            {
                if (TriggerSpecials.GetNumericModelChange(m_world, sector, planeType, destZ, sectorDest, out var changes))
                    triggerChanges = changes;
            }
            else
            {
                triggerChanges = new TriggerChanges(line, planeType);
            }

            ZDoomGenericFlags changeFlags = flags & ZDoomGenericFlags.CopyTxAndSpecial;
            if (changeFlags == ZDoomGenericFlags.CopyTxRemoveSpecial || triggerChanges.DamageSpecial == null)
                triggerChanges.DamageSpecial = SectorDamageSpecial.CreateNoDamage(m_world, sector);
            else if (changeFlags == ZDoomGenericFlags.CopyTx)
                triggerChanges.DamageSpecial = null;
        }

        if ((flags & ZDoomGenericFlags.Crush) != 0)
            crush = planeType == SectorPlaneFace.Floor ? CrushData.BoomDefaultFloor : CrushData.BoomDefaultCeiling;

        return m_dataCache.GetSectorMoveSpecial(m_world, sector, startZ, destZ, new SectorMoveData(planeType,
            start, MoveRepetition.None, speed, 0, crush: crush,
            floorChangeTextureHandle: planeType == SectorPlaneFace.Floor ? triggerChanges.Texture : null,
            ceilingChangeTextureHandle: planeType == SectorPlaneFace.Ceiling ? triggerChanges.Texture : null,
            damageSpecial: triggerChanges.DamageSpecial,
            sectorEffect: triggerChanges.SectorEffect,
            killEffect: triggerChanges.KillEffect),
            planeType == SectorPlaneFace.Floor ? DefaultFloorSound : DefaultCeilingSound);
    }

    public SectorMoveSpecial CreateFloorRaiseSpecial(Sector sector, SectorDest sectorDest, double speed)
    {
        // There is a single type that raises to lowest adjacent ceiling
        // Need to include this sector's height in the check so the floor doesn't run through the ceiling
        double destZ = GetDestZ(sector, SectorPlaneFace.Floor, sectorDest);
        //double destZ = GetDestZ(sector, SectorPlaneFace.Floor, sectorDest, sectorDest == SectorDest.LowestAdjacentCeiling);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, new SectorMoveData(SectorPlaneFace.Floor,
            MoveDirection.Up, MoveRepetition.None, speed, 0), DefaultFloorSound);
    }

    public SectorMoveSpecial CreateFloorRaiseSpecial(Sector sector, double amount, double speed, int? floorChangeTexture = null, bool clearDamage = false)
    {
        SectorMoveFlags flags = clearDamage ? SectorMoveFlags.ClearDamage : SectorMoveFlags.None;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, sector.Floor.Z + amount, new SectorMoveData(SectorPlaneFace.Floor,
            MoveDirection.Up, MoveRepetition.None, speed, 0, floorChangeTextureHandle: floorChangeTexture, flags: flags), DefaultFloorSound);
    }

    public SectorMoveSpecial CreateCeilingLowerSpecial(Sector sector, SectorDest sectorDest, double speed)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Ceiling, sectorDest);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, destZ, new SectorMoveData(SectorPlaneFace.Ceiling,
            MoveDirection.Down, MoveRepetition.None, speed, 0), DefaultCeilingSound);
    }

    public SectorMoveSpecial CreateCeilingLowerSpecial(Sector sector, int amount, double speed)
    {
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, sector.Ceiling.Z - amount, new SectorMoveData(SectorPlaneFace.Ceiling,
            MoveDirection.Down, MoveRepetition.None, speed, 0), DefaultCeilingSound);
    }

    public SectorMoveSpecial CreateCeilingRaiseSpecial(Sector sector, SectorDest sectorDest, double speed)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Ceiling, sectorDest);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, destZ, new SectorMoveData(SectorPlaneFace.Ceiling,
            MoveDirection.Up, MoveRepetition.None, speed, 0), DefaultCeilingSound);
    }

    public SectorMoveSpecial CreateCeilingRaiseSpecial(Sector sector, int amount, double speed)
    {
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, sector.Ceiling.Z + amount, new SectorMoveData(SectorPlaneFace.Ceiling,
            MoveDirection.Up, MoveRepetition.None, speed, 0), DefaultCeilingSound);
    }

    public SectorMoveSpecial CreatePerpetualMovingFloorSpecial(Sector sector, double speed, int delay, int lip)
    {
        double lowZ = GetDestZ(sector, SectorPlaneFace.Floor, SectorDest.LowestAdjacentFloor);
        double highZ = GetDestZ(sector, SectorPlaneFace.Floor, SectorDest.HighestAdjacentFloor);
        if (lowZ > sector.Floor.Z)
            lowZ = sector.Floor.Z;
        if (highZ < sector.Floor.Z)
            highZ = sector.Floor.Z;

        lowZ += lip;
        if (lowZ > highZ)
            lowZ = highZ;

        int value = m_world.Random.NextByte() & 1;
        MoveDirection dir = value == 0 ? MoveDirection.Up : MoveDirection.Down;
        double startZ, destZ;
        if (dir == MoveDirection.Down)
        {
            destZ = lowZ;
            startZ = highZ;
        }
        else
        {
            destZ = highZ;
            startZ = lowZ;
        }

        return m_dataCache.GetSectorMoveSpecial(m_world, sector, startZ, destZ, new SectorMoveData(SectorPlaneFace.Floor,
            dir, MoveRepetition.Perpetual, speed, delay), LiftSound);
    }

    public ISpecial CreateSectorMoveSpecial(Sector sector, SectorPlane plane, SectorPlaneFace moveType, double speed, double destZ, int negative)
    {
        if (negative > 0)
            destZ = -destZ;

        MoveDirection dir = destZ > plane.Z ? MoveDirection.Up : MoveDirection.Down;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, plane.Z, destZ, new SectorMoveData(moveType,
            dir, MoveRepetition.None, speed, 0), DefaultFloorSound);
    }

    public ISpecial CreateStairSpecial(Sector sector, double speed, int height, int delay, bool crush)
    {
        var spec = m_dataCache.GetStairSpecial();
        spec.Set(m_world, sector, speed, height, delay, crush, MoveDirection.Up, -1, false);
        return spec;
    }

    public void InitSectors3D()
    {
        var sectors3D = new List<Sector3D>();
        var counts = new Dictionary<int, int>();
        foreach (var line in m_world.Lines)
        {
            if (line.Special.LineSpecialType == ZDoomLineSpecialType.SectorSet3DFloor || line.Special.LineSpecialType == ZDoomLineSpecialType.TransferLight)
                SetSector3DFloor(line, sectors3D, counts);
        }

        WorldStatic.Sector3D = sectors3D.Count > 0;
        WorldStatic.InfinitelyTallThings = !WorldStatic.Sector3D && WorldStatic.InfinitelyTallThings;
        if (sectors3D.Count == 0)
            return;

        foreach ((var sectorId, var count) in counts)
        {
            var sector = m_world.Sectors[sectorId];
            sector.Sectors3D = new Sector3D[count];
        }

        sectors3D.Sort(SortBySectorId);
        int lastSectorId = -1;
        int index = 0;
        for (int i = 0; i < sectors3D.Count; i++)
        {
            var sector3D = sectors3D[i];
            var sector = m_world.Sectors[sector3D.ParentSectorId];

            Sectors3D[sector3D.SectorId] = sector3D;

            if (sector.Id != lastSectorId)
            {
                lastSectorId = sector.Id;
                index = 0;
            }

            if (sector.Sectors3D.Length > index)
                sector.Sectors3D[index] = sector3D;
            index++;
        }
    }

    private int SortBySectorId(Sector3D x, Sector3D y)
    {
        return x.ParentSectorId.CompareTo(y.ParentSectorId);
    }

    public void StartInitSpecials(LevelStats levelStats, bool flagsOnly)
    {
        if (flagsOnly)
        {
            foreach (var line in m_world.Lines)
            {
                if (line.Special != null && (line.Flags.Activations & LineActivations.LevelStart) != 0)
                    HandleLineInitSpecialFlag(line);
            }
        }
        else
        {
            var definitions = m_world.ArchiveCollection.Definitions;
            definitions.ClearLevelSectorColorMaps();

            foreach (var line in m_world.Lines)
            {
                if (line.Special != null && (line.Flags.Activations & LineActivations.LevelStart) != 0)
                    HandleLineInitSpecial(line);

                if (line.Special != null && line.Special.LineSpecialType == ZDoomLineSpecialType.SectorSetColor)
                    definitions.GetOrCreateLevelSectorColormap(new((byte)line.Args.Arg1, (byte)line.Args.Arg2, (byte)line.Args.Arg3));
            }

            // These are deferred so the scroll specials are generated and attached to correctly setup sky scrolling.
            foreach(var line in m_staticInitLines)
                SetStaticInit(line);

            m_staticInitLines.Clear();

            for (int i = 0; i < m_world.Sectors.Count; i++)
            {
                var sector = m_world.Sectors[i];
                if (sector.Secret)
                    levelStats.TotalSecrets++;
                HandleSectorSpecial(sector);

                if (sector.LightColor.m_value > 0)
                    sector.SetColorMap(definitions.GetOrCreateLevelSectorColormap(sector.LightColor));
            }
        }
    }

    // This is currently just for the id24 offset and rotate since it needs to set the FlatTransformMethod.
    // Prevents the method from needing to be serialized and keeps saves backwards compatible.
    private void HandleLineInitSpecialFlag(Line line)
    {
        switch (line.Special.LineSpecialType)
        {
            case ZDoomLineSpecialType.OffsetThenRotateByLineDirection:
                FlagTransform(line);
                break;
        }
    }

    private void HandleLineInitSpecial(Line line)
    {
        switch (line.Special.LineSpecialType)
        {
            case ZDoomLineSpecialType.ScrollTextureLeft:
                CreateLineScroll(line, new(line.Args.Arg0 * VisualScrollFactor, 0.0), (ZDoomLineScroll)line.Args.Arg1, false);
                break;
            case ZDoomLineSpecialType.ScrollTextureRight:
                CreateLineScroll(line, new(line.Args.Arg0 * -VisualScrollFactor, 0.0), (ZDoomLineScroll)line.Args.Arg1, false);
                break;
            case ZDoomLineSpecialType.ScrollTextureLeftBothSides:
                CreateLineScroll(line, new(line.Args.Arg0 * VisualScrollFactor, 0.0), (ZDoomLineScroll)line.Args.Arg1, true);
                break;
            case ZDoomLineSpecialType.ScrollTextureRightBothSides:
                CreateLineScroll(line, new(line.Args.Arg0 * -VisualScrollFactor, 0.0), (ZDoomLineScroll)line.Args.Arg1, true);
                break;
            case ZDoomLineSpecialType.ScrollTextureUp:
                CreateLineScroll(line, new(0.0, line.Args.Arg0 * VisualScrollFactor), (ZDoomLineScroll)line.Args.Arg1, false);
                break;
            case ZDoomLineSpecialType.ScrollTextureDown:
                CreateLineScroll(line, new(0.0, line.Args.Arg0 * -VisualScrollFactor), (ZDoomLineScroll)line.Args.Arg1, false);
                break;
            case ZDoomLineSpecialType.ScrollUsingTextureOffsets:
                CreateLineScroll(line, new(-line.Front.Offset.X, line.Front.Offset.Y), ZDoomLineScroll.All, false);
                break;
            case ZDoomLineSpecialType.ScrollTextureModel:
                CreateScrollTextureModel(line, false);
                break;
            case ZDoomLineSpecialType.ScrollTextureModelBothSides:
                CreateScrollTextureModel(line, true);
                break;
            case ZDoomLineSpecialType.TransferFloorLight:
                SetFloorLight(line);
                break;
            case ZDoomLineSpecialType.TransferCeilingLight:
                SetCeilingLight(line);
                break;
            case ZDoomLineSpecialType.ScrollFloor:
                CreateScrollPlane(line, SectorPlaneFace.Floor);
                break;
            case ZDoomLineSpecialType.ScrollCeiling:
                CreateScrollPlane(line, SectorPlaneFace.Ceiling);
                break;
            case ZDoomLineSpecialType.SectorSetWind:
                CreatePushSpecial(PushType.Wind, line);
                break;
            case ZDoomLineSpecialType.SectorSetCurrent:
                CreatePushSpecial(PushType.Current, line);
                break;
            case ZDoomLineSpecialType.PointPushSetForce:
                CreatePushSpecial(PushType.Push, line);
                break;
            case ZDoomLineSpecialType.SectorSetFriction:
                SetSectorFriction(line);
                break;
            case ZDoomLineSpecialType.TranslucentLine:
                SetTranslucentLine(line, line.Args.Arg0, line.Args.Arg1);
                break;
            case ZDoomLineSpecialType.StaticInit:
                m_staticInitLines.Add(line);
                break;
            case ZDoomLineSpecialType.TransferHeights:
                SetTransferHeights(line);
                break;
            case ZDoomLineSpecialType.OffsetPlaneByLineDirection:
                SetSectorPlaneOffsetAndRotation(line, true, false);
                break;
            case ZDoomLineSpecialType.RotatePlaneByLineDirection:
                SetSectorPlaneOffsetAndRotation(line, false, true);
                break;
            case ZDoomLineSpecialType.OffsetThenRotateByLineDirection:
                SetSectorPlaneOffsetAndRotation(line, true, true);
                break;
            case ZDoomLineSpecialType.SetSectorColorMap:
                SetSectorColorMap(line, true);
                break;
            case ZDoomLineSpecialType.LineIdentify:
                SetLineId(line);
                break;
            case ZDoomLineSpecialType.SectorSetLink:
                if (line.Args.Arg0 == 0)
                    SectorSetLink(line);
                break;
        }
    }

    private bool SectorSetLink(Line specialLine)
    {
        var sectors = m_world.FindBySectorTag(specialLine.Args.Arg1);
        var controlSector = specialLine.Front.Sector;

        if (specialLine.Args.Arg0 != 0)
        {
            var controlSectors = m_world.FindBySectorTag(specialLine.Args.Arg0);
            if (controlSectors.Count == 0)
                return false;
            controlSector = controlSectors[0];
        }

        var planeFace = specialLine.Args.Arg2 == 0 ? SectorPlaneFace.Floor : SectorPlaneFace.Ceiling;
        var flags = (SectorLinkFlags)specialLine.Args.Arg3;
        var success = false;

        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors[i];
            if (controlSector.AddOrUpdateSectorLink(new(sector, flags), planeFace))
                success = true;
        }

        return success;
    }

    private void SetLineId(Line line)
    {
        m_world.SetLineId(line, line.Args.Arg0);
    }

    private void SetSector3DFloor(Line specialLine, List<Sector3D> sectors3D, Dictionary<int, int> counts)
    {
        var sectors = GetSectorsFromSpecialLine(specialLine);
        var sectorFlags = SectorFlags3D.None;
        var type = (ZDoom3DFloorType)(specialLine.Args.Arg1 & 0x3);
        var flags = (ZDoom3DFloorFlags)specialLine.Args.Arg2;
        var alpha = specialLine.Args.Arg3 / 255f;
        var lightFlags = SectorLightFlags3D.None;

        switch(type)
        {
            case ZDoom3DFloorType.Solid:
                sectorFlags |= SectorFlags3D.Solid;
                break;
            case ZDoom3DFloorType.Swimmable:
                sectorFlags |= SectorFlags3D.Swim | SectorFlags3D.RenderInside;
                break;
            case ZDoom3DFloorType.NonSolid:
                break;
        }

        if ((specialLine.Args.Arg1 & (int)ZDoom3DFloorFlagsForType.RenderInside) != 0)
            sectorFlags |= SectorFlags3D.RenderInside;
        if ((specialLine.Args.Arg1 & (int)ZDoom3DFloorFlagsForType.VisibilityInvert) != 0)
            sectorFlags |= SectorFlags3D.SightInvert;
        if ((specialLine.Args.Arg1 & (int)ZDoom3DFloorFlagsForType.ShootabilityInvert) != 0)
            sectorFlags |= SectorFlags3D.ShootInvert;

        sectorFlags |= (SectorFlags3D)((int)flags * 128 & ((int)SectorFlags3D.NoRender - 1));

        if (specialLine.Special.LineSpecialType == ZDoomLineSpecialType.TransferLight)
        {
            lightFlags = (SectorLightFlags3D)specialLine.Args.Arg1 + 1;
            sectorFlags = SectorFlags3D.NoRender | SectorFlags3D.LightTransfer | SectorFlags3D.NoViewFade;
            alpha = 1;
        }

        var frontSector = specialLine.Front.Sector;
        int taggedSectorIndex = 0;
        if (frontSector.TaggedSectors3D.Length == 0)
        {
            frontSector.TaggedSectors3D = new Sector3D[sectors.Count];
        }
        else
        {
            taggedSectorIndex = frontSector.TaggedSectors3D.Length;
            var newSectors = new Sector3D[taggedSectorIndex + sectors.Count];
            Array.Copy(frontSector.TaggedSectors3D, newSectors, taggedSectorIndex);
            frontSector.TaggedSectors3D = newSectors;
        }

        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            var sector3d = new Sector3D(m_world, sector.Id, sector, frontSector, specialLine.Front, sectorFlags, lightFlags, alpha);
            sectors3D.Add(sector3d);
            frontSector.TaggedSectors3D[taggedSectorIndex++] = sector3d;
            if (counts.TryGetValue(sector.Id, out var count))
                counts[sector.Id] = ++count;
            else
                counts[sector.Id] = 1;
        }
    }

    private void CreateLineScroll(Line line, in Vec2D speed, ZDoomLineScroll lineScroll, bool bothSides)
    {
        if (bothSides)
            lineScroll |= ZDoomLineScroll.BothSides;
        else
            lineScroll &= ~ZDoomLineScroll.BothSides;

        AddSpecial(new ScrollSpecial(line, speed, lineScroll));
    }

    private void SetSectorColorMap(Line line, bool fromFront)
    {
        var colormap = fromFront ? line.Front.Colormaps?.Upper : line.Front.Colormaps?.Lower;
        var sectors = GetSectorsFromSpecialLine(line);
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            m_world.SetSectorColorMap(sector, colormap);
        }
    }

    private void SetSectorRotation(Sector sector, double floorAngle, double ceilingAngle)
    {
        m_world.SetSectorPlaneAngle(sector.Floor, floorAngle);
        m_world.SetSectorPlaneAngle(sector.Ceiling, ceilingAngle);
    }

    private void SetSectorPlaneOffsetAndRotation(Line line, bool offset, bool rotate)
    {
        SectorPlanes planes = (SectorPlanes)line.Args.Arg1;
        var sectors = GetSectorsFromSpecialLine(line);
        var rotation = rotate ? -line.GetAngle() : 0;
        var offsetAmount = line.Segment.Delta;
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            if ((planes & SectorPlanes.Floor) != 0)
            {
                if (rotate)
                {
                    sector.DataChanges |= SectorDataTypes.Rotate;
                    sector.Floor.RenderOffsets.Rotate += rotation;
                    sector.Floor.FlatTransformMethod = FlatTransformMethod.OffsetThenRotate;
                }

                if (offset)
                    SetPlaneOffset(sector, sector.Floor, offsetAmount);
            }
            if ((planes & SectorPlanes.Ceiling) != 0)
            {
                if (rotate)
                {
                    sector.DataChanges |= SectorDataTypes.Rotate;
                    sector.Ceiling.RenderOffsets.Rotate += rotation;
                    sector.Ceiling.FlatTransformMethod = FlatTransformMethod.OffsetThenRotate;
                }

                if (offset)
                    SetPlaneOffset(sector, sector.Ceiling, offsetAmount);
            }
        }
    }

    private void FlagTransform(Line line)
    {
        SectorPlanes planes = (SectorPlanes)line.Args.Arg1;
        var sectors = GetSectorsFromSpecialLine(line);
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            if ((planes & SectorPlanes.Floor) != 0)
                sector.Floor.FlatTransformMethod = FlatTransformMethod.OffsetThenRotate;
            if ((planes & SectorPlanes.Ceiling) != 0)
                sector.Ceiling.FlatTransformMethod = FlatTransformMethod.OffsetThenRotate;
        }
    }


    private static void SetPlaneOffset(Sector sector, SectorPlane plane, Vec2D offset)
    {
        sector.DataChanges |= SectorDataTypes.Offset;
        offset = new(-offset.X, offset.Y);
        plane.RenderOffsets.Offset += offset;
        plane.RenderOffsets.LastOffset += offset;
    }

    private void SetTransferHeights(Line line)
    {
        var front = line.Front;
        var sectors = GetSectorsFromSpecialLine(line, SectorTagOptions.IncludeZero);
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            sector.SetTransferHeights(front.Sector, front.Colormaps?.Upper, front.Colormaps?.Middle, front.Colormaps?.Lower);
        }
    }

    // Constants and logic from WinMBF.
    // Credit to Lee Killough et al.
    private void SetSectorFriction(Line line)
    {
        var sectors = GetSectorsFromSpecialLine(line, SectorTagOptions.IncludeZero);
        var length = line.Args.Arg1 == 0 ? line.GetLength() : line.Args.Arg1;
        var setFlag = line.Args.Arg1 != 0;

        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            sector.SetFriction(Math.Clamp((0x1EB8 * length / 0x80 + 0xD000) / 65536.0, 0.0, 1.0));

            if (setFlag)
            {
                sector.SectorEffect |= SectorEffect.Friction;
                sector.DataChanges |= SectorDataTypes.SectorEffect;
            }

            WorldStatic.SectorFriction = true;
        }
    }

    private void CreatePushSpecial(PushType type, Line line)
    {
        var sectors = GetSectorsFromSpecialLine(line, SectorTagOptions.IncludeZero);
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            Entity? pusher = null;
            if (type == PushType.Push)
            {
                pusher = GetPusher(sector);
                if (pusher == null)
                    continue;
            }

            var pushFactor = GetPushFactor(line);
            if (pusher != null && pusher.Definition.EditorId == (int)EditorId.PointPuller)
                pushFactor *= -1;

            AddSpecial(new PushSpecial(type, m_world, sector, pushFactor, pusher));
        }
    }

    private static Entity? GetPusher(Sector sector)
    {
        LinkableNode<Entity>? node = sector.Entities.Head;
        while (node != null)
        {
            Entity entity = node.Value;
            if (entity.Definition.EditorId == (int)EditorId.PointPusher || entity.Definition.EditorId == (int)EditorId.PointPuller)
                return entity;
            node = node.Next;
        }

        return null;
    }

    private static Vec2D GetPushFactor(Line line)
    {
        if (line.Args.Arg3 != 0)
            return line.Segment.Delta;
        
        // Arg2 = angle, Arg1 = amount
        return Vec2D.UnitCircle(line.Args.Arg2) * line.Args.Arg1;
    }

    private void SetStaticInit(Line line)
    {
        if (line.Front.Upper.TextureHandle == Constants.NoTextureIndex)
            return;

        if (line.Args.Arg1 == (int)ZDoomStaticInit.Sky)
        {
            ISkyOffset skyOffset = line.Front.ScrollData == null ? new SkyStaticOffset(line.Front) : new SkyTransferOffset(line.Front);
            var options = line.Args.Arg2 != 0 ? SkyOptions.Flip : SkyOptions.None;
            options |= SkyOptions.SkyTransfer;
            foreach (Sector sector in m_world.FindBySectorTag(line.Args.Arg0))
                sector.SetSkyTexture(line.Front.Upper.TextureHandle, options, skyOffset, m_world.Gametick);
        }
    }

    private void SetTranslucentLine(Line line, int lineId, int translucency)
    {
        float alpha = translucency / 255.0f;
        if (lineId == Line.NoLineId)
        {
            line.SetAlpha(alpha, false);
        }
        else
        {
            IEnumerable<Line> lines = m_world.FindByLineId(lineId);
            foreach (Line setLine in lines)
                setLine.SetAlpha(alpha, false);
        }
    }

    private void CreateScrollTextureModel(Line setLine, bool bothSides)
    {
        IEnumerable<Line> lines = m_world.FindByLineId(setLine.Args.Arg0);
        ZDoomScroll flags = (ZDoomScroll)setLine.Args.Arg1;

        Sector? changeScroll = null;
        if ((flags & ZDoomScroll.Accelerative) != 0 || (flags & ZDoomScroll.Displacement) != 0)
            changeScroll = setLine.Front.Sector;

        var lineScroll = bothSides ? ZDoomLineScroll.BothSides : ZDoomLineScroll.All;
        foreach (Line line in lines)
        {
            if (line.Id == setLine.Id)
                continue;

            ScrollSpeeds speeds;
            if ((flags & ZDoomScroll.LineOffset) != 0)
                speeds = GetScrollOffsetSpeedsFromLine(setLine, flags);
            else
                speeds = ScrollUtil.GetScrollLineSpeed(setLine, line);

            if (!speeds.ScrollSpeed.HasValue)
                continue;

            AddSpecial(new ScrollSpecial(line, speeds.ScrollSpeed.Value,
                lineScroll, accelSector: changeScroll, scrollFlags: flags));
        }
    }

    private static ScrollSpeeds GetScrollOffsetSpeedsFromLine(Line setLine, ZDoomScroll flags)
    {
        if (flags == ZDoomScroll.None)
            return new ScrollSpeeds() { ScrollSpeed = Vec2D.Zero };

        if ((flags & ZDoomScroll.Accelerative) != 0 || (flags & ZDoomScroll.Displacement) != 0)
            return new ScrollSpeeds() { ScrollSpeed = new(-setLine.Front.Offset.X / 8.0, setLine.Front.Offset.Y / 8.0) };

        // TODO why is this backwards
        return new ScrollSpeeds() { ScrollSpeed = new(-setLine.Front.Offset.X / 8.0, setLine.Front.Offset.Y / 8.0) };
    }

    private void CreateScrollPlane(Line line, SectorPlaneFace planeType)
    {
        var sectors = GetSectorsFromSpecialLine(line, SectorTagOptions.IncludeZero);
        var flags = (ZDoomScroll)line.Args.Arg1;
        var scrollType = ZDoomPlaneScrollType.Scroll;
        if (planeType == SectorPlaneFace.Floor)
            scrollType = (ZDoomPlaneScrollType)line.Args.Arg2;

        var speeds = ScrollUtil.GetScrollLineSpeed(line, flags, scrollType);
        Sector? changeScroll = null;

        if ((flags & ZDoomScroll.Accelerative) != 0 || (flags & ZDoomScroll.Displacement) != 0)
            changeScroll = line.Front.Sector;

        var replace = (flags & ZDoomScroll.Replace) != 0;
        var carryOptions = m_world.UseAverageScrollCarry() ? ScrollPlaneOptions.AverageCarryVelocity : 0;

        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            var sectorPlane = sector.GetSectorPlane(planeType);

            if (speeds.ScrollSpeed.HasValue)
            {
                if (!replace || !FindAndSetScroller(sectorPlane, ScrollPlaneOptions.Textures, speeds.ScrollSpeed.Value))
                {
                    AddSpecial(new ScrollSpecial(ScrollPlaneOptions.Textures | carryOptions, sectorPlane, speeds.ScrollSpeed.Value, changeScroll, flags));
                }
            }
            else if(replace)
            {                
                FindAndSetScroller(sectorPlane, ScrollPlaneOptions.Textures, Vec2D.Zero);
            }

            if (planeType == SectorPlaneFace.Ceiling)
                continue;

            if (speeds.CarrySpeed.HasValue)
            {
                if (!replace || !FindAndSetScroller(sectorPlane, ScrollPlaneOptions.CarryAllObjects, speeds.CarrySpeed.Value))
                    AddSpecial(new ScrollSpecial(ScrollPlaneOptions.CarryAllObjects | carryOptions, sectorPlane, speeds.CarrySpeed.Value, changeScroll, flags));
            }
            else if(replace)
            {                
                FindAndSetScroller(sectorPlane, ScrollPlaneOptions.CarryAllObjects, Vec2D.Zero);
            }
        }
    }

    private bool FindAndSetScroller(SectorPlane sectorPlane, ScrollPlaneOptions options, in Vec2D speed)
    {
        foreach (var spec in m_specials)
        {
            if (spec is not ScrollSpecial scrollSpecial || scrollSpecial.SectorPlane != sectorPlane)
                continue;

            if ((scrollSpecial.Options & options) != 0)
            {
                scrollSpecial.Speed = speed;
                return true;
            }
        }

        return false;
    }

    private void HandleSectorSpecial(Sector sector)
    {
        switch (sector.SectorSpecialType)
        {
            case ZDoomSectorSpecialType.LightFlickerDoom:
                AddSpecial(new LightFlickerDoomSpecial(m_world, sector, m_random, sector.GetMinLightLevelNeighbor(), sector.LightLevel));
                break;

            case ZDoomSectorSpecialType.LightStrobeFastDoom:
                AddSpecial(new LightStrobeSpecial(m_world, sector, m_random, sector.GetMinLightLevelNeighbor(), sector.LightLevel, VanillaConstants.BrightTime, VanillaConstants.FastDarkTime, false));
                break;

            case ZDoomSectorSpecialType.LightStrobeSlowDoom:
                AddSpecial(new LightStrobeSpecial(m_world, sector, m_random, sector.GetMinLightLevelNeighbor(), sector.LightLevel, VanillaConstants.BrightTime, VanillaConstants.SlowDarkTime, false));
                break;

            case ZDoomSectorSpecialType.LightStrobeHurtDoom:
                AddSpecial(new LightStrobeSpecial(m_world, sector, m_random, sector.GetMinLightLevelNeighbor(), sector.LightLevel, VanillaConstants.BrightTime, VanillaConstants.SlowDarkTime, false));
                break;

            case ZDoomSectorSpecialType.LightGlow:
                AddSpecial(new LightPulsateSpecial(m_world, sector, sector.GetMinLightLevelNeighbor()));
                break;

            case ZDoomSectorSpecialType.LightStrobeSlowSync:
                AddSpecial(new LightStrobeSpecial(m_world, sector, m_random, sector.GetMinLightLevelNeighbor(), sector.LightLevel, VanillaConstants.BrightTime, VanillaConstants.SlowDarkTime, true));
                break;

            case ZDoomSectorSpecialType.LightStrobeFastSync:
                AddSpecial(new LightStrobeSpecial(m_world, sector, m_random, sector.GetMinLightLevelNeighbor(), sector.LightLevel, VanillaConstants.BrightTime, VanillaConstants.FastDarkTime, true));
                break;

            case ZDoomSectorSpecialType.SectorDoorClose30Seconds:
                AddDelayedSpecial(CreateDoorCloseSpecial(sector, VanillaConstants.DoorSlowSpeed * SpeedFactor), 35 * 30);
                break;

            case ZDoomSectorSpecialType.DoorRaiseIn5Minutes:
                AddDelayedSpecial(CreateDoorOpenCloseSpecial(sector, VanillaConstants.DoorSlowSpeed * SpeedFactor, VanillaConstants.DoorDelay), 35 * 60 * 5);
                break;

            case ZDoomSectorSpecialType.LightFireFlicker:
                AddSpecial(new LightFireFlickerDoom(m_world, sector, m_random, sector.GetMinLightLevelNeighbor()));
                break;
        }

        switch (sector.SectorSpecialType)
        {
            case ZDoomSectorSpecialType.DamageNukage:
            case ZDoomSectorSpecialType.DamageHellslime:
                m_world.SetSectorDamageSpecial(sector, new SectorDamageSpecial(m_world, sector, GetDamageAmount(sector.SectorSpecialType)));
                break;
            case ZDoomSectorSpecialType.LightStrobeHurtDoom:
            case ZDoomSectorSpecialType.DamageSuperHell:
                m_world.SetSectorDamageSpecial(sector, new SectorDamageSpecial(m_world, sector, GetDamageAmount(sector.SectorSpecialType), 5));
                break;
            case ZDoomSectorSpecialType.DamageEnd:
                m_world.SetSectorDamageSpecial(sector, new SectorDamageEndSpecial(m_world, sector, GetDamageAmount(sector.SectorSpecialType)));
                break;
        }

        if (sector.DamageAmount > 0)
            m_world.SetSectorDamageSpecial(sector, new SectorDamageSpecial(m_world, sector, sector.DamageAmount, sector.DamageLeakiness, sector.DamageInterval));

        if (sector.KillEffect != InstantKillEffect.None)
            m_world.SetSectorDamageSpecial(sector, new SectorDamageSpecial(m_world, sector, sector.KillEffect));
    }

    private static int GetDamageAmount(ZDoomSectorSpecialType type)
    {
        switch (type)
        {
            case ZDoomSectorSpecialType.DamageNukage:
                return 5;
            case ZDoomSectorSpecialType.DamageHellslime:
                return 10;
            case ZDoomSectorSpecialType.LightStrobeHurtDoom:
            case ZDoomSectorSpecialType.DamageEnd:
            case ZDoomSectorSpecialType.DamageSuperHell:
                return 20;
        }

        return 0;
    }

    private bool HandleDefault(in EntityActivateSpecial args, LineSpecial special, WorldBase world)
    {
        var line = args.ActivateLineSpecial;

        if (special.IsLineTransform())
            return HandleLineTransform(args, special, world);

        switch (special.LineSpecialType)
        {
            case ZDoomLineSpecialType.Teleport:
                return new TeleportSpecial(args.Entity, args.ActivateLineSpecial, world, line.Args.Arg0, line.Args.Arg1, TeleportSpecial.GetTeleportFog(args.ActivateLineSpecial)).Teleport();

            case ZDoomLineSpecialType.TeleportNoFog:
                return new TeleportSpecial(args.Entity, args.ActivateLineSpecial, world, line.Args.Arg0, line.Args.Arg2, TeleportSpecial.GetTeleportFog(args.ActivateLineSpecial),
                    (TeleportType)line.Args.Arg1, line.Args.Arg3 == 1 ? TeleportOptions.KeepHeight : TeleportOptions.None).Teleport();

            case ZDoomLineSpecialType.TeleportOther:
                return ActionSpecials.TeleportOther(world, line.Args);

            case ZDoomLineSpecialType.TeleportLine:
                return new TeleportSpecial(args.Entity, args.ActivateLineSpecial, world, line.Args.Arg1, TeleportFog.None, TeleportType.BoomFixed, line.Args.Arg2 != 0).Teleport();

            case ZDoomLineSpecialType.TeleportNoStop:
                return new TeleportSpecial(args.Entity, args.ActivateLineSpecial, world, line.Args.Arg0, line.Args.Arg1, TeleportSpecial.GetTeleportFog(args.ActivateLineSpecial), options: TeleportOptions.KeepMomentum).Teleport();

            case ZDoomLineSpecialType.TeleportGroup:
                return ActionSpecials.TeleportGroup(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.TeleportInSector:
                return ActionSpecials.TeleportInSector(world, line.Args);

            case ZDoomLineSpecialType.ExitNormal:
                ActionSpecials.ExitNormal(m_world, args.ActivateLineSpecial.Args);
                return true;

            case ZDoomLineSpecialType.ExitSecret:
                ActionSpecials.ExitSecret(m_world, args.ActivateLineSpecial.Args);
                return true;

            case ZDoomLineSpecialType.ExitResetInventory:
                m_world.ExitLevel(ExitLevelArgs.NextMap(LevelChangeFlags.ResetInventory));
                return true;

            case ZDoomLineSpecialType.ExitSecretResetInventory:
                m_world.ExitLevel(ExitLevelArgs.NextSecretMap(LevelChangeFlags.ResetInventory));
                return true;

            case ZDoomLineSpecialType.TeleportNewMap:
                ActionSpecials.TeleportNewMap(m_world, args.ActivateLineSpecial.Args);
                break;

            case ZDoomLineSpecialType.TeleportEndGame:
                ActionSpecials.TeleportEndGame(m_world);
                break;

            case ZDoomLineSpecialType.SetSectorColorMap:
                SetSectorColorMap(args.ActivateLineSpecial, args.FromFront);
                return true;

            case ZDoomLineSpecialType.ChangeMusic:
                ChangeMusic(args);
                return true;

            case ZDoomLineSpecialType.ThingSpawn:
                return ActionSpecials.ThingSpawn(m_world, line.Args, teleportFog: true);

            case ZDoomLineSpecialType.ThingSpawnNoFog:
                return ActionSpecials.ThingSpawn(m_world, line.Args, teleportFog: false);

            case ZDoomLineSpecialType.ThingSpawnFacing:
                return ActionSpecials.ThingSpawnFacing(m_world, line.Args);

            case ZDoomLineSpecialType.ThingProjectile:
                return ActionSpecials.ThingProjectile(m_world, line.Args, gravity: false);

            case ZDoomLineSpecialType.ThingProjectileGravity:
                return ActionSpecials.ThingProjectile(m_world, line.Args, gravity: true);

            case ZDoomLineSpecialType.ThingProjectileAim:
                return ActionSpecials.ThingProjectileAimed(args.Entity, m_world, line.Args);

            case ZDoomLineSpecialType.ThingIdRemove:
                return ActionSpecials.ThingRemove(m_world, line.Args);

            case ZDoomLineSpecialType.ThingDestroy:
                return ActionSpecials.ThingDestroy(m_world, line.Args);

            case ZDoomLineSpecialType.SectorSetColor:
                return ActionSpecials.SectorSetColor(m_world, line.Args);

            case ZDoomLineSpecialType.SectorSetFade:
                return ActionSpecials.SectorSetFade(m_world, line.Args);

            case ZDoomLineSpecialType.NoiseAlert:
                return ActionSpecials.NoiseAlert(args.Entity, m_world, line.Args);

            case ZDoomLineSpecialType.ThingActivate:
                return ActionSpecials.ThingActivate(args.Entity, m_world, line.Args);

            case ZDoomLineSpecialType.ThingDeActivate:
                return ActionSpecials.ThingDeactivate(args.Entity, m_world, line.Args);

            case ZDoomLineSpecialType.HealThing:
                return ActionSpecials.HealThing(args.Entity, m_world, line.Args);

            case ZDoomLineSpecialType.ThingHate:
                return ActionSpecials.ThingHate(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ThingRaise:
                return ActionSpecials.ThingRaise(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ThingStop:
                return ActionSpecials.ThingStop(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ThingDamageTid:
                return ActionSpecials.ThingDamageTid(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ThingMove:
                return ActionSpecials.ThingMove(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ThrustThingZ:
                return ActionSpecials.ThingThrustZ(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ThingChangeTid:
                return ActionSpecials.ThingChangeTid(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ThingSetSpecial:
                return ActionSpecials.ThingSetSpecial(args.Entity, world, line.Args);

            case ZDoomLineSpecialType.ScriptRun:
                return ActionSpecials.ScriptExecute(args.Entity, args.ActivateLineSpecial, args.FromFront, world, line.Args);

            case ZDoomLineSpecialType.ScriptRunForced:
                return ActionSpecials.ScriptExecuteForced(args.Entity, args.ActivateLineSpecial, args.FromFront, world, line.Args);

            case ZDoomLineSpecialType.ScriptStop:
                return ActionSpecials.ScriptStop(args.Entity, args.ActivateLineSpecial, args.FromFront, world, line.Args);

            case ZDoomLineSpecialType.ScriptKill:
                return ActionSpecials.ScriptKill(args.Entity, args.ActivateLineSpecial, args.FromFront, world, line.Args);

            case ZDoomLineSpecialType.ScriptWithKey:
                return ActionSpecials.ScriptExecuteWithKey(args.Entity, args.ActivateLineSpecial, args.FromFront, world, line.Args, true);

            case ZDoomLineSpecialType.ScriptRunWithResult:
                return ActionSpecials.ScriptExecuteWithResult(args.Entity, args.ActivateLineSpecial, args.FromFront, world, line.Args);

            case ZDoomLineSpecialType.ScriptLockedDoorExecute:
                return ActionSpecials.ScriptExecuteWithKey(args.Entity, args.ActivateLineSpecial, args.FromFront, world, line.Args, false);

            case ZDoomLineSpecialType.RadiusQuake:
                return ActionSpecials.RadiusQuake(args.Entity, world, line.Args);
        }

        return false;
    }

    private static bool HandleLineTransform(in EntityActivateSpecial args, LineSpecial special, WorldBase world)
    {
        var activatedLine = args.ActivateLineSpecial;
        if (activatedLine.Args.Arg0 == 0)
            return false;

        var lines = world.FindByLineId(activatedLine.Args.Arg0);

        foreach (var line in lines)
        {
            switch (special.LineSpecialType)
            {
                case ZDoomLineSpecialType.LineSetBlocking:
                    world.SetLineBlockFlags(line.Id, (ZDoomLineBlockFlags)activatedLine.Args.Arg1, (ZDoomLineBlockFlags)activatedLine.Args.Arg2);
                    return true;
            }
        }

        return false;
    }

    private void ChangeMusic(in EntityActivateSpecial args)
    {
        var music = args.FromFront ? args.ActivateLineSpecial.MusicChangeFront : args.ActivateLineSpecial.MusicChangeBack;
        var musicFlags = (MusicFlags)args.ActivateLineSpecial.Args.Arg0;
        if (music == null && (musicFlags & MusicFlags.ResetToDefault) == 0)
            return;

        if (music == null)
        {
            music = m_world.MapInfo.Music;
            musicFlags |= MusicFlags.Loop;
        }

        m_world.PlayLevelMusic(music, musicFlags);
    }

    private bool HandleSectorLineSpecial(in EntityActivateSpecial args, LineSpecial special)
    {
        bool success = false;

        var sectors = GetSectorsFromSpecialLine(args.ActivateLineSpecial);
        var lineSpecial = args.ActivateLineSpecial.Special;
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            if (lineSpecial.IsSectorStopLight())
            {
                if (StopSectorLightSpecials(sector))
                    success = true;
            }
            else if (lineSpecial.IsSectorStopMove() && sector.IsMoving)
            {
                if (StopSectorMoveSpecials(lineSpecial, sector))
                    success = true;
            }
            else if (CheckUseActiveMoveSpecial(args, special, sector))
            {
                success = true;
            }
            else if (lineSpecial.IsSectorMove() || lineSpecial.IsSectorLight())
            {
                if (ResumeActiveMoveSpecial(lineSpecial, sector))
                {
                    success = true;
                    continue;
                }

                if (!CanActivateSectorSpecial(special, sector))
                    continue;

                if ((sector.DataChanges & SectorDataTypes.MovementLocked) == 0 && CreateSectorSpecial(args, special, sector))
                    success = true;
            }
            else
            {
                if (special.IsSectorFloorTrigger())
                {
                    if (CreateSectorTriggerSpecial(args, special, sector))
                        success = true;
                }
                else if (special.IsSectorTransform() || special.IsPlaneScroller())
                {
                    if (CreateSectorTransformSpecial(args, special, sector))
                        success = true;
                }
            }
        }

        return success;
    }

    private bool CanActivateSectorSpecial(LineSpecial special, Sector sector)
    {
        if (m_world.Config.Compatibility.VanillaSectorPhysics.Value.ToBool())
            return !sector.IsMoving;

        if (sector.ActiveCeilingMove != null && special.IsCeilingMove())
            return false;

        if (sector.ActiveFloorMove != null && special.IsFloorMove())
            return false;

        return true;
    }

    private static bool ResumeActiveMoveSpecial(LineSpecial lineSpecial, Sector sector)
    {
        // TODO missing a check?
        if (!lineSpecial.IsSectorMove() || !lineSpecial.CanPause())
            return false;

        bool success = false;
        if (sector.ActiveCeilingMove != null && sector.ActiveCeilingMove.IsPaused)
        {
            sector.ActiveCeilingMove.Resume();
            success = true;
        }
        if (sector.ActiveFloorMove != null && sector.ActiveFloorMove.IsPaused)
        {
            sector.ActiveFloorMove.Resume();
            success = true;
        }

        return success;
    }

    private static bool CheckUseActiveMoveSpecial(in EntityActivateSpecial args, LineSpecial lineSpecial, Sector sector)
    {
        if (!lineSpecial.CanActivateDuringSectorMovement(args, sector))
            return false;

        bool success = false;
        if (sector.ActiveCeilingMove != null && sector.ActiveCeilingMove.Use(args.Entity))
            success = true;
        if (sector.ActiveFloorMove != null && sector.ActiveFloorMove.Use(args.Entity))
            success = true;

        return success;
    }

    private bool CreateSectorTriggerSpecial(in EntityActivateSpecial args, LineSpecial special, Sector sector)
    {
        Line line = args.ActivateLineSpecial;

        switch (special.LineSpecialType)
        {
            case ZDoomLineSpecialType.FloorTransferNumeric:
                TriggerSpecials.PlaneTransferChange(m_world, sector, line, SectorPlaneFace.Floor, PlaneTransferType.Numeric);
                return true;

            case ZDoomLineSpecialType.FloorTransferTrigger:
                TriggerSpecials.PlaneTransferChange(m_world, sector, line, SectorPlaneFace.Floor, PlaneTransferType.Trigger);
                return true;
        }

        return false;
    }

    private bool StopSectorLightSpecials(Sector sector)
    {
        bool success = false;
        LinkedListNode<ISpecial>? specNode = m_specials.First;
        LinkedListNode<ISpecial>? nextNode;
        while (specNode != null)
        {
            success = true;
            nextNode = specNode.Next;
            ISpecial spec = specNode.Value;
            if (spec.SectorBaseSpecialType == SectorBaseSpecialType.Light && spec is ISectorSpecial sectorSpecial &&
                sectorSpecial.Sector == sector)
            {
                sector.ClearActiveMoveSpecial();
                m_destroyedMoveSpecials.Add((ISectorSpecial)specNode.Value);
                RemoveSpecialNode(specNode);
            }

            specNode = nextNode;
        }

        return success;
    }

    private bool StopSectorMoveSpecials(LineSpecial lineSpecial, Sector sector)
    {
        bool success = false;
        LinkedListNode<ISpecial>? specNode = m_specials.First;
        LinkedListNode<ISpecial>? nextNode;
        while (specNode != null)
        {
            nextNode = specNode.Next;
            ISpecial spec = specNode.Value;
            if (spec.SectorBaseSpecialType == SectorBaseSpecialType.Move && spec is SectorMoveSpecial sectorMoveSpecial &&
                sectorMoveSpecial.Sector == sector && IsSectorMoveSpecialMatch(lineSpecial, sectorMoveSpecial))
            {
                if (lineSpecial.CanPause())
                {
                    if (!sectorMoveSpecial.IsPaused)
                    {
                        success = true;
                        sectorMoveSpecial.Pause();
                    }
                }
                else
                {
                    success = true;
                    sector.ClearActiveMoveSpecial();
                    RemoveSpecialNode(specNode);
                    m_destroyedMoveSpecials.Add(sectorMoveSpecial);
                }
            }

            specNode = nextNode;
        }

        return success;
    }

    private static bool IsSectorMoveSpecialMatch(LineSpecial lineSpec, SectorMoveSpecial spec)
    {
        ref var data = ref spec.MoveData;

        return lineSpec.LineSpecialType switch
        {
            ZDoomLineSpecialType.CeilingCrushStop => data.Crush != null && data.SectorMoveType == SectorPlaneFace.Ceiling,
            ZDoomLineSpecialType.FloorCrushStop => data.Crush != null && data.SectorMoveType == SectorPlaneFace.Floor,
            ZDoomLineSpecialType.PlatStop => data.Crush == null && data.MoveRepetition == MoveRepetition.Perpetual && data.SectorMoveType == SectorPlaneFace.Floor,
            _ => false,
        };
    }

    private bool CreateSectorTransformSpecial(in EntityActivateSpecial args, LineSpecial special, Sector sector)
    {
        var line = args.ActivateLineSpecial;
        switch (special.LineSpecialType)
        {
            case ZDoomLineSpecialType.SectorSetRotation:
                SetSectorRotation(sector, MathHelper.ToRadians(line.Args.Arg1), MathHelper.ToRadians(line.Args.Arg2));
                return true;

            case ZDoomLineSpecialType.SectorSetFloorPanning:
                SetSectorPlaneOffset(sector.Floor, line.Args.Arg1, line.Args.Arg2, line.Args.Arg3, line.Args.Arg4);
                return true;

            case ZDoomLineSpecialType.SectorSetCeilingPanning:
                SetSectorPlaneOffset(sector.Ceiling, line.Args.Arg1, line.Args.Arg2, line.Args.Arg3, line.Args.Arg4);
                return true;

            case ZDoomLineSpecialType.SectorSetFloorScale:
                SetSectorPlaneScale(sector.Floor, line.Args.Arg1, line.Args.Arg2, line.Args.Arg3, line.Args.Arg4);
                return true;

            case ZDoomLineSpecialType.SectorSetCeilingScale:
                SetSectorPlaneScale(sector.Ceiling, line.Args.Arg1, line.Args.Arg2, line.Args.Arg3, line.Args.Arg4);
                return true;

            case ZDoomLineSpecialType.SectorSetGravity:
                SetSectorGravity(sector, line.Args.Arg1, line.Args.Arg2);
                return true;

            case ZDoomLineSpecialType.SectorSetDamage:
                SetSectorDamage(sector, line.Args.Arg1, line.Args.Arg2, line.Args.Arg3, line.Args.Arg4);
                return true;

            case ZDoomLineSpecialType.ScrollFloor:
                CreateScrollPlane(line, SectorPlaneFace.Floor);
                return true;

            case ZDoomLineSpecialType.ScrollCeiling:
                CreateScrollPlane(line, SectorPlaneFace.Ceiling);
                return true;

            case ZDoomLineSpecialType.SectorSetFriction:
                SetSectorFriction(line);
                break;

            case ZDoomLineSpecialType.SectorSetLink:
                return SectorSetLink(line);
        }

        return false;
    }

    private bool CreateSectorSpecial(in EntityActivateSpecial args, LineSpecial special, Sector sector)
    {
        var line = args.ActivateLineSpecial;
        switch (special.LineSpecialType)
        {
            case ZDoomLineSpecialType.FloorDonut:
                HandleFloorDonut(args.ActivateLineSpecial, sector);
                return true;

            case ZDoomLineSpecialType.FloorAndCeilingLowerRaise:
                // This is a lazy hack and not really correct. Should be wrapped in one special.
                return CreateFloorAndCeilingLowerRaise(sector, line.Args.Arg1 * SpeedFactor, line.Args.Arg2 * SpeedFactor, line.Args.Arg3);

            default:
                bool success = CreateSingleSectorSpecial(args.ActivateLineSpecial, special, sector, out ISpecial? sectorSpecial);
                if (sectorSpecial != null)
                    AddSpecial(sectorSpecial);
                return success;
        }
    }

    public bool CreateSingleSectorSpecial(Line line, LineSpecial special, Sector sector, out ISpecial? sectorSpecial)
    {
        switch (special.LineSpecialType)
        {
            case ZDoomLineSpecialType.DoorGeneric:
                sectorSpecial = CreateGenericDoorSpecial(sector, line);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.GenericLift:
                sectorSpecial = CreateGenericLiftSpecial(sector, line);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.GenericFloor:
                sectorSpecial = CreateGenericPlaneSpecial(sector, line, SectorPlaneFace.Floor);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.GenericCeiling:
                sectorSpecial = CreateGenericPlaneSpecial(sector, line, SectorPlaneFace.Ceiling);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.GenericCrusher:
                sectorSpecial = CreateGenericCrusherSpecial(sector, line);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.StairsGeneric:
                sectorSpecial = CreateGenericStairsSpecial(sector, line);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.DoorOpenClose:
                sectorSpecial = CreateDoorOpenCloseSpecial(sector, line.SpeedArg * SpeedFactor, line.DelayArg);
                return true;

            case ZDoomLineSpecialType.DoorOpenStay:
                sectorSpecial = CreateDoorOpenStaySpecial(sector, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.DoorClose:
                sectorSpecial = CreateDoorCloseSpecial(sector, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.DoorCloseWaitOpen:
                sectorSpecial = CreateDoorCloseOpenSpecial(sector, line.SpeedArg * SpeedFactor, line.DelayArg);
                return true;

            case ZDoomLineSpecialType.DoorLockedRaise:
                sectorSpecial = CreateDoorOpenCloseSpecial(sector, line.SpeedArg * SpeedFactor, line.DelayArg);
                return true;

            case ZDoomLineSpecialType.LiftDownWaitUpStay:
                sectorSpecial = CreateLiftSpecial(sector, line.SpeedArg * SpeedFactor, line.DelayArg, lip: 8);
                return true;

            case ZDoomLineSpecialType.FloorLowerToLowest:
                sectorSpecial = CreateFloorLowerSpecial(sector, SectorDest.LowestAdjacentFloor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorLowerToHighest:
                sectorSpecial = CreateFloorLowerSpecial(sector, SectorDest.HighestAdjacentFloor, line.SpeedArg * SpeedFactor, line.Args.Arg2, line.Special.LineSpecialCompatibility);
                return true;

            case ZDoomLineSpecialType.FloorLowerToNearest:
                sectorSpecial = CreateFloorLowerSpecial(sector, SectorDest.NextLowestFloor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorLowerByValue:
                sectorSpecial = CreateFloorLowerSpecial(sector, line.AmountArg, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorLowerByValueTimes8:
                sectorSpecial = CreateFloorLowerSpecial(sector, line.AmountArg * 8, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorRaiseToLowest:
                sectorSpecial = CreateFloorRaiseSpecial(sector, SectorDest.LowestAdjacentFloor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorRaiseToHighest:
                sectorSpecial = CreateFloorRaiseSpecial(sector, SectorDest.HighestAdjacentFloor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorRaiseToLowestCeiling:
                sectorSpecial = CreateFloorRaiseSpecial(sector, SectorDest.LowestAdjacentCeiling, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorRaiseToNearest:
                sectorSpecial = CreateFloorRaiseSpecial(sector, SectorDest.NextHighestFloor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorRaiseByValue:
                sectorSpecial = CreateFloorRaiseSpecial(sector, line.AmountArg, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorRaiseByValueTimes8:
                sectorSpecial = CreateFloorRaiseSpecial(sector, line.AmountArg * 8, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorMoveToValue:
                sectorSpecial = CreateSectorMoveSpecial(sector, sector.Floor, SectorPlaneFace.Floor, line.SpeedArg * SpeedFactor,
                    line.AmountArg, line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.FloorMoveToValueTimes8:
                sectorSpecial = CreateSectorMoveSpecial(sector, sector.Floor, SectorPlaneFace.Floor, line.SpeedArg * SpeedFactor,
                    line.AmountArg * 8, line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.CeilingLowerToLowest:
                sectorSpecial = CreateCeilingLowerSpecial(sector, SectorDest.LowestAdjacentCeiling, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingLowerToHighestFloor:
                sectorSpecial = CreateCeilingLowerSpecial(sector, SectorDest.HighestAdjacentFloor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingLowerToFloor:
                sectorSpecial = CreateCeilingLowerSpecial(sector, SectorDest.Floor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingLowerByValue:
                sectorSpecial = CreateCeilingLowerSpecial(sector, line.AmountArg, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingLowerByValueTimes8:
                sectorSpecial = CreateCeilingLowerSpecial(sector, line.AmountArg * 8, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingRaiseToNearest:
                sectorSpecial = CreateCeilingRaiseSpecial(sector, SectorDest.LowestAdjacentCeiling, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingRaiseByValue:
                sectorSpecial = CreateCeilingRaiseSpecial(sector, line.AmountArg, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingRaiseByValueTimes8:
                sectorSpecial = CreateCeilingRaiseSpecial(sector, line.AmountArg * 8, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingMoveToValue:
                sectorSpecial = CreateSectorMoveSpecial(sector, sector.Ceiling, SectorPlaneFace.Ceiling, line.SpeedArg * SpeedFactor,
                    line.AmountArg, line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.CeilingMoveToValueTimes8:
                sectorSpecial = CreateSectorMoveSpecial(sector, sector.Ceiling, SectorPlaneFace.Ceiling, line.SpeedArg * SpeedFactor,
                    line.AmountArg * 8, line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.PlatPerpetualRaiseLip:
                sectorSpecial = CreatePerpetualMovingFloorSpecial(sector, line.SpeedArg * SpeedFactor, line.DelayArg, line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.PlatDownWaitUpStayLip:
                sectorSpecial = CreateLiftSpecial(sector, line.SpeedArg * SpeedFactor, line.DelayArg,
                    lip: line.Args.Arg3, liftSound: line.Args.Arg4 == 0);
                return true;

            case ZDoomLineSpecialType.LiftPerpetual:
                sectorSpecial = CreatePerpetualMovingFloorSpecial(sector, line.SpeedArg * SpeedFactor, line.DelayArg, 8);
                return true;

            case ZDoomLineSpecialType.StairsBuildUpDoom:
                sectorSpecial = CreateStairSpecial(sector, line.SpeedArg * SpeedFactor, line.Args.Arg2, line.Args.Arg3, false);
                return true;

            case ZDoomLineSpecialType.StairsBuildUpDoomCrush:
                sectorSpecial = CreateStairSpecial(sector, line.SpeedArg * SpeedFactor, line.Args.Arg2, line.Args.Arg3, true);
                return true;

            case ZDoomLineSpecialType.CeilingCrushAndRaiseDist:
                sectorSpecial = CreateCeilingCrusherSpecial(sector, line.Args.Arg1, line.Args.Arg2 * SpeedFactor, line.Args.Arg3, (ZDoomCrushMode)line.Args.Arg4);
                return true;

            case ZDoomLineSpecialType.CeilingCrushRaiseAndLower:
                sectorSpecial = CreateCeilingCrusherSpecial(sector, line.Args.Arg1 * SpeedFactor, new CrushData((ZDoomCrushMode)line.Args.Arg3, line.Args.Arg2, CrushReturnFactor));
                return true;

            case ZDoomLineSpecialType.CeilingCrushStayDown:
                sectorSpecial = CreateCeilingCrusherSpecial(sector, line.Args.Arg1 * SpeedFactor, new CrushData((ZDoomCrushMode)line.Args.Arg3, line.Args.Arg2),
                    MoveRepetition.None);
                return true;

            case ZDoomLineSpecialType.CeilingCrushRaiseSilent:
                sectorSpecial = CreateCeilingCrusherSpecial(sector, line.Args.Arg1 * SpeedFactor, new CrushData((ZDoomCrushMode)line.Args.Arg4, line.Args.Arg3),
                    silent: true);
                return true;

            case ZDoomLineSpecialType.FloorRaiseAndCrushDoom:
                sectorSpecial = CreateFloorCrusherSpecial(sector, line.Args.Arg1 * SpeedFactor, line.Args.Arg2, (ZDoomCrushMode)line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.FloorRaiseCrush:
                sectorSpecial = CreateFloorCrusherSpecial(sector, line.Args.Arg1 * SpeedFactor, line.Args.Arg2, (ZDoomCrushMode)line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.CeilingCrushStop:
                break;

            case ZDoomLineSpecialType.FloorRaiseByValueTxTy:
                sectorSpecial = CreateFloorRaiseSpecialMatchTextureAndType(sector, line, line.AmountArg, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.FloorLowerToLowestTxTy:
                sectorSpecial = CreateFloorLowerSpecialChangeTextureAndType(sector, SectorDest.LowestAdjacentFloor, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.PlatUpValueStayTx:
                sectorSpecial = CreateFloorRaiseSpecialMatchTexture(sector, line, line.AmountArg, line.SpeedArg * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.PlatRaiseAndStay:
                sectorSpecial = CreateRaisePlatTxSpecial(sector, line, line.Args.Arg1 * SpeedFactor, line.Args.Arg2);
                return true;

            case ZDoomLineSpecialType.LightChangeToValue:
                sectorSpecial = CreateLightChangeSpecial(sector, line.Args.Arg1);
                return true;

            case ZDoomLineSpecialType.LightFadeToValue:
                sectorSpecial = CreateLightChangeSpecial(sector, line.Args.Arg1, line.Args.Arg2);
                return true;

            case ZDoomLineSpecialType.LightRaiseByValue:
                sectorSpecial = CreateLightAddSpecial(sector, line.Args.Arg1);
                return true;

            case ZDoomLineSpecialType.LightLowerByValue:
                sectorSpecial = CreateLightAddSpecial(sector, -line.Args.Arg1);
                return true;

            case ZDoomLineSpecialType.LightGlow:
                sectorSpecial = CreateLightChangeSpecial(sector, line.Args.Arg2, line.Args.Arg1, line.Args.Arg3);
                return true;

            case ZDoomLineSpecialType.LightFlicker:
                sectorSpecial = new LightFlickerDoomSpecial(m_world, sector, m_world.Random, (short)line.Args.Arg2, (short)line.Args.Arg1);
                return true;

            case ZDoomLineSpecialType.LightStrobe:
                sectorSpecial = new LightStrobeSpecial(m_world, sector, m_world.Random, (short)line.Args.Arg2, (short)line.Args.Arg1, line.Args.Arg3, line.Args.Arg4, false);
                return true;

            case ZDoomLineSpecialType.LightStrobeDoom:
                sectorSpecial = new LightStrobeSpecial(m_world, sector, m_random, sector.GetMinLightLevelNeighbor(), sector.LightLevel, line.Args.Arg1, line.Args.Arg2, false);
                return true;

            case ZDoomLineSpecialType.LightMinNeighbor:
                sectorSpecial = CreateLightChangeSpecial(sector, sector.GetMinLightLevelNeighbor());
                return true;

            case ZDoomLineSpecialType.LightMaxNeighbor:
                sectorSpecial = CreateLightChangeSpecial(sector, sector.GetMaxLightLevelNeighbor());
                return true;

            case ZDoomLineSpecialType.FloorRaiseByTexture:
                sectorSpecial = CreateFloorRaiseByTextureSpecial(sector, line.Args.Arg1 * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.CeilingRaiseToHighest:
                sectorSpecial = CreateCeilingRaiseSpecial(sector, SectorDest.HighestAdjacentCeiling, line.Args.Arg1 * SpeedFactor);
                return true;

            case ZDoomLineSpecialType.DoorWaitClose:
                sectorSpecial = AddDelayedSpecial(CreateDoorCloseSpecial(sector, line.Args.Arg1 * SpeedFactor), line.Args.Arg2);
                return true;

            case ZDoomLineSpecialType.PlatUpByValue:
                sectorSpecial = CreatePlatUpByValue(sector, line.Args.Arg1 * SpeedFactor, line.Args.Arg2, line.Args.Arg3);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.PlatToggleCeiling:
                sectorSpecial = CreatePlatToggleCeiling(sector);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.ElevatorRaiseToNearest:
                sectorSpecial = CreateElevatorToNearest(sector, MoveDirection.Up, line.Args.Arg1 * SpeedFactor);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.ElevatorLowerToNearest:
                sectorSpecial = CreateElevatorToNearest(sector, MoveDirection.Down, line.Args.Arg1 * SpeedFactor);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.ElevatorMoveToFloor:
                sectorSpecial = CreateElevatorToFloor(sector, line, line.Args.Arg1 * SpeedFactor);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.FloorAndCeilingLowerByValue:
                sectorSpecial = CreateElevatorByValue(sector, MoveDirection.Down, line.Args.Arg1 * SpeedFactor, line.Args.Arg2);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.FloorAndCeilingRaiseByValue:
                sectorSpecial = CreateElevatorByValue(sector, MoveDirection.Up, line.Args.Arg1 * SpeedFactor, line.Args.Arg2);
                return sectorSpecial != null;

            case ZDoomLineSpecialType.FloorLowerInstant:
                sectorSpecial = CreateInstantMove(sector, sector.Floor, MoveDirection.Down, -line.Args.Arg2 * 8);
                return true;

            case ZDoomLineSpecialType.FloorRaiseInstant:
                sectorSpecial = CreateInstantMove(sector, sector.Floor, MoveDirection.Up, line.Args.Arg2 * 8);
                return true;

            case ZDoomLineSpecialType.CeilingLowerInstant:
                sectorSpecial = CreateInstantMove(sector, sector.Ceiling, MoveDirection.Down, -line.Args.Arg2 * 8);
                return true;

            case ZDoomLineSpecialType.CeilingRaiseInstant:
                sectorSpecial = CreateInstantMove(sector, sector.Ceiling, MoveDirection.Up, line.Args.Arg2 * 8);
                return true;

            case ZDoomLineSpecialType.ScrollFloor:
                CreateScrollPlane(line, SectorPlaneFace.Floor);
                break;

            case ZDoomLineSpecialType.ScrollCeiling:
                CreateScrollPlane(line, SectorPlaneFace.Ceiling);
                break;
        }

        sectorSpecial = null;
        return false;
    }

    private void SetSectorGravity(Sector sector, int i, int frac)
    {
        m_world.SetSectorGravity(sector, i + frac * 0.01);
    }

    private void SetSectorPlaneOffset(SectorPlane plane, int uInt, int uFrac, int vInt, int vFrac)
    {
        var offset = new Vec2D(uInt + uFrac * 0.01, vInt + vFrac * 0.01);
        m_world.SetSectorPlaneOffset(plane, offset);
    }

    private void SetSectorDamage(Sector sector, int amount, int mod, int damageInterval, int radSuitLeakChance)
    {
        // ZDoom nonsense when damageInterval <= 0
        if (damageInterval <= 0)
        {
            if (amount < 20)
            {
                radSuitLeakChance = 0;
                damageInterval = 32;
            }
            else if (amount < 50)
            {
                radSuitLeakChance = 5;
                damageInterval = 32;
            }
            else
            {
                radSuitLeakChance = 256;
                damageInterval = 1;
            }
        }

        m_world.SetSectorDamageSpecial(sector, new SectorDamageSpecial(m_world, sector, amount, radSuitLeakChance: radSuitLeakChance, damageInterval: damageInterval));
    }

    private void SetSectorPlaneScale(SectorPlane plane, int uInt, int uFrac, int vInt, int vFrac)
    {
        var x = uInt + uFrac * 0.01;
        var y = vInt + vFrac * 0.01;
        if (x != 0)
            x = 1.0 / x;
        if (y != 0)
            y = 1.0 / y;        
        m_world.SetSectorPlaneScale(plane, new(x, y));
    }

    private ElevatorSpecial? CreateElevatorToFloor(Sector sector, Line line, double speed)
    {
        double destZ = line.Front.Sector.Floor.Z;
        MoveDirection direction = destZ < sector.Floor.Z ? MoveDirection.Down : MoveDirection.Up;
        return new ElevatorSpecial(m_world, sector, destZ, speed, direction, PlatSound);
    }

    private ElevatorSpecial? CreateElevatorToNearest(Sector sector, MoveDirection direction, double speed)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Floor, direction == MoveDirection.Up ? SectorDest.NextHighestFloor : SectorDest.NextLowestFloor);
        return new ElevatorSpecial(m_world, sector, destZ, speed, direction, PlatSound);
    }

    private ElevatorSpecial? CreateElevatorByValue(Sector sector, MoveDirection direction, double speed, double value)
    {
        var destZ = sector.Floor.Z + (direction == MoveDirection.Up ? value : -value);
        return new ElevatorSpecial(m_world, sector, destZ, speed, direction, PlatSound);
    }

    private void SetCeilingLight(Line line)
    {
        var sectors = GetSectorsFromSpecialLine(line, SectorTagOptions.IncludeZero);
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            sector.TransferCeilingLightSector = line.Front.Sector;
            sector.SetTransferCeilingLightSector = line.Front.Sector;
            m_world.SetSectorCeilingLightLevel(sector, line.Front.Sector.Ceiling.LightLevel);
        }
    }

    private void SetFloorLight(Line line)
    {
        var sectors = GetSectorsFromSpecialLine(line, SectorTagOptions.IncludeZero);
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors.GetSector(i);
            sector.TransferFloorLightSector = line.Front.Sector;
            sector.SetTransferFloorLightSector = line.Front.Sector;
            m_world.SetSectorFloorLightLevel(sector, line.Front.Sector.Floor.LightLevel);
        }
    }

    private SectorMoveSpecial? CreatePlatToggleCeiling(Sector sector)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Ceiling, SectorDest.Ceiling);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, new(SectorPlaneFace.Floor, MoveDirection.Up,
            MoveRepetition.PerpetualPause, SectorMoveData.InstantToggleSpeed, 0, flags: SectorMoveFlags.EntityBlockMovement), new SectorSoundData());
    }

    private SectorMoveSpecial CreateInstantMove(Sector sector, SectorPlane plane, MoveDirection direction, int amount)
    {
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, plane.Z, plane.Z + amount,
            new SectorMoveData(plane.Facing, direction, MoveRepetition.None, SectorMoveData.InstantToggleSpeed, 0), new SectorSoundData());
    }

    private bool CreateFloorAndCeilingLowerRaise(Sector sector, double floorSpeed, double ceilingSpeed, int boomEmulation)
    {
        SectorMoveSpecial? ceiling = CreateCeilingRaiseSpecial(sector, SectorDest.HighestAdjacentCeiling, ceilingSpeed);
        SectorMoveSpecial? floor = null;

        // According to zdoom.org this value should be 1998...
        // Emulate boom bug causing only the floor to lower if the ceiling fails
        if (boomEmulation != 1998 || (boomEmulation == 1998 && ceiling == null))
            floor = CreateFloorLowerSpecial(sector, SectorDest.LowestAdjacentFloor, floorSpeed);

        if (floor != null)
            AddSpecial(floor);
        if (ceiling != null)
            AddSpecial(ceiling);

        return floor != null || ceiling != null;
    }

    private SectorMoveSpecial? CreatePlatUpByValue(Sector sector, double speed, int delay, int height)
    {
        double destZ = sector.Floor.Z + height * 8;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, new SectorMoveData(SectorPlaneFace.Floor,
            MoveDirection.Up, MoveRepetition.DelayReturn, speed, delay), PlatSound);
    }

    private SectorMoveSpecial? CreateGenericDoorSpecial(Sector sector, Line line)
    {
        double speed = line.Args.Arg1 * SpeedFactor;
        int delay = GetOtics(line.Args.Arg3);
        int lightTag = (line.Args.Arg2 & (int)ZDoomDoorKind.LightTag) == 0 ? 0 : line.Args.Arg0;
        var kind = (ZDoomDoorKind)(line.Args.Arg2 & 0x3);
        return (kind) switch
        {
            ZDoomDoorKind.OpenDelayClose => CreateDoorOpenCloseSpecial(sector, speed, delay, lightTag),
            ZDoomDoorKind.OpenStay => CreateDoorOpenStaySpecial(sector, speed, lightTag),
            ZDoomDoorKind.CloseDelayOpen => CreateDoorCloseOpenSpecial(sector, speed, delay, lightTag),
            ZDoomDoorKind.CloseStay => CreateDoorCloseSpecial(sector, speed, lightTag),
            _ => null,
        };
    }

    private SectorMoveSpecial? CreateGenericLiftSpecial(Sector sector, Line line)
    {
        double speed = line.Args.Arg1 * SpeedFactor;
        int delay = GetOtics(line.Args.Arg2);
        return ((ZDoomLiftType)line.Args.Arg3) switch
        {
            ZDoomLiftType.UpByValue => CreatePlatUpByValue(sector, speed, delay, line.Args.Arg4),
            ZDoomLiftType.DownWaitUpStay => CreateLiftSpecial(sector, speed, delay),
            ZDoomLiftType.DownToNearestFloor => CreateLiftSpecial(sector, speed, delay, SectorDest.NextLowestFloor),
            ZDoomLiftType.DownToLowestCeiling => CreateLiftSpecial(sector, speed, delay, SectorDest.LowestAdjacentCeiling),
            ZDoomLiftType.PerpetualRaise => CreatePerpetualMovingFloorSpecial(sector, speed, delay, 0),
            _ => null,
        };
    }

    private SectorMoveSpecial? CreateGenericPlaneSpecial(Sector sector, Line line, SectorPlaneFace planeType)
    {
        double speed = line.Args.Arg1 * SpeedFactor;
        bool raise = (line.Args.Arg4 & (int)ZDoomGenericFlags.Raise) != 0;
        double amount = raise ? line.Args.Arg2 : -line.Args.Arg2;
        MoveDirection start = raise ? MoveDirection.Up : MoveDirection.Down;
        SectorDest dest;

        if (planeType == SectorPlaneFace.Floor)
        {
            dest = (ZDoomGenericDest)line.Args.Arg3 switch
            {
                ZDoomGenericDest.HighestPlane => SectorDest.HighestAdjacentFloor,
                ZDoomGenericDest.LowestPlane => SectorDest.LowestAdjacentFloor,
                ZDoomGenericDest.NearestPlane => raise ? SectorDest.NextHighestFloor : SectorDest.NextLowestFloor,
                ZDoomGenericDest.AdjacentOpposingPlane => SectorDest.LowestAdjacentCeiling,
                ZDoomGenericDest.OpposingPlane => SectorDest.Ceiling,
                ZDoomGenericDest.ShortestTexture => SectorDest.ShortestLowerTexture,
                _ => SectorDest.None,
            };
        }
        else
        {
            dest = (ZDoomGenericDest)line.Args.Arg3 switch
            {
                ZDoomGenericDest.HighestPlane => SectorDest.HighestAdjacentCeiling,
                ZDoomGenericDest.LowestPlane => SectorDest.LowestAdjacentCeiling,
                ZDoomGenericDest.NearestPlane => raise ? SectorDest.NextHighestCeiling : SectorDest.NextLowestCeiling,
                ZDoomGenericDest.AdjacentOpposingPlane => SectorDest.HighestAdjacentFloor,
                ZDoomGenericDest.OpposingPlane => SectorDest.Floor,
                ZDoomGenericDest.ShortestTexture => SectorDest.ShortestUpperTexture,
                _ => SectorDest.None,
            };
        }

        return CreatePlaneSpecial(sector, planeType, line, start, dest, amount, speed, (ZDoomGenericFlags)line.Args.Arg4);
    }

    private SectorMoveSpecial? CreateGenericCrusherSpecial(Sector sector, Line line)
    {
        double downSpeed = line.Args.Arg1 * SpeedFactor;
        double upSpeed = line.Args.Arg2 * SpeedFactor;
        bool silent = line.Args.Arg3 != 0;
        double destZ = sector.Floor.Z + DefaultCrushLip;
        var crushMode = line.Args.Arg1 < 32 ? ZDoomCrushMode.DoomWithSlowDown : ZDoomCrushMode.DoomNoSlowDown;
        // Note: The vanilla silent crusher still plays a stop sound when it hit it's dest, this is completely silent
        SectorSoundData soundData = silent ? NoSound : CrusherSoundRepeat;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, destZ, new SectorMoveData(SectorPlaneFace.Ceiling, MoveDirection.Down,
            MoveRepetition.Perpetual, downSpeed, 0, new CrushData(crushMode, line.Args.Arg4), returnSpeed: upSpeed),
            soundData);
    }

    private StairSpecial? CreateGenericStairsSpecial(Sector sector, Line line)
    {
        double speed = line.Args.Arg1 * SpeedFactor;
        if (speed == 0)
            return null;

        MoveDirection direction = (line.Args.Arg3 & 1) == 0 ? MoveDirection.Down : MoveDirection.Up;
        bool ignoreTexture = (line.Args.Arg3 & 2) != 0;

        // Flip movement direction for next activation
        if (line.Flags.Repeat)
        {
            line.Args.Arg3 ^= 1;
            line.DataChanges |= LineDataTypes.Args;
        }

        var spec = m_dataCache.GetStairSpecial();
        spec.Set(m_world, sector, line.Args.Arg1 * SpeedFactor, line.Args.Arg2, 0, false,
                direction, line.Args.Arg4, ignoreTexture);
        return spec;
    }

    private static int GetOtics(int value) => value * 35 / 8;

    private ISpecial? CreateLightAddSpecial(Sector sector, int amount)
    {
        m_world.SetSectorLightLevel(sector, (short)(sector.LightLevel + amount));
        return null;
    }

    private LightChangeSpecial? CreateLightChangeSpecial(Sector sector, int lightLevel, int fadeTics = 0)
    {
        if (fadeTics > 0)
            return m_world.DataCache.GetLightChangeSpecial(m_world, sector, (short)lightLevel, fadeTics);

        m_world.SetSectorLightLevel(sector, (short)lightLevel);
        return null;
    }

    private LightChangeSpecial? CreateLightChangeSpecial(Sector sector, int minLightLevel, int maxLightLevel, int ticks)
    {
        return m_world.DataCache.GetLightChangeSpecial(m_world, sector, (short)minLightLevel, (short)maxLightLevel, ticks);
    }

    private SectorMoveSpecial CreateRaisePlatTxSpecial(Sector sector, Line line, double speed, int lockout)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Floor, SectorDest.NextHighestFloor);
        m_world.SetPlaneTexture(sector.Floor, line.Front.Sector.Floor.TextureHandle);
        m_world.SetSectorDamageSpecial(sector, null);

        var moveData = new SectorMoveData(SectorPlaneFace.Floor, MoveDirection.Up, MoveRepetition.None, speed, 0);
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, moveData, DefaultFloorSound);
    }

    private SectorMoveSpecial CreateCeilingCrusherSpecial(Sector sector, double dist, double speed, int damage, ZDoomCrushMode crushMode)
    {
        double destZ = sector.Floor.Z + dist;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, destZ, new SectorMoveData(SectorPlaneFace.Ceiling, MoveDirection.Down,
            MoveRepetition.Perpetual, speed, 0, new CrushData(crushMode, damage)), CrusherSoundRepeat);
    }

    private SectorMoveSpecial CreateCeilingCrusherSpecial(Sector sector, double speed, CrushData crushData, MoveRepetition repetition = MoveRepetition.Perpetual,
        bool silent = false, double? returnSpeed = null)
    {
        double destZ = sector.Floor.Z + DefaultCrushLip;
        SectorSoundData sectorSoundData = silent ? SilentCrusherSound : CrusherSoundRepeat;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Ceiling.Z, destZ, new SectorMoveData(SectorPlaneFace.Ceiling, MoveDirection.Down,
            repetition, speed, 0, crushData, returnSpeed: returnSpeed), sectorSoundData);
    }

    private SectorMoveSpecial CreateFloorCrusherSpecial(Sector sector, double speed, int damage, ZDoomCrushMode crushMode)
    {
        double destZ = GetDestZ(sector, SectorPlaneFace.Floor, SectorDest.LowestAdjacentCeiling) - DefaultCrushLip;
        return m_dataCache.GetSectorMoveSpecial(m_world, sector, sector.Floor.Z, destZ, new SectorMoveData(SectorPlaneFace.Floor, MoveDirection.Up,
            MoveRepetition.None, speed, 0, new CrushData(crushMode, damage)), CrusherSoundNoRepeat);
    }

    private void HandleFloorDonut(Line line, Sector sector)
    {
        DonutSpecial.GetDonutSectors(sector, m_sectorList);
        if (m_sectorList.Count >= 3)
        {

            var lowerSector = m_sectorList[0];
            var raiseSector = m_sectorList[1];
            var destSector = m_sectorList[2];

            AddSpecial(CreateFloorLowerSpecial(lowerSector, lowerSector.Floor.Z - destSector.Floor.Z, line.Args.Arg1 * SpeedFactor));
            AddSpecial(CreateFloorRaiseSpecial(raiseSector, destSector.Floor.Z - raiseSector.Floor.Z, line.Args.Arg2 * SpeedFactor,
                floorChangeTexture: destSector.Floor.TextureHandle, clearDamage: true));
        }
        m_sectorList.Clear();
    }

    public SectorList GetSectorsFromSpecialLine(Line line, SectorTagOptions options = SectorTagOptions.Default)
    {
        if (line.Special.CanActivateByTag && ((options & SectorTagOptions.IncludeZero) != 0 || line.HasSectorTag))
            return new(m_world.FindBySectorTag(line.SectorTag));
        if (line.Special.CanActivateByBackSide && line.Back != null)
            return new(line.Back.Sector);

        return new(Array.Empty<Sector>());
    }

    private double GetDestZ(Sector sector, SectorPlaneFace planeType, SectorDest destination, MoveDirection start = MoveDirection.None)
    {
        switch (destination)
        {
            case SectorDest.LowestAdjacentFloor:
                return GetLowestFloorDestZ(sector);
            case SectorDest.HighestAdjacentFloor:
                return GetHighestFloorDestZ(sector);
            case SectorDest.LowestAdjacentCeiling:
                return GetLowestCeilingDestZ(sector, destination == SectorDest.LowestAdjacentCeiling && planeType == SectorPlaneFace.Floor);
            case SectorDest.HighestAdjacentCeiling:
                return GetHighestCeilingDestZ(sector);
            case SectorDest.NextLowestFloor:
                return GetNextLowestFloorDestZ(sector);
            case SectorDest.NextLowestCeiling:
                return GetNextLowestCeilingDestZ(sector);
            case SectorDest.NextHighestFloor:
                return GetNextHighestFloorDestZ(sector);
            case SectorDest.NextHighestCeiling:
                return GetNextHighestCeilingDestZ(sector);
            case SectorDest.Floor:
                return sector.Floor.Z;
            case SectorDest.Ceiling:
                return sector.Ceiling.Z;
            case SectorDest.ShortestLowerTexture:
            case SectorDest.ShortestUpperTexture:
                return GetShortTextureDestZ(sector, planeType, destination, start);
            case SectorDest.None:
            default:
                break;
        }

        return 0;
    }

    private double GetShortTextureDestZ(Sector sector, SectorPlaneFace planeType, SectorDest destination, MoveDirection direction)
    {
        int dir = direction == MoveDirection.Down ? -1 : 1;
        return destination switch
        {
            SectorDest.ShortestLowerTexture => sector.GetSectorPlane(planeType).Z + (sector.GetShortestTexture(TextureManager, true, m_world.Config.Compatibility) * dir),
            SectorDest.ShortestUpperTexture => sector.GetSectorPlane(planeType).Z + (sector.GetShortestTexture(TextureManager, false, m_world.Config.Compatibility) * dir),
            _ => sector.GetSectorPlane(planeType).Z,
        };
    }

    private static double GetNextLowestFloorDestZ(Sector sector)
    {
        Sector? destSector = sector.GetNextLowestFloor();
        return destSector?.Floor.Z ?? sector.Floor.Z;
    }

    private static double GetNextLowestCeilingDestZ(Sector sector)
    {
        Sector? destSector = sector.GetNextLowestCeiling();
        return destSector?.Ceiling.Z ?? sector.Ceiling.Z;
    }

    private static double GetNextHighestFloorDestZ(Sector sector)
    {
        Sector? destSector = sector.GetNextHighestFloor();
        return destSector?.Floor.Z ?? sector.Floor.Z;
    }

    private static double GetNextHighestCeilingDestZ(Sector sector)
    {
        Sector? destSector = sector.GetNextHighestCeiling();
        return destSector?.Ceiling.Z ?? sector.Ceiling.Z;
    }

    private static double GetLowestFloorDestZ(Sector sector)
    {
        Sector? destSector = sector.GetLowestAdjacentFloor();
        return destSector?.Floor.Z ?? sector.Floor.Z;
    }

    private static double GetHighestFloorDestZ(Sector sector)
    {
        Sector? destSector = sector.GetHighestAdjacentFloor();
        return destSector?.Floor.Z ?? MinDest;
    }

    private static double GetLowestCeilingDestZ(Sector sector, bool includeThis)
    {
        Sector? destSector = sector.GetLowestAdjacentCeiling(includeThis);
        return destSector?.Ceiling.Z ?? MaxDest;
    }

    private static double GetHighestCeilingDestZ(Sector sector)
    {
        Sector? destSector = sector.GetHighestAdjacentCeiling();
        return destSector?.Ceiling.Z ?? MinDest;
    }

    private void RemoveSpecialNode(LinkedListNode<ISpecial> node)
    {
        m_specials.Remove(node);
        m_world.DataCache.FreeSpecialNode(node);
    }
}
