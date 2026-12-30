using Helion.Geometry.Boxes;
using Helion.Geometry.Vectors;
using Helion.Graphics;
using Helion.Graphics.Palettes;
using Helion.Maps.Shared;
using Helion.Maps.Specials;
using Helion.Maps.Specials.ZDoom;
using Helion.Models;
using Helion.Resources;
using Helion.Resources.Definitions;
using Helion.Util;
using Helion.Util.Configs.Components;
using Helion.Util.Container;
using Helion.World.Entities;
using Helion.World.Geometry.Islands;
using Helion.World.Geometry.Lines;
using Helion.World.Geometry.Sides;
using Helion.World.Special;
using Helion.World.Special.Specials;
using Helion.World.Static;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using static Helion.World.Entities.EntityManager;
using Vector2D = Helion.Models.Vector2D;

namespace Helion.World.Geometry.Sectors;

public sealed class Sector : SectorSoundSource, IFloorCeilingAnchor
{
    public static readonly Sector Default = CreateDefault();

    public const int NoTag = 0;

    public int Id;
    public int Tag;
    public int[] MoreTags = [];
    public SectorPlane Floor;
    public SectorPlane Ceiling;
    public Line[] Lines = [];
    public Line[] MidTex3DLines = [];
    public Sector3D[] Sectors3D = [];
    public Sector3D[] TaggedSectors3D = [];
    public SectorPlane3D[] SectorPlanes3D = [];
    public LinkableList<Entity> Entities = new();
    public DynamicArray<LinkableNode<DynamicIsland>> BlockmapNodes = new();
    public DynamicArray<SectorLink>? FloorLinks;
    public DynamicArray<SectorLink>? CeilingLinks;
    public DynamicArray<Sector>? ControlLinks;
    public int[] LineIds = [];
    public Island Island = null!;

    public short LightLevel;
    public TransferHeights? TransferHeights;
    public SectorMoveSpecial? ActiveFloorMove;
    public SectorMoveSpecial? ActiveCeilingMove;
    public Colormap? Colormap;
    public int RenderGametick;
    public int ChangeGametick;
    public SectorPlaneFace LastActivePlaneMove;
    public ZDoomSectorSpecialType SectorSpecialType;
    public bool Secret => (SectorEffect & SectorEffect.Secret) != 0;
    public int DamageAmount;
    public int DamageInterval;
    public int DamageLeakiness;
    public Color LightColor;
    public Color FogColor;
    public float FogDensity;
    public string SkyFloor;
    public string SkyCeiling;
    public int? FloorSkyTextureHandle;
    public int? CeilingSkyTextureHandle;
    public SkyOptions SkyOptions = SkyOptions.Flip;
    public ISkyOffset? SkyOffset;
    public bool IsFloorStatic => Floor.Dynamic == SectorDynamic.None;
    public bool IsCeilingStatic => Ceiling.Dynamic == SectorDynamic.None;
    public bool AreFlatsStatic => IsFloorStatic && IsCeilingStatic;

    public bool IsMoving => ActiveFloorMove != null || ActiveCeilingMove != null;
    public SectorDataTypes DataChanges;
    public bool DataChanged => DataChanges > 0;

    public int RenderLightChangeGametick;
    public int LastRenderGametick;
    public int SoundValidationCount;
    public int SoundBlock;
    public int CheckCount;
    public int MoveEventGameTick = -1;
    public int MoveProcessedGameTick = -1;
    public MoveState MoveState;
    public bool MarkAutomap;
    public bool Flood;
    public bool Silent;
    public bool NoAttack;
    public bool HasDamageSector3D;
    public bool HeightsUpdated3D;
    public bool IgnoreFogColor;
    public Sector3D? Sector3D;
    public int ActivatedByLineId = -1;
    public WeakEntity SoundTarget = WeakEntity.Default;
    public InstantKillEffect KillEffect;
    public SectorEffect SectorEffect;

    public double Friction = Constants.DefaultFriction;
    public double Gravity = 1;

    public Sector TransferFloorLightSector;
    public Sector TransferCeilingLightSector;
    public Sector SetTransferFloorLightSector;
    public Sector SetTransferCeilingLightSector;

    public MapUserProperties UserProperties;

    public SectorDamageSpecial? SectorDamageSpecial { get; private set; }

    private Box2D? m_boundingBox;

    private short m_initialLightLevel;
    private SectorEffect m_initialSectorEffect;
    private InstantKillEffect m_initialKillEffect;
    private Color m_initialLightColor;
    private Color m_initialFogColor;
    private float m_initialFogDensity;
    public override Sector SoundSector => this;

#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
    public Sector(int id, int tag, short lightLevel, SectorPlane floor, SectorPlane ceiling,
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
        ZDoomSectorSpecialType sectorSpecial, in SectorData sectorData)
    {
        Set(id, tag, lightLevel, floor, ceiling, sectorSpecial, sectorData);
    }

    public void Set(int id, int tag, short lightLevel, SectorPlane floor, SectorPlane ceiling,
        ZDoomSectorSpecialType sectorSpecial, in SectorData sectorData)
    {
        Id = id;
        Tag = tag;
        LightLevel = lightLevel;
        Floor = floor;
        Ceiling = ceiling;
        SectorSpecialType = sectorSpecial;
        KillEffect = sectorData.InstantKillEffect;
        SectorEffect = sectorData.SectorEffect;
        LightColor = sectorData.LightColor;
        FogColor = sectorData.FogColor;
        FogDensity = sectorData.FogDensity;

        if (sectorData.BasicDamageAmount != 0)
        {
            DamageAmount = sectorData.BasicDamageAmount;
            DamageLeakiness = sectorData.BasicDamageAmount == 20 ? 5 : 0;
            DamageInterval = SectorDamageSpecial.DefaultDamageInterval;
        }

        floor.Sector = this;
        ceiling.Sector = this;
        TransferFloorLightSector = this;
        SetTransferFloorLightSector = this;
        TransferCeilingLightSector = this;
        SetTransferCeilingLightSector = this;
        m_initialLightLevel = lightLevel;
        m_initialSectorEffect = SectorEffect;
        m_initialKillEffect = KillEffect;
        m_initialLightColor = LightColor;
        m_initialFogColor = FogColor;
        m_initialFogDensity = FogDensity;
    }

    public void Reset()
    {
        DataChanges = default;
        SoundTarget = WeakEntity.Default;
        Friction = Constants.DefaultFriction;
        LightLevel = m_initialLightLevel;
        SectorEffect = m_initialSectorEffect;
        KillEffect = m_initialKillEffect;
        LightColor = m_initialLightColor;
        FogColor = m_initialFogColor;
        FogDensity = m_initialFogDensity;
        TransferFloorLightSector = this;
        SetTransferFloorLightSector = this;
        TransferCeilingLightSector = this;
        SetTransferCeilingLightSector = this;
        RenderLightChangeGametick = default;
        LastRenderGametick = default;
        RenderGametick = default;
        SoundValidationCount = default;
        CheckCount = default;
        MarkAutomap = default;
        ActiveFloorMove = default;
        ActiveCeilingMove = default;
        SectorDamageSpecial = default;
        Colormap = default;
        ActivatedByLineId = -1;
        Floor.Reset(m_initialLightLevel);
        Ceiling.Reset(m_initialLightLevel);
        Gravity = 1;
        HasDamageSector3D = default;
        MoveEventGameTick = -1;
        MoveProcessedGameTick = -1;
        MoveState = MoveState.None;
        SkyOffset = default;
        SkyOptions = SkyOptions.Flip;

        if (FloorLinks != null)
        {
            FloorLinks.FlushStruct();
            FloorLinks.Clear();
        }

        if (CeilingLinks != null)
        {
            CeilingLinks.FlushStruct();
            CeilingLinks.Clear();
        }

        ControlLinks?.Clear();

        for (int i = 0; i < Sectors3D.Length; i++)
            Sectors3D[i].Reset();
    }

    public static Sector CreateDefault() =>
        new (0, 0, 0,
            new SectorPlane(SectorPlaneFace.Floor, 0, 0, 0),
            new SectorPlane(SectorPlaneFace.Ceiling, 0, 0, 0),
            ZDoomSectorSpecialType.None, new());

    public Sector GetRenderSector(Sector sector, double viewZ)
    {
        if (TransferHeights == null)
            return this;

        return TransferHeights.GetRenderSector(TransferHeights.GetView(sector, viewZ));
    }

    public Sector GetRenderSector(TransferHeightView view)
    {
        if (TransferHeights == null)
            return this;

        return TransferHeights.GetRenderSector(view);
    }

    public bool CheckRenderingChanged(int gametick, bool checkTransferHeights = true)
    {
        if (Floor.LastRenderChangeGametick >= gametick - 1 || Floor.PrevZ != Floor.Z)
            return true;

        if (Ceiling.LastRenderChangeGametick >= gametick - 1 || Ceiling.PrevZ != Ceiling.Z)
            return true;

        if (checkTransferHeights && TransferHeights != null)
            return TransferHeights.ControlSector.CheckRenderingChanged(gametick, false);

        return false;
    }

    public short FloorRenderLightLevel => TransferFloorLightSector.Floor.LightLevel;
    public short CeilingRenderLightLevel => TransferCeilingLightSector.Ceiling.LightLevel;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte GetByteLightLevel() => (byte)Math.Clamp(LightLevel, (short)0, (short)255);

    public void SetFriction(double friction)
    {
        DataChanges |= SectorDataTypes.Friction;
        Friction = friction;
    }

    public void SetLightLevel(short lightLevel, int gametick)
    {
        DataChanges |= SectorDataTypes.Light;
        LightLevel = lightLevel;
        Floor.LightLevel = lightLevel;
        Ceiling.LightLevel = lightLevel;
        RenderLightChangeGametick = gametick;
    }

    public void SetFloorLightLevel(short lightLevel, int gametick)
    {
        DataChanges |= SectorDataTypes.Light;
        Floor.LightLevel = lightLevel;
    }

    public void SetCeilingLightLevel(short lightLevel, int gametick)
    {
        DataChanges |= SectorDataTypes.Light;
        Ceiling.LightLevel = lightLevel;
        RenderLightChangeGametick = gametick;
    }

    public void SetColorMap(Colormap? colormap)
    {
        DataChanges |= SectorDataTypes.ColorMap;
        Colormap = colormap;
    }

    public void SetFog(Color color, float density)
    {
        DataChanges |= SectorDataTypes.Fog;
        FogColor = new(0, color.R, color.G, color.B);
        FogDensity = density;
    }

    public void SetSectorSpecialType(ZDoomSectorSpecialType type)
    {
        SectorSpecialType = type;
        DataChanges |= SectorDataTypes.SectorSpecialType;
    }

    public void SetSecret(bool set)
    {
        if (set == Secret)
            return;

        if (set)
        {
            SectorEffect |= SectorEffect.Secret;
            SectorEffect &= ~SectorEffect.FoundSecret;
        }
        else
        {
            SectorEffect &= ~SectorEffect.Secret;
            SectorEffect |= SectorEffect.FoundSecret;
        }

        DataChanges |= SectorDataTypes.SectorEffect;
    }

    public void SetSectorEffect(SectorEffect effect)
    {
        if (SectorEffect == effect)
            return;

        SectorEffect = effect;
        DataChanges |= SectorDataTypes.SectorEffect;
    }

    public void SetKillEffect(InstantKillEffect effect)
    {
        if (KillEffect == effect)
            return;

        KillEffect = effect;
        DataChanges |= SectorDataTypes.KillEffect;
    }

    public void SetDamageSpecial(SectorDamageSpecial? special)
    {
        SectorDamageSpecial = special;

        if (special == null)
            return;

        // Currently damage sectors are the only ones that need checking.
        // Flag each sector if there is a potential damage sector so every entity doesn't needlessly iterate every 3D sector every tick.
        for (int i = 0; i < TaggedSectors3D.Length; i++)
        {
            var sector = TaggedSectors3D[i];
            sector.ParentSector.HasDamageSector3D = true;
        }
    }

    public void PlaneTextureChange(SectorPlane sectorPlane)
    {
        if (sectorPlane.Facing == SectorPlaneFace.Floor)
            DataChanges |= SectorDataTypes.FloorTexture;
        else
            DataChanges |= SectorDataTypes.CeilingTexture;
    }

    public void SetSkyTexture(int texture, SkyOptions options, ISkyOffset? skyOffset, int gametick)
    {
        FloorSkyTextureHandle = texture;
        CeilingSkyTextureHandle = texture;
        SkyOptions = options;
        SkyOffset = skyOffset;
        DataChanges |= SectorDataTypes.SkyTexture;
        ChangeGametick = gametick;
    }

    public void SetTransferHeights(Sector controlSector, Colormap? upper, Colormap? middle, Colormap? lower)
    {
        TransferHeights = new TransferHeights(this, controlSector, upper, middle, lower);
        Floor.TransferHeights = TransferHeights;
        Ceiling.TransferHeights = TransferHeights;
        DataChanges |= SectorDataTypes.TransferHeights;
    }

    public SectorModel ToSectorModel(IWorld world)
    {
        SectorModel sectorModel = new()
        {
            Id = Id,
            SoundValidationCount = SoundValidationCount,
            SoundBlock = SoundBlock,
            SoundTarget = SoundTarget.Get()?.Id,
            SectorSpecialType = (int)SectorSpecialType,
            SectorDataChanges = (int)DataChanges,
            FloorSkyTexture = FloorSkyTextureHandle,
            CeilingSkyTexture = FloorSkyTextureHandle,
            TransferFloorLight = SetTransferFloorLightSector.Id,
            TransferCeilingLight = SetTransferCeilingLightSector.Id,
            TransferHeights = TransferHeights?.ControlSector.Id,
            TransferHeightsColormapUpper = TransferHeights?.UpperColormap?.Entry?.Path.Name,
            TransferHeightsColormapMiddle = TransferHeights?.MiddleColormap?.Entry?.Path.Name,
            TransferHeightsColormapLower = TransferHeights?.LowerColormap?.Entry?.Path.Name,
            SectorEffect = SectorEffect,
        };

        if ((DataChanges & SectorDataTypes.SkyTexture) != 0 && SkyOffset is SkySideTransferBase skySideTransfer)
        {
            sectorModel.SkyTransferType = skySideTransfer.Type;
            sectorModel.SkyTransferSide = skySideTransfer.Side.Id;
            sectorModel.SkyOptions = SkyOptions;
        }

        if (DataChanged)
        {
            if ((DataChanges & SectorDataTypes.FloorZ) != 0)
                sectorModel.FloorZ = Floor.Z;
            if ((DataChanges & SectorDataTypes.CeilingZ) != 0)
                sectorModel.CeilingZ = Ceiling.Z;
            if ((DataChanges & SectorDataTypes.FloorTexture) != 0)
                sectorModel.FloorTex = world.TextureManager.GetTexture(Floor.TextureHandle).Name;
            if ((DataChanges & SectorDataTypes.CeilingTexture) != 0)
                sectorModel.CeilingTex = world.TextureManager.GetTexture(Ceiling.TextureHandle).Name;
            if ((DataChanges & SectorDataTypes.SectorSpecialType) != 0)
                sectorModel.SectorSpecialType = (int)SectorSpecialType;
            if ((DataChanges & SectorDataTypes.Friction) != 0)
                sectorModel.Friction = Friction;
            if ((DataChanges & SectorDataTypes.Gravity) != 0)
                sectorModel.Gravity = Gravity;            
            if ((DataChanges & SectorDataTypes.Light) != 0)
            {
                sectorModel.LightLevel = LightLevel;
                if (Floor.LightLevel != LightLevel)
                    sectorModel.FloorLightLevel = Floor.LightLevel;
                if (Ceiling.LightLevel != LightLevel)
                    sectorModel.CeilingLightLevel = Ceiling.LightLevel;
            }
            if ((DataChanges & SectorDataTypes.ColorMap) != 0)
            {
                if (Colormap != null && Colormap.Type == ColorMapType.SectorRgb)
                    sectorModel.ColorMapRgb = new(Colormap.ColorMix);

                sectorModel.ColorMap = Colormap?.Entry?.Path.Name;
            }
            if ((DataChanges & SectorDataTypes.Offset) != 0)
            {
                if (Floor.RenderOffsets.Offset.X != 0 || Floor.RenderOffsets.Offset.Y != 0)
                    sectorModel.FloorOffset = new Vector2D(Floor.RenderOffsets.Offset);
                if (Ceiling.RenderOffsets.Offset.X != 0 || Ceiling.RenderOffsets.Offset.Y != 0)
                    sectorModel.CeilingOffset = new Vector2D(Ceiling.RenderOffsets.Offset);
            }
            if ((DataChanges & SectorDataTypes.Rotate) != 0)
            {
                if (Floor.RenderOffsets.Rotate != 0)
                    sectorModel.FloorRotate = Floor.RenderOffsets.Rotate;
                if (Ceiling.RenderOffsets.Rotate != 0)
                    sectorModel.CeilingRotate = Floor.RenderOffsets.Rotate;
            }
            if ((DataChanges & SectorDataTypes.Scale) != 0)
            {
                if (Floor.RenderOffsets.Scale != Vec2D.One)
                    sectorModel.FloorScale = new Vector2D(Floor.RenderOffsets.Scale);
                if (Ceiling.RenderOffsets.Scale != Vec2D.One)
                    sectorModel.CeilingScale = new Vector2D(Ceiling.RenderOffsets.Scale);
            }
            if ((DataChanges & SectorDataTypes.Fog) != 0)
            {
                sectorModel.FogColor = FogColor.Uint;
                sectorModel.FogDensity = FogDensity;
            }

            sectorModel.Secret = Secret;
            sectorModel.DamageAmount = DamageAmount;
        }

        return sectorModel;
    }

    public void ApplySectorModel(IWorld world, in SectorModel sectorModel, WorldModelPopulateResult result, IList<SectorLinkModel> sectorLinks)
    {
        var textureManager = world.ArchiveCollection.TextureManager;
        var sectors = world.Sectors;
        SoundValidationCount = sectorModel.SoundValidationCount;
        SoundBlock = sectorModel.SoundBlock;
        if (sectorModel.SoundTarget.HasValue && result.Entities.TryGetValue(sectorModel.SoundTarget.Value, out var soundTarget))
            SoundTarget = new(soundTarget.Entity);

        if (sectorModel.SectorDataChanges > 0)
        {
            DataChanges = (SectorDataTypes)sectorModel.SectorDataChanges;

            if ((DataChanges & SectorDataTypes.FloorZ) != 0 && sectorModel.FloorZ.HasValue)
            {
                double amount =  sectorModel.FloorZ.Value - Floor.Z;
                Floor.Z = sectorModel.FloorZ.Value;
                Floor.PrevZ = Floor.Z;
                Floor.Plane.MoveZ(amount);
            }

            if ((DataChanges & SectorDataTypes.CeilingZ) != 0 && sectorModel.CeilingZ.HasValue)
            {
                double amount = sectorModel.CeilingZ.Value - Ceiling.Z;
                Ceiling.Z = sectorModel.CeilingZ.Value;
                Ceiling.PrevZ = Ceiling.Z;
                Ceiling.Plane.MoveZ(amount);
            }

            if ((DataChanges & SectorDataTypes.Light) != 0)
            {
                if (sectorModel.LightLevel.HasValue)
                    SetLightLevel(sectorModel.LightLevel.Value, 0);
                if (sectorModel.FloorLightLevel.HasValue)
                    SetFloorLightLevel(sectorModel.FloorLightLevel.Value, 0);
                if (sectorModel.CeilingLightLevel.HasValue)
                    SetCeilingLightLevel(sectorModel.CeilingLightLevel.Value, 0);
            }

            if ((DataChanges & SectorDataTypes.FloorTexture) != 0)
            {
                if (sectorModel.FloorTex != null)
                    Floor.SetTexture(world.TextureManager.GetTexture(sectorModel.FloorTex, ResourceNamespace.Global, ResourceNamespace.Flats).Index, 0);
                else if (sectorModel.FloorTexture.HasValue)
                    Floor.SetTexture(sectorModel.FloorTexture.Value, 0);
            }

            if ((DataChanges & SectorDataTypes.CeilingTexture) != 0)
            {
                if (sectorModel.CeilingTex != null)
                    Ceiling.SetTexture(world.TextureManager.GetTexture(sectorModel.CeilingTex, ResourceNamespace.Global, ResourceNamespace.Flats).Index, 0);
                else if (sectorModel.CeilingTexture.HasValue)
                    Ceiling.SetTexture(sectorModel.CeilingTexture.Value, 0);
            }

            if ((DataChanges & SectorDataTypes.SectorSpecialType) != 0 && sectorModel.SectorSpecialType.HasValue)
                SectorSpecialType = (ZDoomSectorSpecialType)sectorModel.SectorSpecialType;

            if ((DataChanges & SectorDataTypes.SkyTexture) != 0 && sectorModel.SkyTexture.HasValue)
            {
                // Legacy path
                FloorSkyTextureHandle = sectorModel.SkyTexture;
                CeilingSkyTextureHandle = sectorModel.SkyTexture;
            }
            else if ((DataChanges & SectorDataTypes.SkyTexture) != 0)
            {
                // Current path
                if (sectorModel.FloorSkyTexture.HasValue)
                    FloorSkyTextureHandle = sectorModel.FloorSkyTexture;
                if (sectorModel.CeilingSkyTexture.HasValue)
                    CeilingSkyTextureHandle = sectorModel.CeilingSkyTexture;
                if (sectorModel.SkyTransferSide.HasValue && sectorModel.SkyTransferType.HasValue && world.IsSideIdValid(sectorModel.SkyTransferSide.Value))
                {
                    var side = world.Sides[sectorModel.SkyTransferSide.Value];
                    if (sectorModel.SkyTransferType == SkySideTransferType.Static)
                        SkyOffset = new SkyStaticOffset(side);
                    else
                        SkyOffset = new SkyTransferOffset(side);
                }
                
                if (sectorModel.SkyOptions.HasValue)
                    SkyOptions = sectorModel.SkyOptions.Value;
            }

            if ((DataChanges & SectorDataTypes.Friction) != 0 && sectorModel.Friction.HasValue)
                world.SetSectorFriction(this, sectorModel.Friction.Value);
            if ((DataChanges & SectorDataTypes.Gravity) != 0 && sectorModel.Gravity.HasValue)
                world.SetSectorGravity(this, sectorModel.Gravity.Value);

            if (sectorModel.Secret.HasValue)
                SetSecret(sectorModel.Secret.Value);
            if (sectorModel.SectorEffect.HasValue)
                SetSectorEffect(sectorModel.SectorEffect.Value);

            DamageAmount = sectorModel.DamageAmount;

            if ((DataChanges & SectorDataTypes.ColorMap) != 0 && sectorModel.ColorMap != null)
            {
                if (sectorModel.ColorMapRgb.HasValue)
                {
                    var rgb = new Vec3F(sectorModel.ColorMapRgb.Value.X, sectorModel.ColorMapRgb.Value.Y, sectorModel.ColorMapRgb.Value.Z);
                    Colormap = world.ArchiveCollection.Definitions.FindLevelSectorColormap(rgb);
                }
                else if (textureManager.TryGetColormap(sectorModel.ColorMap, out var sectorColorMap))
                {
                    Colormap = sectorColorMap;
                }
            }

            if ((DataChanges & SectorDataTypes.Fog) != 0)
            {
                if (sectorModel.FogColor.HasValue)
                    FogColor = new(sectorModel.FogColor.Value);
                if (sectorModel.FogDensity.HasValue)
                    FogDensity = sectorModel.FogDensity.Value;
            }

            if ((DataChanges & SectorDataTypes.SectorLink) != 0)
                AddSectorLinks(world, sectorLinks);
        }

        if (sectorModel.FloorOffset.HasValue)
        {
            Floor.RenderOffsets.Offset.X = sectorModel.FloorOffset.Value.X;
            Floor.RenderOffsets.Offset.Y = sectorModel.FloorOffset.Value.Y;

            Floor.RenderOffsets.LastOffset = Floor.RenderOffsets.Offset;
        }
        if (sectorModel.CeilingOffset.HasValue)
        {
            Ceiling.RenderOffsets.Offset.X = sectorModel.CeilingOffset.Value.X;
            Ceiling.RenderOffsets.Offset.Y = sectorModel.CeilingOffset.Value.Y;
            Ceiling.RenderOffsets.LastOffset = Ceiling.RenderOffsets.Offset;
        }

        if (sectorModel.FloorRotate.HasValue)
            Floor.RenderOffsets.Rotate = sectorModel.FloorRotate.Value;
        if (sectorModel.CeilingRotate.HasValue)
            Ceiling.RenderOffsets.Rotate = sectorModel.CeilingRotate.Value;

        if (sectorModel.FloorScale.HasValue)
            Floor.RenderOffsets.Scale = new Vec2D(sectorModel.FloorScale.Value.X, sectorModel.FloorScale.Value.Y);
        if (sectorModel.CeilingScale.HasValue)
            Ceiling.RenderOffsets.Scale = new Vec2D(sectorModel.CeilingScale.Value.X, sectorModel.CeilingScale.Value.Y);

        if (sectorModel.TransferFloorLight.HasValue && IsSectorIdValid(sectors, sectorModel.TransferFloorLight.Value))
        {
            TransferFloorLightSector = sectors[sectorModel.TransferFloorLight.Value];
            SetTransferFloorLightSector = TransferFloorLightSector;
        }

        if (sectorModel.TransferCeilingLight.HasValue && IsSectorIdValid(sectors, sectorModel.TransferCeilingLight.Value))
        {
            TransferCeilingLightSector = sectors[sectorModel.TransferCeilingLight.Value];
            SetTransferCeilingLightSector = TransferCeilingLightSector;
        }

        if (sectorModel.TransferHeights.HasValue && IsSectorIdValid(sectors, sectorModel.TransferHeights.Value))
        {
            textureManager.TryGetColormap(sectorModel.TransferHeightsColormapUpper, out var upper);
            textureManager.TryGetColormap(sectorModel.TransferHeightsColormapMiddle, out var middle);
            textureManager.TryGetColormap(sectorModel.TransferHeightsColormapLower, out var lower);
            SetTransferHeights(sectors[sectorModel.TransferHeights.Value], upper, middle, lower);
        }
    }

    private void AddSectorLinks(IWorld world, IList<SectorLinkModel> sectorLinks)
    {
        for (int i = 0; i < sectorLinks.Count; i++)
        {
            var link = sectorLinks[i];
            if (link.ControlId != Id)
                continue;

            if (link.Face == SectorPlaneFace.Floor && GetValidSector(world, link.SectorId, out var floorSector))
                AddSectorLink(new SectorLink(floorSector, link.Flags), SectorPlaneFace.Floor);
            else if (link.Face == SectorPlaneFace.Ceiling && GetValidSector(world, link.SectorId, out var ceilingSector))
                AddSectorLink(new SectorLink(ceilingSector, link.Flags), SectorPlaneFace.Ceiling);
        }
    }

    private static bool GetValidSector(IWorld world, int id, [NotNullWhen(true)] out Sector? sector)
    {
        if (!world.IsSectorIdValid(id))
        {
            sector = null;
            return false;
        }

        sector = world.Sectors[id];
        return true;
    }

    private static bool IsSectorIdValid(List<Sector> sectors, int id) => id >= 0 && id < sectors.Count;

    public LinkableNode<Entity> Link(Entity entity)
    {
        //Precondition(!Entities.ContainsReference(entity), "Trying to link an entity to a sector twice");
        return Entities.Add(entity);
    }

    public double ToFloorZ(in Vec2D position) => Floor.Plane.ToZ(position);
    public double ToFloorZ(in Vec3D position) => Floor.Plane.ToZ(position);
    public double ToCeilingZ(in Vec2D position) => Ceiling.Plane.ToZ(position);
    public double ToCeilingZ(in Vec3D position) => Ceiling.Plane.ToZ(position);

    // TODO implement when slopes exist
    public static double LowestPoint(SectorPlane plane, Line line) => plane.Z;
    public static double HighestPoint(SectorPlane plane, Line line) => plane.Z;
    public int GetTexture(SectorPlaneFace planeType) => planeType == SectorPlaneFace.Floor ? Floor.TextureHandle : Ceiling.TextureHandle;
    public double GetZ(SectorPlaneFace planeType) => planeType == SectorPlaneFace.Floor ? Floor.Z : Ceiling.Z;
    public SectorPlane GetSectorPlane(SectorPlaneFace planeType) => planeType == SectorPlaneFace.Floor ? Floor : Ceiling;

    public void GetSectorProperties3D(Entity entity, out double waterHeight, out Sector3D? waterSector, out Sector? lightSector3D)
    {
        lightSector3D = null;
        waterSector = null;
        waterHeight = 0;

        if (!WorldStatic.Sector3D || Sectors3D.Length == 0)
            return;

        var setBetween = false;
        var entityMin = entity.Position.Z;
        var entityMax = entity.Position.Z + entity.Height;
        var centerZ = entity.Position.Z + (entity.Height / 2);
        var lightHeight = entity.Height / 3.5;

        if (entityMin >= Sectors3D[0].WallHeights.TopZ)
            lightSector3D = this;

        for (int i = 0; i < Sectors3D.Length; i++)
        {
            var sector3D = Sectors3D[i];

            if (sector3D.WallHeights.TopZ - entityMin > lightHeight)
            {
                if (entityMin < sector3D.WallHeights.TopZ && sector3D.WallHeights.BottomZ <= entityMax)
                {
                    lightSector3D = sector3D.LightBottom;
                    setBetween = true;
                }
                else if (!setBetween && entityMax < sector3D.WallHeights.BottomZ)
                {
                    lightSector3D = sector3D.LightBottom;
                }
            }

            if (waterSector != null || !sector3D.IsSwimmable || sector3D.ControlBottom.Z > centerZ || sector3D.ControlTop.Z <= entity.Position.Z)
                continue;

            waterSector = sector3D;
            waterHeight = sector3D.ControlTop.Z;
        }

        var lastSector3D = Sectors3D[^1];
        if (SectorPlanes3D.Length > 0 && entityMax <= lastSector3D.WallHeights.TopZ && lastSector3D.WallHeights.TopZ - entityMin > lightHeight)
            lightSector3D = SectorPlanes3D[^1].LightSector;
    }

    public bool GetViewSector3D(Entity entity, [NotNullWhen(true)] out Sector3D? sector3D)
    {
        sector3D = null;

        if (WorldStatic.Sector3D && Sectors3D.Length > 0)
        {
            var viewZ = entity.Position.Z + entity.ViewZ;
            for (int i = 0; i < SectorPlanes3D.Length; i++)
            {
                ref var sectorPlane3D = ref SectorPlanes3D[i];
                if (viewZ > sectorPlane3D.Plane.Z)
                {
                    if (i - 1 > 0)
                        sector3D = SectorPlanes3D[i - 1].Sector3D;
                    return sector3D != null;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The currently active move special, or null if there's no active
    /// movement happening on this sector for the given SectorPlane.
    /// </summary>
    public ISectorSpecial? GetActiveMoveSpecial(SectorPlane sectorPlane)
    {
        if (sectorPlane.Sector != this)
            return null;

        if (sectorPlane.Facing == SectorPlaneFace.Floor)
            return ActiveFloorMove;

        return ActiveCeilingMove;
    }

    public void ClearActiveMoveSpecial()
    {
        ActiveFloorMove = null;
        ActiveCeilingMove = null;
    }

    public void ClearActiveMoveSpecial(SectorPlaneFace planeType)
    {
        if (planeType == SectorPlaneFace.Floor)
            ActiveFloorMove = null;
        else
            ActiveCeilingMove = null;
    }

    public void SetActiveMoveSpecial(SectorPlaneFace planeType, SectorMoveSpecial? special)
    {
        LastActivePlaneMove = planeType;
        if (planeType == SectorPlaneFace.Floor)
            ActiveFloorMove = special;
        else
            ActiveCeilingMove = special;
    }

    public bool IsPlaneMoving(SectorPlaneFace planeFace)
    {
        if (planeFace == SectorPlaneFace.Floor)
            return ActiveFloorMove != null;
        else
            return ActiveCeilingMove != null;
    }

    public bool IsControlLinkMoving()
    {
        if (ControlLinks == null)
            return false;

        for (int i = 0; i < ControlLinks.Length; i++)
        {
            if (ControlLinks[i].IsMoving)
                return true;
        }

        return false;
    }

    public Sector? GetLowestAdjacentFloor()
    {
        double lowestZ = Floor.Z;
        Sector? lowestSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.Floor.Z < lowestZ)
            {
                lowestSector = line.Front.Sector;
                lowestZ = lowestSector.Floor.Z;
            }

            if (line.Back != null && line.Back.Sector != this && line.Back.Sector.Floor.Z < lowestZ)
            {
                lowestSector = line.Back.Sector;
                lowestZ = lowestSector.Floor.Z;
            }
        }

        return lowestSector;
    }

    public Sector? GetHighestAdjacentFloor()
    {
        double highestZ = double.MinValue;
        Sector? highestSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.Floor.Z > highestZ)
            {
                highestSector = line.Front.Sector;
                highestZ = highestSector.Floor.Z;
            }

            if (line.Back != null && line.Back.Sector != this && line.Back.Sector.Floor.Z > highestZ)
            {
                highestSector = line.Back.Sector;
                highestZ = highestSector.Floor.Z;
            }
        }

        return highestSector;
    }

    public Sector? GetLowestAdjacentCeiling(bool includeThis)
    {
        double lowestZ = double.MaxValue;
        Sector? lowestSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if ((includeThis || line.Front.Sector != this) && line.Front.Sector.Ceiling.Z < lowestZ)
            {
                lowestSector = line.Front.Sector;
                lowestZ = lowestSector.Ceiling.Z;
            }

            if (line.Back != null && (includeThis || line.Back.Sector != this) && line.Back.Sector.Ceiling.Z < lowestZ)
            {
                lowestSector = line.Back.Sector;
                lowestZ = lowestSector.Ceiling.Z;
            }
        }

        return lowestSector;
    }

    public Sector? GetHighestAdjacentCeiling()
    {
        double highestZ = double.MinValue;
        Sector? highestSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.Ceiling.Z > highestZ)
            {
                highestSector = line.Front.Sector;
                highestZ = highestSector.Ceiling.Z;
            }

            if (line.Back != null && line.Back.Sector != this && line.Back.Sector.Ceiling.Z > highestZ)
            {
                highestSector = line.Back.Sector;
                highestZ = highestSector.Ceiling.Z;
            }
        }

        return highestSector;
    }

    public Sector? GetNextLowestFloor()
    {
        double currentZ = double.MinValue;
        double thisZ = Floor.Z;
        Sector? currentSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.Floor.Z < Floor.Z && line.Front.Sector.Floor.Z > currentZ &&
                line.Front.Sector.Floor.Z < thisZ)
            {
                currentSector = line.Front.Sector;
                currentZ = currentSector.Floor.Z;
            }

            if (line.Back != null && line.Back.Sector != this &&
                line.Back.Sector.Floor.Z < Floor.Z && line.Back.Sector.Floor.Z > currentZ && line.Back.Sector.Floor.Z < thisZ)
            {
                currentSector = line.Back.Sector;
                currentZ = currentSector.Floor.Z;
            }
        }

        return currentSector;
    }

    public Sector? GetNextLowestCeiling()
    {
        double currentZ = int.MinValue;
        double thisZ = Ceiling.Z;
        Sector? currentSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.Ceiling.Z < Ceiling.Z && line.Front.Sector.Ceiling.Z > currentZ &&
                line.Front.Sector.Ceiling.Z < thisZ)
            {
                currentSector = line.Front.Sector;
                currentZ = currentSector.Ceiling.Z;
            }

            if (line.Back != null && line.Back.Sector != this &&
                line.Back.Sector.Ceiling.Z < Ceiling.Z && line.Back.Sector.Ceiling.Z > currentZ && line.Back.Sector.Ceiling.Z < thisZ)
            {
                currentSector = line.Back.Sector;
                currentZ = currentSector.Ceiling.Z;
            }
        }

        return currentSector;
    }

    public Sector? GetNextHighestFloor()
    {
        double currentZ = double.MaxValue;
        double thisZ = Floor.Z;
        Sector? currentSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.Floor.Z > Floor.Z && line.Front.Sector.Floor.Z < currentZ &&
                line.Front.Sector.Floor.Z > thisZ)
            {
                currentSector = line.Front.Sector;
                currentZ = currentSector.Floor.Z;
            }

            if (line.Back != null && line.Back.Sector != this &&
                line.Back.Sector.Floor.Z > Floor.Z && line.Back.Sector.Floor.Z < currentZ && line.Back.Sector.Floor.Z > thisZ)
            {
                currentSector = line.Back.Sector;
                currentZ = currentSector.Floor.Z;
            }
        }

        return currentSector;
    }

    public Sector? GetNextHighestCeiling()
    {
        double currentZ = double.MaxValue;
        double thisZ = Ceiling.Z;
        Sector? currentSector = null;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.Ceiling.Z > Ceiling.Z && line.Front.Sector.Ceiling.Z < currentZ &&
                line.Front.Sector.Ceiling.Z > thisZ)
            {
                currentSector = line.Front.Sector;
                currentZ = currentSector.Ceiling.Z;
            }

            if (line.Back != null && line.Back.Sector != this &&
                line.Back.Sector.Ceiling.Z > Ceiling.Z && line.Back.Sector.Ceiling.Z < currentZ && line.Back.Sector.Ceiling.Z > thisZ)
            {
                currentSector = line.Back.Sector;
                currentZ = currentSector.Ceiling.Z;
            }
        }

        return currentSector;
    }

    public short GetMinLightLevelNeighbor()
    {
        short min = LightLevel;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.LightLevel < min)
                min = line.Front.Sector.LightLevel;
            if (line.Back != null && line.Back.Sector != this && line.Back.Sector.LightLevel < min)
                min = line.Back.Sector.LightLevel;
        }

        return min;
    }

    public short GetMaxLightLevelNeighbor()
    {
        short max = LightLevel;

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Front.Sector != this && line.Front.Sector.LightLevel > max)
                max = line.Front.Sector.LightLevel;
            if (line.Back != null && line.Back.Sector != this && line.Back.Sector.LightLevel > max)
                max = line.Back.Sector.LightLevel;
        }

        return max;
    }

    public double GetShortestTexture(TextureManager textureManager, bool byLowerTx, ConfigCompat config)
    {
        double min = double.MaxValue;
        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Back != null)
            {
                Side side = line.Front;
                min = GetShortestTextureHeight(textureManager, side, byLowerTx, config.VanillaShortestTexture.Value.ToBool(), min);

                if (line.Back != null)
                {
                    side = line.Back;
                    min = GetShortestTextureHeight(textureManager, side, byLowerTx, config.VanillaShortestTexture.Value.ToBool(), min);
                }
            }
        }

        if (min == double.MaxValue)
        {
            var image = textureManager.GetNullCompatibilityTexture(Constants.NoTextureIndex).Image;
            return image == null ? 0 : image.Height;
        }

        return min;
    }

    private static double GetShortestTextureHeight(TextureManager textureManager, Side side, bool byLowerTx,
        bool compat, double currentHeight)
    {
        var wall = byLowerTx ? side.Lower : side.Upper;

        if (wall.TextureHandle == Constants.NoTextureIndex && (!byLowerTx || !compat))
            return currentHeight;

        // Doom didn't check if there was actually a lower texture set
        // It would use index zero which was AASHITTY with a 64 height causing it to max out at 64
        // GetNullCompatibilityTexture emulates this functionality
        var texture = compat ? textureManager.GetNullCompatibilityTexture(wall.TextureHandle) :
            textureManager.GetTexture(wall.TextureHandle);
        if (texture.Image != null && texture.Image.Height < currentHeight)
            return texture.Image.Height;

        return currentHeight;
    }

    public Box2D GetBoundingBox()
    {
        if (m_boundingBox != null)
            return m_boundingBox.Value;

        Vec2D min = new(double.MaxValue, double.MaxValue);
        Vec2D max = new(double.MinValue, double.MinValue);

        for (int i = 0; i < Lines.Length; i++)
        {
            Line line = Lines[i];
            if (line.Segment.Start.X < min.X)
                min.X = line.Segment.Start.X;
            if (line.Segment.Start.X > max.X)
                max.X = line.Segment.Start.X;

            if (line.Segment.Start.Y < min.Y)
                min.Y = line.Segment.Start.Y;
            if (line.Segment.Start.Y > max.Y)
                max.Y = line.Segment.Start.Y;

            if (line.Segment.End.X < min.X)
                min.X = line.Segment.End.X;
            if (line.Segment.End.X > max.X)
                max.X = line.Segment.End.X;

            if (line.Segment.End.Y < min.Y)
                min.Y = line.Segment.End.Y;
            if (line.Segment.End.Y > max.Y)
                max.Y = line.Segment.End.Y;
        }

        m_boundingBox = new(min, max);
        return m_boundingBox.Value;
    }

    public override bool Equals(object? obj) => obj is Sector sector && Id == sector.Id;

    public override int GetHashCode() => Id.GetHashCode();

    public override string ToString() => Sector3D?.ToString() ?? $"Id={Id} [{Floor.Z} -> {Ceiling.Z}] LightLevel={LightLevel}{ToStringColors()}";

    public string ToStringColors()
    {
        if (LightColor.Uint == 0 && FogColor.Uint == 0)
            return string.Empty;

        var str = "";
        if (LightColor.Uint != 0)
            str = $" Color={LightColor}";
        if (FogColor.Uint != 0)
            str += $" Fog={FogColor} ";
        return str;
    }

    public void UnlinkFromWorld(IWorld world)
    {
        for (int i = 0; i < BlockmapNodes.Length; i++)
            BlockmapNodes[i].Unlink();

        BlockmapNodes.Clear();

        if (WorldStatic.Sector3D && Sectors3D.Length > 0)
        {
            for (int i = 0; i < Sectors3D.Length; i++)
                Sectors3D[i].FakeSector.UnlinkFromWorld(world);
        }
    }

    public void ApplyTriggerChanges(IWorld world, TriggerChanges changes, SectorPlaneFace planeType, bool transferSpecial)
    {
        if (changes.Texture.HasValue)
            world.SetPlaneTexture(GetSectorPlane(planeType), changes.Texture.Value);

        if (transferSpecial)
        {
            world.SetSectorDamageSpecial(this, changes.DamageSpecial?.Copy(this));
            if (changes.SectorEffect.HasValue)
                SetSectorEffect(changes.SectorEffect.Value);
            if (changes.KillEffect.HasValue)
                SetKillEffect(changes.KillEffect.Value);
        }
    }

    public void ResetInterpolationForPlane()
    {
        if (!WorldStatic.Sector3D)
            return;

        for (int i = 0; i < TaggedSectors3D.Length; i++)
            TaggedSectors3D[i].CalculateHeights();
    }

    public bool GetSectorLinks(SectorPlaneFace face, [NotNullWhen(true)] out DynamicArray<SectorLink>? links)
    {
        links = face == SectorPlaneFace.Floor ? FloorLinks : CeilingLinks;
        return links != null;
    }

    public bool AddOrUpdateSectorLink(SectorLink link, SectorPlaneFace planeFace)
    {
        var success = false;
        if (planeFace == SectorPlaneFace.Floor && ActiveFloorMove != null)
            return false;
        if (planeFace == SectorPlaneFace.Ceiling && ActiveCeilingMove != null)
            return false;

        var originalFlags = link.Flags;
        link.Flags &= SectorLinkFlags.Mask;
        if ((link.Flags & (SectorLinkFlags.Floor | SectorLinkFlags.FloorMirror)) == SectorLinkFlags.FloorMirror)
            link.Flags &= ~SectorLinkFlags.FloorMirror;
        if ((link.Flags & (SectorLinkFlags.Ceiling | SectorLinkFlags.CeilingMirror)) == SectorLinkFlags.CeilingMirror)
            link.Flags &= ~SectorLinkFlags.CeilingMirror;

        if (link.Flags == SectorLinkFlags.Unlink && originalFlags != SectorLinkFlags.Unlink)
            return false;

        if (FloorLinks != null && UpdateSectorLink(FloorLinks, link))
            success = true;
        if (CeilingLinks != null && UpdateSectorLink(CeilingLinks, link))
            success = true;

        if (link.Flags != SectorLinkFlags.Unlink && !success)
        {
            AddSectorLink(link, planeFace);
            success = true;
        }

        return success;
    }

    private void AddSectorLink(SectorLink link, SectorPlaneFace planeFace)
    {
        DataChanges |= SectorDataTypes.SectorLink;

        if (planeFace == SectorPlaneFace.Floor)
        {
            FloorLinks ??= new();
            FloorLinks.Add(link);
            link.Sector.ControlLinks ??= new();
            link.Sector.ControlLinks.Add(this);
        }
        else
        {
            CeilingLinks ??= new();
            CeilingLinks.Add(link);
            link.Sector.ControlLinks ??= new();
            link.Sector.ControlLinks.Add(this);
        }
    }

    private bool UpdateSectorLink(DynamicArray<SectorLink> links, SectorLink link)
    {
        var success = false;
        if (link.Flags == SectorLinkFlags.Unlink)
        {
            for (int i = links.Count - 1; i >= 0; i--)
            {
                ref var checkLink = ref links.Data[i];
                if (checkLink.Sector != link.Sector)
                    continue;

                link.Sector.ControlLinks?.Remove(this);
                links.RemoveAt(i);
                success = true;
            }

            return success;
        }

        for (int i = 0; i < links.Count; i++)
        {
            ref var checkLink = ref links.Data[i];
            if (checkLink.Sector != link.Sector)
                continue;

            if ((link.Flags & SectorLinkFlags.FloorAndFloorMirror) != 0)
                checkLink.Flags &= ~SectorLinkFlags.FloorAndFloorMirror;
            if ((link.Flags & SectorLinkFlags.CeilingAndCeilingMirror) != 0)
                checkLink.Flags &= ~SectorLinkFlags.CeilingAndCeilingMirror;

            checkLink.Flags |= link.Flags;
            success = true;
        }

        return success;
    }
}
