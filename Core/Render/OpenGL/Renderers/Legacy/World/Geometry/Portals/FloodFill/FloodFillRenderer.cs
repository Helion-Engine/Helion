using Helion.Geometry.Vectors;
using Helion.Render.OpenGL.Buffer.Array.Vertex;
using Helion.Render.OpenGL.Context;
using Helion.Render.OpenGL.Renderers.Legacy.World.Geometry.Static;
using Helion.Render.OpenGL.Shared;
using Helion.Render.OpenGL.Shared.World;
using Helion.Render.OpenGL.Texture.Legacy;
using Helion.Resources;
using Helion.Util;
using Helion.Util.Assertion;
using Helion.Util.Container;
using Helion.Util.Profiling.Timers;
using Helion.World;
using Helion.World.Geometry.Sectors;
using Helion.World.Static;
using OpenTK.Graphics.OpenGL;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Helion.Render.OpenGL.Renderers.Legacy.World.Geometry.Portals.FloodFill;

public class FloodFillRenderer(WorldRenderPrograms renderPrograms, LegacyGLTextureManager glTextureManager, FloodFillRenderMode renderMode, RenderProfiler renderProfiler) : IDisposable
{
    const int FloodPlaneAddCount = 2;
    const int VerticesPerWall = 6;

    private readonly LegacyGLTextureManager m_glTextureManager = glTextureManager;
    private readonly FloodFillRenderMode m_renderMode = renderMode;
    private readonly WorldRenderPrograms m_programs = renderPrograms;
    private readonly List<FloodFillInfo> m_floodFillInfos = [];
    private readonly Dictionary<int, int> m_textureHandleToFloodFillInfoIndex = [];
    private readonly DynamicArray<FloodGeometry> m_floodGeometry = [];
    private readonly LinkedList<FloodGeometry> m_freeData = [];
    private readonly DynamicArray<LinkedListNode<FloodGeometry>> m_freeNodes = [];
    private readonly RenderProfiler m_renderProfiler = renderProfiler;
    private TextureManager? m_textureManager;
    private bool m_disposed;

    private FloodGeometry NoGeometry;

    ~FloodFillRenderer()
    {
        Dispose(false);
    }

    public void UpdateTo(IWorld world)
    {
        m_textureManager = world.ArchiveCollection.TextureManager;
        ClearData();
    }

    private FloodFillInfo CreateFloodFillInfo(SectorPlane plane)
    {
        var label = GetLabel(plane);
        var pipeline = new VertexPipeline<FloodFillVertex>(m_programs.FloodFillProgram, new StaticVertexBuffer<FloodFillVertex>(label), label);

        var texture = m_glTextureManager.GetParentArrayTexture(plane.TextureHandle);
        return new(plane.TextureHandle, texture, plane.Z, pipeline);
    }

    private FloodFillInfo GetOrCreateFloodFillInfo(SectorPlane plane, int arrayTextureHandle)
    {
        if (m_textureHandleToFloodFillInfoIndex.TryGetValue(arrayTextureHandle, out int index))
            return m_floodFillInfos[index];

        var floodInfo = CreateFloodFillInfo(plane);
        m_textureHandleToFloodFillInfoIndex[arrayTextureHandle] = m_floodFillInfos.Count;
        m_floodFillInfos.Add(floodInfo);
        return floodInfo;
    }

    private ref FloodGeometry TryGetFloodGeometry(int floodKey, out bool success)
    {
        floodKey--;
        if (floodKey < 0 || floodKey >= m_floodGeometry.Length)
        {            
            success = false;
            return ref NoGeometry;
        }

        success = true;
        return ref m_floodGeometry.Data[floodKey];
    }

    private bool TryGetFloodFillInfoIndex(int textureHandle, out int index)
    {
        textureHandle = m_glTextureManager.GetWorldArrayTextureHandle(textureHandle, true);
        var success = m_textureHandleToFloodFillInfoIndex.TryGetValue(textureHandle, out index);
        Assert.Precondition(success, $"Failed to find flood fill info for {textureHandle}");
        return success;
    }

    public void UpdateStaticWall(int floodKey, SectorPlane floodPlane, WallVertices vertices, double minPlaneZ, double maxPlaneZ, 
        SideTexture sideTexture, int mapId, bool isFloodFillPlane = false)
    {
        if (m_renderMode == FloodFillRenderMode.Dynamic)
        {
            AddStaticWall(floodPlane, vertices, minPlaneZ, maxPlaneZ, sideTexture, mapId, isFloodFillPlane);
            return;
        }

        ref var data = ref TryGetFloodGeometry(floodKey, out var success);
        if (!success)
        {
            AddStaticWall(floodPlane, vertices, minPlaneZ, maxPlaneZ, sideTexture, mapId, isFloodFillPlane);
            return;
        }

        if (!TryGetFloodFillInfoIndex(data.TextureHandle, out int index))
            return;

        FloodFillInfo floodInfo = m_floodFillInfos[index];
        float minZ = (float)minPlaneZ;
        float maxZ = (float)maxPlaneZ;
        float planeZ = (float)floodPlane.Z;
        float prevPlaneZ = (float)floodPlane.PrevZ;

        float topZ = vertices.TopLeft.Z;
        float bottomZ = vertices.BottomRight.Z;
        float prevTopZ = vertices.PrevTopZ;
        float prevBottomZ = vertices.PrevBottomZ;

        var upper = sideTexture == SideTexture.Upper ? 1 : 0;
        var lower = sideTexture == SideTexture.Lower ? 1 : 0;
        var textureIndex = m_glTextureManager.GetTexture(floodPlane.TextureHandle).ArrayIndex;
        var options = VertexOptions.PackSurface(0, 0, 0, upper, lower, data.OverrideLightIndex, textureIndex);

        FloodFillVertex topLeft = new((vertices.TopLeft.X, vertices.TopLeft.Y, topZ),
            prevTopZ, planeZ, prevPlaneZ, minZ, maxZ, options, data.RenderOptions, mapId);
        FloodFillVertex topRight = new((vertices.BottomRight.X, vertices.BottomRight.Y, topZ),
            prevTopZ, planeZ, prevPlaneZ, minZ, maxZ, options, data.RenderOptions, mapId);
        FloodFillVertex bottomLeft = new((vertices.TopLeft.X, vertices.TopLeft.Y, bottomZ),
            prevBottomZ, planeZ, prevPlaneZ, minZ, maxZ, options, data.RenderOptions, mapId);
        FloodFillVertex bottomRight = new((vertices.BottomRight.X, vertices.BottomRight.Y, bottomZ),
            prevBottomZ, planeZ, prevPlaneZ, minZ, maxZ, options, data.RenderOptions, mapId);

        var vbo = floodInfo.Pipeline.Vbo;
        vbo.Data[data.VboOffset] = topLeft;
        vbo.Data[data.VboOffset + 1] = bottomLeft;
        vbo.Data[data.VboOffset + 2] = topRight;
        vbo.Data[data.VboOffset + 3] = topRight;
        vbo.Data[data.VboOffset + 4] = bottomLeft;
        vbo.Data[data.VboOffset + 5] = bottomRight;

        if (isFloodFillPlane)
            ProjectFloodPlane(vbo, data.VboOffset + VerticesPerWall, vertices, minZ, maxZ, planeZ, prevPlaneZ, data.OverrideLightIndex,
                maxPlaneZ > Constants.MaxTextureHeight ? -Constants.MaxTextureHeight : Constants.MaxTextureHeight, false, data.RenderOptions, mapId, textureIndex);

        vbo.Bind();
        vbo.UploadSubData(data.VboOffset, data.Vertices);
    }

    public int AddStaticWall(SectorPlane sectorPlane, in WallVertices vertices, double minPlaneZ, double maxPlaneZ,
        SideTexture sideTexture, int mapId, bool isFloodFillPlane = false)
    {
        if (m_textureManager != null && m_textureManager.IsSkyTexture(sectorPlane.TextureHandle))
            return 0;

        int vertexCount = isFloodFillPlane ? (FloodPlaneAddCount + 1) * VerticesPerWall : VerticesPerWall;
        float minZ = (float)minPlaneZ;
        float maxZ = (float)maxPlaneZ;
        float planeZ = (float)sectorPlane.Z;
        float prevPlaneZ = (float)sectorPlane.PrevZ;

        var arrayTextureHandle = m_glTextureManager.GetWorldArrayTextureHandle(sectorPlane.TextureHandle, true);
        var floodFillInfo = GetOrCreateFloodFillInfo(sectorPlane, arrayTextureHandle);

        int lightIndex;
        int overrideLightIndex;
        if (sectorPlane.Facing == SectorPlaneFace.Floor)
            lightIndex = Renderer.GetLightBufferIndex(sectorPlane.Sector, SectorPlaneFace.Floor, LightBufferType.Floor, out overrideLightIndex);
        else
            lightIndex = Renderer.GetLightBufferIndex(sectorPlane.Sector, SectorPlaneFace.Ceiling, LightBufferType.Ceiling, out overrideLightIndex);

        var flatLightLevel = (byte)Math.Clamp(sectorPlane.LightLevelAdd, (short)0, (short)255);
        var lightBufferIndex = VertexOptions.PackRender(lightIndex, flatLightLevel);

        for (var node = m_freeData.First; node != null; node = node.Next)
        {
            ref var data = ref node.ValueRef;
            if (data.ArrayTextureHandle != arrayTextureHandle || data.Vertices != vertexCount)
                continue;

            m_freeData.Remove(node);
            m_freeNodes.Add(node);

            m_floodGeometry[data.Key - 1] = new(data.Key, data.TextureHandle, arrayTextureHandle, overrideLightIndex, lightBufferIndex, data.VboOffset, data.Vertices);
            UpdateStaticWall(data.Key, sectorPlane, vertices, minPlaneZ, maxPlaneZ, sideTexture, mapId);
            return data.Key;
        }

        // Zero means "no handle" which the callers use to tell they don't have a handle.
        int newKey = m_floodGeometry.Length + 1;
        var vbo = floodFillInfo.Pipeline.Vbo;

        m_floodGeometry.Add(new FloodGeometry(newKey, floodFillInfo.TextureHandle, arrayTextureHandle, overrideLightIndex, lightBufferIndex, vbo.Count, vertexCount));

        var upper = sideTexture == SideTexture.Upper ? 1 : 0;
        var lower = sideTexture == SideTexture.Lower ? 1 : 0;
        var textureIndex = m_glTextureManager.GetTexture(sectorPlane.TextureHandle).ArrayIndex;
        var options = VertexOptions.PackSurface(0, 0, 0, upper, lower, overrideLightIndex, textureIndex);

        FloodFillVertex topLeft = new((vertices.TopLeft.X, vertices.TopLeft.Y, vertices.TopLeft.Z),
            vertices.TopLeft.Z, planeZ, prevPlaneZ, minZ, maxZ, options, lightBufferIndex, mapId);
        FloodFillVertex topRight = new((vertices.BottomRight.X, vertices.BottomRight.Y, vertices.TopLeft.Z),
            vertices.TopLeft.Z, planeZ, prevPlaneZ, minZ, maxZ, options, lightBufferIndex, mapId);
        FloodFillVertex bottomLeft = new((vertices.TopLeft.X, vertices.TopLeft.Y, vertices.BottomRight.Z),
            vertices.BottomRight.Z, planeZ, prevPlaneZ, minZ, maxZ, options, lightBufferIndex, mapId);
        FloodFillVertex bottomRight = new((vertices.BottomRight.X, vertices.BottomRight.Y, vertices.BottomRight.Z),
            vertices.BottomRight.Z, planeZ, prevPlaneZ, minZ, maxZ, options, lightBufferIndex, mapId);

        int offset = vbo.Data.Length;
        int newLength = vbo.Data.Length + VerticesPerWall;
        vbo.Data.EnsureCapacity(newLength);
        vbo.Data[offset++] = topLeft;
        vbo.Data[offset++] = bottomLeft;
        vbo.Data[offset++] = topRight;
        vbo.Data[offset++] = topRight;
        vbo.Data[offset++] = bottomLeft;
        vbo.Data[offset++] = bottomRight;
        vbo.Data.SetLength(newLength);
        vbo.SetNotUploaded();

        if (isFloodFillPlane)
            ProjectFloodPlane(vbo, vbo.Data.Length, vertices, minZ, maxZ, planeZ, prevPlaneZ, lightIndex, 
                maxPlaneZ > Constants.MaxTextureHeight ? -Constants.MaxTextureHeight : Constants.MaxTextureHeight, true, lightIndex, mapId, textureIndex);

        if (m_renderMode == FloodFillRenderMode.Dynamic)
            return 0;

        return newKey;
    }

    private static void ProjectFloodPlane(VertexBufferObject<FloodFillVertex> vbo, int startIndex,
       WallVertices vertices, float minZ, float maxZ, float planeZ, float prevPlaneZ, int overrideLightIndex, int addHeight, bool add, float renderOptions, int mapId, int textureIndex)
    {
        int newLength = startIndex + FloodPlaneAddCount * VerticesPerWall;
        vbo.Data.EnsureCapacity(newLength);

        var buffer = vbo.Data.Data;
        float currentAddHeight = addHeight;
        for (int i = 0; i < FloodPlaneAddCount; i++)
        {
            float topLeftZ = vertices.TopLeft.Z + currentAddHeight;
            float bottomRightZ = vertices.BottomRight.Z + currentAddHeight;
            float prevTopZ = vertices.PrevTopZ + currentAddHeight;
            float prevBottomZ = vertices.PrevBottomZ + currentAddHeight;

            var surfaceOptions = VertexOptions.PackSurface(0, 0, 0, 0, 0, overrideLightIndex, textureIndex);
            FloodFillVertex topLeft = new((vertices.TopLeft.X, vertices.TopLeft.Y, topLeftZ),
                prevTopZ, planeZ, prevPlaneZ, minZ, maxZ, surfaceOptions, renderOptions, mapId);
            FloodFillVertex topRight = new((vertices.BottomRight.X, vertices.BottomRight.Y, topLeftZ),
                prevTopZ, planeZ, prevPlaneZ, minZ, maxZ, surfaceOptions, renderOptions, mapId);
            FloodFillVertex bottomLeft = new((vertices.TopLeft.X, vertices.TopLeft.Y, bottomRightZ),
                prevBottomZ, planeZ, prevPlaneZ, minZ, maxZ, surfaceOptions, renderOptions, mapId);
            FloodFillVertex bottomRight = new((vertices.BottomRight.X, vertices.BottomRight.Y, bottomRightZ),
                prevBottomZ, planeZ, prevPlaneZ, minZ, maxZ, surfaceOptions, renderOptions, mapId);

            buffer[startIndex++] = topLeft;
            buffer[startIndex++] = bottomLeft;
            buffer[startIndex++] = topRight;
            buffer[startIndex++] = topRight;
            buffer[startIndex++] = bottomLeft;
            buffer[startIndex++] = bottomRight;
            currentAddHeight += addHeight;
        }

        if (add)
            vbo.Data.SetLength(newLength);
    }

    public void ClearStaticWall(int floodKey)
    {
        if (m_renderMode == FloodFillRenderMode.Dynamic)
            return;

        ref var data = ref TryGetFloodGeometry(floodKey, out var success);
        if (success)
        {
            if (!TryGetFloodFillInfoIndex(data.TextureHandle, out var listIndex))
                return;

            FloodFillInfo info = m_floodFillInfos[listIndex];
            OverwriteAndSubUploadVboWithZero(info.Pipeline.Vbo, data.VboOffset, data.Vertices);

            if (m_freeNodes.Length > 0)
            {
                var node = m_freeNodes.RemoveLast();
                node.Value = data;
                m_freeData.AddLast(node);
            }
            else
            {
                m_freeData.AddLast(new LinkedListNode<FloodGeometry>(data));
            }
        }
        else
        {
            Debug.Assert(false, "Trying to clear a flood fill wall that was never added");
        }
    }

    private static void OverwriteAndSubUploadVboWithZero(VertexBufferObject<FloodFillVertex> vbo, int bufferOffset, int vertices)
    {
        for (int i = 0; i < vertices; i++)
        {
            int index = bufferOffset + i;
            vbo.Data.Data[index] = new(Vec3F.Zero, 0, 0, 0, float.MaxValue, float.MinValue, 0, 0, -1);
        }

        vbo.Bind();
        vbo.UploadSubData(bufferOffset, vertices);
    }

    public void Render(RenderInfo renderInfo) => Render(m_programs.FloodFillProgram.Program, renderInfo, false);

    public void RenderWallClip(RenderInfo renderInfo) => Render(m_programs.FloodFillWallClipProgram.Program, renderInfo, true);

    private void Render(FloodFillProgram program, RenderInfo renderInfo, bool wallClip)
    {
        program.Bind();
        SetUniforms(program, renderInfo);

        for (int i = 0; i < m_floodFillInfos.Count; i++)
        {
            var info = m_floodFillInfos[i];
            if (info.Pipeline.Empty)
                continue;

            if (!wallClip)
            {
                var texture = m_glTextureManager.GetTexture(info.TextureHandle);
                var brightmapTexture = m_glTextureManager.GetBrightmapTexture(info.TextureHandle);
                GL.ActiveTexture(BindTextures.BoundTexture);
                texture.Bind();
                GL.ActiveTexture(BindTextures.BrightmapTexture);
                if (brightmapTexture != null)
                    brightmapTexture.Bind();
                else
                    GL.BindTexture(texture.Target, 0);
            }

            info.Pipeline.Vbo.UploadIfNeeded();
            info.Pipeline.Bind();
            info.Pipeline.DrawArrays();

            if (m_renderMode == FloodFillRenderMode.Dynamic)
            {
                m_renderProfiler.DrawCounts.FloodFillDynamic++;
                m_renderProfiler.VertexCounts.FloodFillDynamic += info.Pipeline.Vbo.Count;
            }
            else
            {
                m_renderProfiler.DrawCounts.FloodFillStatic++;
                m_renderProfiler.VertexCounts.FloodFillStatic += info.Pipeline.Vbo.Count;
            }
        }
    }

    private static void SetUniforms(FloodFillProgram program, RenderInfo renderInfo)
    {
        GL.ActiveTexture(BindTextures.BoundTexture);
        program.BoundTexture(BindTextures.BoundTexture);
        program.BrightmapTexture(BindTextures.BrightmapTexture);
        program.SectorLightTexture(BindTextures.SectorLight);
        program.ColormapTexture(BindTextures.Colormap);
        program.SectorColormapTexture(BindTextures.SectorColormap);
        program.SectorFogTexture(BindTextures.SectorFog);
        program.Camera(renderInfo.Camera.PositionInterpolated);
        program.CameraDirection(renderInfo.Camera.Direction);
        program.Mvp(renderInfo.Uniforms.Mvp);
        program.TimeFrac(renderInfo.TickFraction);
        program.HasInvulnerability(renderInfo.Uniforms.DrawInvulnerability);
        program.MvpNoPitch(renderInfo.Uniforms.MvpNoPitch);
        program.TimeFrac(renderInfo.TickFraction);
        program.LightLevelMix(renderInfo.Uniforms.Mix);
        program.ExtraLight(renderInfo.Uniforms.ExtraLightOrColorMapIndex);
        program.DistanceOffset(renderInfo.Uniforms.DistanceOffset);
        program.ColorMix(renderInfo.Uniforms.ColorMix.Global);
        program.PaletteIndex((int)renderInfo.Uniforms.PaletteIndex);
        program.ColorMapIndex(renderInfo.Uniforms.ColorMapUniforms.GlobalIndex);
        program.LightMode(renderInfo.Uniforms.LightMode);
        program.GammaCorrection(renderInfo.Uniforms.GammaCorrection);
        program.UseBrightmaps(renderInfo.Uniforms.UseBrightmaps);
        program.UseSectorFog(renderInfo.Uniforms.SectorFogIndex);
    }

    public void ClearVertices()
    {
        Debug.Assert(m_renderMode == FloodFillRenderMode.Dynamic, "Clear should only be called on dynamic flood fill renderer");

        for (int i = 0; i < m_floodFillInfos.Count; i++)
        {
            var info = m_floodFillInfos[i];
            info.Pipeline.Clear();
        }

        m_floodGeometry.Clear();
    }

    private void ClearData()
    {
        foreach (FloodFillInfo info in m_floodFillInfos)
            info.Dispose();
        m_floodFillInfos.Clear();
        m_textureHandleToFloodFillInfoIndex.Clear();
        m_floodGeometry.Clear();
        m_freeData.Clear();
        m_freeNodes.Clear();
    }

    protected void Dispose(bool disposing)
    {
        if (m_disposed)
            return;

        ClearData();

        m_disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private static string GetLabel(SectorPlane plane)
    {
        if (GLInfo.DebugLabel)
            return $"Flood fill (Texture {plane.TextureHandle}, Z = {plane.Z})";
        else
            return "";
    }
}