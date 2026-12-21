using System;
using Helion.Geometry.Boxes;
using Helion.Graphics;
using Helion.Render.Common.Context;
using Helion.World;

namespace Helion.Render.Common.Renderers;

/// <summary>
/// A renderable surface context which maintains state while allowing calls
/// to rendering submodules.
/// </summary>
public interface IRenderableSurfaceContext
{
    /// <summary>
    /// The surface this was created from.
    /// </summary>
    IRenderableSurface Surface { get; }

    bool ReverseZ { get; }

    /// <summary>
    /// Clears the color, depth, and stencil buffer based on what the
    /// arguments are set to.
    /// </summary>
    /// <param name="color">The color to clear.</param>
    /// <param name="depth">True to clear the depth buffer.</param>
    /// <param name="stencil">True to clear the stencil buffer.</param>
    void Clear(Color color, bool depth, bool stencil);

    /// <summary>
    /// Clears the depth buffer only.
    /// </summary>
    void ClearDepth();

    /// <summary>
    /// Clears the stencil buffer only.
    /// </summary>
    void ClearStencil();

    /// <summary>
    /// Sets the viewport to the area specified.
    /// </summary>
    /// <param name="area">The restricted viewport area.</param>
    void Viewport(Box2I area);

    /// <summary>
    /// Sets the viewport to the area specified, runs the action, then
    /// restores back to the area before this call.
    /// </summary>
    /// <param name="area">The restricted viewport area.</param>
    /// <param name="action">The actions to run with the new area.</param>
    void Viewport(Box2I area, Action action);

    /// <summary>
    /// Sets the scissor to the area specified.
    /// </summary>
    /// <param name="area">The restricted scissor area.</param>
    void Scissor(Box2I area);

    /// <summary>
    /// Sets the scissor to the area specified, runs the action, then
    /// restores back to the area before this call.
    /// </summary>
    /// <param name="area">The restricted scissor area.</param>
    /// <param name="enable">If scissor should be applied to the restricted area.</param>
    void Scissor(Box2I area, bool enable);

    /// <summary>
    /// Enables/disables depth test
    /// </summary>
    /// <param name="enable">True to enable depth test.</param>
    void DepthTest(bool enable);

    void SetReverseZ(bool enable);

    /// <summary>
    /// Begins hud rendering actions.
    /// </summary>
    /// <param name="context">Contextual rendering information.</param>
    /// <param name="action">The hud rendering actions to issue.</param>
    void Hud(HudRenderContext context, Action<IHudRenderContext> action);

    /// <summary>
    /// Begins world rendering actions.
    /// </summary>
    /// <param name="context">Contextual rendering information.</param>
    /// <param name="action">The world rendering actions to issue.</param>
    void World(WorldRenderContext context, Action<IWorldRenderContext> action);

    void Automap(WorldRenderContext context, Action<IWorldRenderContext> action);

    void DrawVirtualFrameBuffer();

    void HandleTransition(TransitionType type, float? progress, bool? init);
}
