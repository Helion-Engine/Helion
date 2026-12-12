using Helion.Geometry.Vectors;
using Helion.Graphics.Palettes;
using Helion.Maps.Shared;
using Helion.Maps.Specials;
using Helion.Render.OpenGL.Renderers.Legacy.World.Data;
using Helion.Render.OpenGL.Renderers.Legacy.World.Geometry.Static;
using Helion.World.Geometry.Lines;
using Helion.World.Geometry.Sectors;
using Helion.World.Geometry.Walls;
using Helion.World.Static;
using System;
using System.Runtime.CompilerServices;

namespace Helion.World.Geometry.Sides;

public record class SideColormaps(Colormap? Upper, Colormap? Middle, Colormap? Lower);

public record struct FloodKeys(int Key1, int Key2);

public struct SideFlags
{
    public bool BlockmapLinked;
    public bool UpperSky;
    public bool LowerSky;
    public bool LightLevelAbsolute;
    public bool NoFakeContrast;
    public bool SmoothLighting;
    public bool WrapMidTex;
}

public sealed class Side
{
    public static readonly FloodKeys NoFloodKeys = new(0, 0);

    public int Id;
    public Sector Sector;
    public Wall Upper;
    public Wall Middle;
    public Wall Lower;
    public Wall? Fog;
    public Vec2I Offset;
    public Line Line;
    public SideDataTypes DataChanges;
    public bool DataChanged => DataChanges > 0;
    // This is currently just for the renderer to know for scrolling lines to not cache
    public bool OffsetChanged => ScrollData != null;
    public SectorDynamic Dynamic;
    public bool IsDynamic => Dynamic != SectorDynamic.None;
    public SideTexture FloodTextures;
    public byte LightLevel;

    public bool IsFront;
    public bool FogCleared;
    public bool NoCache;
    public Side? PartnerSide;

    public SideScrollData? ScrollData;

    public SideColormaps? Colormaps;
    public StaticSideSkyData? SkyGeometry;

    public int LastRenderChangeGametick;
    public int LastRenderGametick;
    public int LastRenderGametickAlpha;
    public int BlockmapCount;
    public FloodKeys UpperFloodKeys;
    public FloodKeys LowerFloodKeys;
    public int FloorFloodKey;
    public int CeilingFloodKey;
    public SectorPlanes MidTextureFlood;
    public SideFlags Flags;
    public float Alpha = 1f;
    public RenderDataStyle RenderDataStyle;
    public int UpperInvalidatedCount;
    public int MiddleInvalidatedCount;
    public int LowerInvalidatedCount;
    public int AlphaInvalidatedCount;

    public MapUserProperties UserProperties;
    public Sector? LightSector3D;

    public Side(int id, Vec2I offset, Wall upper, Wall middle, Wall lower, Sector sector)
        : this(id, offset, upper, middle, lower, sector, 0, false, false, false, false)
    {

    }

    public Side(int id, Vec2I offset, Wall upper, Wall middle, Wall lower, Sector sector, int lightLevel, 
        bool lightLevelAbsolute, bool noFakeContrast, bool smoothLighting, bool wrapMidTex)
    {
        Id = id;
        Sector = sector;
        Offset = offset;
        Upper = upper;
        Middle = middle;
        Lower = lower;

        // We are okay with things blowing up violently if someone forgets
        // to assign it, because that is such a critical error on the part
        // of the developer if this ever happens that it's deserved. Fixing
        // this would lead to some very messy logic, and when this is added
        // to a parent object, it will add itself for us. If this can be
        // fixed in the future with non-messy code, go for it.
        Line = null!;

        LightLevel = (byte)Math.Clamp(lightLevel, 0, 255);
        Flags.LightLevelAbsolute = lightLevelAbsolute;
        Flags.NoFakeContrast = noFakeContrast;
        Flags.SmoothLighting = smoothLighting;
        Flags.WrapMidTex = wrapMidTex;
    }

    public void Reset()
    {
        DataChanges = default;
        ScrollData = default;
        LastRenderChangeGametick = default;
        LastRenderGametick = default;
        LastRenderGametickAlpha = default;
        BlockmapCount = default;
        UpperFloodKeys = default;
        LowerFloodKeys = default;
        FloorFloodKey = default;
        CeilingFloodKey = default;
        MidTextureFlood = default;
        Flags.BlockmapLinked = default;
        Flags.UpperSky = default;
        UpperInvalidatedCount = default;
        MiddleInvalidatedCount = default;
        LowerInvalidatedCount = default;
        AlphaInvalidatedCount = default;
        SkyGeometry = default;
        FogCleared = Fog != null;

        Upper.Reset();
        Middle.Reset();
        Lower.Reset();
        Fog?.Reset();
    }

    public void ResetRenderData()
    {
        Middle.Static = default;
        Upper.Static = default;
        Lower.Static = default;
        LowerFloodKeys = default;
        UpperFloodKeys = default;
        MidTextureFlood = default;
        FloorFloodKey = default;
        CeilingFloodKey = default;
        SkyGeometry = default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CheckRenderingChanged() => LastRenderChangeGametick >= LastRenderGametick;

    public void SetWallTexture(int texture, WallLocation location)
    {
        switch (location)
        {
            case WallLocation.Upper:
                Upper.TextureHandle = texture;
                DataChanges |= SideDataTypes.UpperTexture;
                break;
            case WallLocation.Lower:
                Lower.TextureHandle = texture;
                DataChanges |= SideDataTypes.LowerTexture;
                break;
            case WallLocation.Middle:
                Middle.TextureHandle = texture;
                DataChanges |= SideDataTypes.MiddleTexture;
                break;
        }
        Line.DataChanges |= LineDataTypes.Texture;
    }

    public int GetMiddleTextureHandle() => Middle.TextureHandle;

    public Wall GetWall(WallLocation location)
    {
        return location switch
        {
            WallLocation.Upper => Upper,
            WallLocation.Lower => Lower,
            _ => Middle,
        };
    }

    public override string ToString() => $"Id={Id} {GetSideToString()} | Line-{Line}";

    private string GetSideToString()
    {
        if (PartnerSide == null)
            return "1s";

        return $"2s-{(IsFront ? "front" : "back")}";
    }
}
