using System;
using Helion.Geometry.Boxes;
using Helion.Graphics;
using Helion.Render.Common.Context;
using Helion.Render.Common.Renderers;
using Helion.Render.OpenGL.Commands;
using Helion.Render.OpenGL.Commands.Types;
using Helion.Util.Profiling;
using Helion.Window;
using Helion.World;

namespace Helion.Render.OpenGL;

public class GLRenderableSurfaceContext : IRenderableSurfaceContext
{
    public IRenderableSurface Surface { get; }
    public bool ReverseZ { get; }
    public readonly RenderCommands Commands;
    private readonly IWindow m_window;
    private readonly Renderer m_renderer;
    private readonly GLHudRenderContext m_hudRenderContext;
    private readonly GLWorldRenderContext m_worldRenderContext;
    private Box2I m_viewport;

    internal GLRenderableSurfaceContext(Renderer renderer, GLSurface surface, Profiler profiler, bool reverseZ)
    {
        m_renderer = renderer;
        Surface = surface;
        Commands = new(renderer.m_config, renderer.RenderDimension, renderer.Window.ClientDimension, renderer.DrawInfo, renderer.m_fpsTracker);
        m_hudRenderContext = new(renderer.m_archiveCollection, Commands, renderer.Textures, renderer, profiler, renderer.StatusBarRenderer);
        m_worldRenderContext = new(Commands);
        m_window = renderer.Window;
        ReverseZ = reverseZ;
    }

    internal void Begin()
    {
        Commands.UpdateRenderDimension(m_renderer.RenderDimension, m_renderer.Window.ClientDimension);
        Commands.Begin();
    }

    public void Clear(Color color, bool depth, bool stencil)
    {
        Commands.Clear(color, depth, stencil);
    }

    public void ClearDepth()
    {
        Commands.ClearDepth();
    }

    public void ClearStencil()
    {
        // Not used.
    }

    public void Viewport(Box2I area)
    {
        m_viewport = area;
        Commands.Viewport((area.Width, area.Height), area.Min);
    }

    public void Viewport(Box2I area, Action action)
    {
        Box2I oldViewport = m_viewport;

        Viewport(area);
        action();

        m_viewport = oldViewport;
    }

    public void Scissor(Box2I area)
    {
        Commands.Scissor(area, ScissorEnable.KeepState);
    }

    public void Scissor(Box2I area, bool enable)
    {
        Commands.Scissor(area, enable ? ScissorEnable.Enable : ScissorEnable.Disable);
    }

    public void DepthTest(bool enable)
    {
        Commands.DepthTest(enable);
    }

    public void DrawVirtualFrameBuffer()
    {
        Commands.DrawVirtualFrameBuffer();
    }

    public void SetReverseZ(bool enable)
    {
        Commands.SetReverseZ(enable);
    }

    public void Hud(HudRenderContext context, Action<IHudRenderContext> action)
    {
        m_hudRenderContext.Begin(context);
        action(m_hudRenderContext);
    }

    public void World(WorldRenderContext context, Action<IWorldRenderContext> action)
    {
        m_worldRenderContext.Begin(context);
        action(m_worldRenderContext);
    }

    public void Automap(WorldRenderContext context, Action<IWorldRenderContext> action)
    {
        m_worldRenderContext.Begin(context);
        action(m_worldRenderContext);
    }

    public void HandleTransition(TransitionType type, float? progress, bool? init) => Commands.HandleTransition(type, progress, init);
}
