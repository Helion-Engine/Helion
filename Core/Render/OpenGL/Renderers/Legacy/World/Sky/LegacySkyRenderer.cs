using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Helion.Graphics;
using Helion.Render.OpenGL.Renderers.Legacy.World.Sky.Sphere;
using Helion.Render.OpenGL.Shared;
using Helion.Render.OpenGL.Texture.Legacy;
using Helion.Resources;
using Helion.Resources.Archives.Collection;
using Helion.Resources.Definitions;
using Helion.Util.Profiling.Timers;
using OpenTK.Graphics.OpenGL;
using static Helion.Util.Assertion.Assert;

namespace Helion.Render.OpenGL.Renderers.Legacy.World.Sky;

public class LegacySkyRenderer(ArchiveCollection archiveCollection, WorldRenderPrograms renderPrograms, LegacyGLTextureManager glTextureManager, RenderProfiler renderProfiler) : IDisposable
{
    private const int MaxSkyTextures = 255;

    public static readonly Dictionary<int, Image> GeneratedImages = [];

    private readonly ArchiveCollection m_archiveCollection = archiveCollection;
    private readonly WorldRenderPrograms m_renderPrograms = renderPrograms;
    private readonly LegacyGLTextureManager m_glTextureManager = glTextureManager;
    private readonly Dictionary<SkyKey, ISkyComponent> m_skyComponents = [];
    private readonly List<ISkyComponent> m_skyComponentsList = [];
    private readonly RenderProfiler m_renderProfiler = renderProfiler;

    ~LegacySkyRenderer()
    {
        FailedToDispose(this);
        ReleaseUnmanagedResources();
    }

    public void Reset()
    {
        for (int i = 0; i < m_skyComponentsList.Count; i++)
        {
            m_skyComponentsList[i].Clear();
            m_skyComponentsList[i].Dispose();
        }

        m_skyComponents.Clear();
        m_skyComponentsList.Clear();
        GeneratedImages.Clear();
    }

    public void Clear()
    {
        for (int i = 0; i < m_skyComponentsList.Count; i++)
            m_skyComponentsList[i].Clear();
    }

    public bool GetOrCreateSky(int? textureHandle, SkyOptions options, ISkyOffset? skyOffset, [NotNullWhen(true)] out ISkyComponent? sky)
    {
        if (m_skyComponents.Count >= MaxSkyTextures)
        {
            sky = null;
            return false;
        }

        textureHandle ??= m_archiveCollection.TextureManager.GetDefaultSkyTexture().Index;

        var key = new SkyKey(textureHandle.Value, options, skyOffset);
        if (m_skyComponents.TryGetValue(key, out sky))
            return true;

        sky = new SkySphereComponent(m_archiveCollection, m_renderPrograms, m_glTextureManager, textureHandle.Value, options, skyOffset);
        m_skyComponents[key] = sky;
        m_skyComponentsList.Add(sky);
        return true;
    }

    public void Add(SkyGeometryVertex[] data, int length, int? textureHandle, SkyOptions options, ISkyOffset? offset)
    {
        if (!GetOrCreateSky(textureHandle, options, offset, out var sky))
            return;

        sky.Add(data, length);
    }

    public void Render(RenderInfo renderInfo)
    {
        if (m_skyComponentsList.Count == 0)
            return;

        m_renderProfiler.WorldSkies.Start();
        GL.Enable(EnableCap.StencilTest);
        GL.StencilMask(0xFF);
        GL.StencilOp(StencilOp.Keep, StencilOp.Keep, StencilOp.Replace);

        int index = 1;
        for (int i = 0; i < m_skyComponentsList.Count; i++)
        {
            ISkyComponent sky = m_skyComponentsList[i];
            if (!sky.HasGeometry)
                continue;

            int stencilIndex = index++;

            GL.Clear(ClearBufferMask.StencilBufferBit);
            GL.ColorMask(false, false, false, false);
            GL.StencilFunc(StencilFunction.Always, stencilIndex, 0xFF);

            sky.RenderWorldGeometry(renderInfo);

            GL.ColorMask(true, true, true, true);
            GL.StencilFunc(StencilFunction.Equal, stencilIndex, 0xFF);
            GL.Disable(EnableCap.DepthTest);

            sky.RenderSky(renderInfo);
                
            GL.Enable(EnableCap.DepthTest);
            m_renderProfiler.DrawCounts.Skies++;
            m_renderProfiler.VertexCounts.Skies += sky.Vbo.Count;
        }

        GL.Disable(EnableCap.StencilTest);
        m_renderProfiler.WorldSkies.Stop();
    }

    public void Dispose()
    {
        ReleaseUnmanagedResources();
        GC.SuppressFinalize(this);
    }

    private void ReleaseUnmanagedResources()
    {
        for (int i = 0; i < m_skyComponentsList.Count; i++)
            m_skyComponentsList[i].Dispose();

        m_skyComponents.Clear();
    }
}
