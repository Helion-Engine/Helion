using Helion.Geometry;
using Helion.Geometry.Boxes;
using Helion.Geometry.Segments;
using Helion.Geometry.Vectors;
using Helion.Graphics;
using Helion.Graphics.Geometry;
using Helion.Layer.Worlds.StatusBar;
using Helion.Render.Common;
using Helion.Render.Common.Context;
using Helion.Render.Common.Enums;
using Helion.Render.Common.Renderers;
using Helion.Render.Common.Textures;
using Helion.Render.OpenGL.Commands;
using Helion.Render.OpenGL.Texture.Fonts;
using Helion.Resources;
using Helion.Resources.Archives.Collection;
using Helion.Resources.Definitions.Zdoom;
using Helion.Util.Extensions;
using Helion.Util.Profiling;
using Helion.Util.Profiling.Timers;
using System;
using System.Collections.Generic;
using Font = Helion.Graphics.Fonts.Font;

namespace Helion.Render.OpenGL;

public class GLHudRenderContext : IHudRenderContext
{
    private readonly RenderCommands m_commands;
    private readonly Stack<ResolutionInfo> m_resolutionInfos = new();
    private readonly ArchiveCollection m_archiveCollection;
    private readonly IProfilerRenderCounts m_profileRenderCounts;
    public IRendererTextureManager Textures { get; }
    public ref DrawCounts GetRenderDrawCounts() => ref m_profileRenderCounts.GetDrawCounts();
    public ref DrawCounts GetRenderVertexCounts() => ref m_profileRenderCounts.GetVertexCounts();
    public Profiler Profiler { get; private set; }
    public StatusBarRenderer StatusBarRenderer { get; private set; }
    public ArchiveCollection ArchiveCollection => m_archiveCollection;
    private HudRenderContext? m_context;

    public Dimension Dimension
    {
        get
        {
            if (m_resolutionInfos.TryPeek(out var info))
                return info.VirtualDimensions;
            return m_context?.Dimension ?? (800, 600);
        }
    }

    public Dimension WindowDimension => m_context?.Dimension ?? (800, 600);

    public GLHudRenderContext(ArchiveCollection archiveCollection, RenderCommands commands,
        IRendererTextureManager textureManager, IProfilerRenderCounts profileRenderCounts, Profiler profiler, StatusBarRenderer statusBarRenderer)
    {
        m_archiveCollection = archiveCollection;
        m_commands = commands;
        m_profileRenderCounts = profileRenderCounts;
        Textures = textureManager;
        Profiler = profiler;
        StatusBarRenderer = statusBarRenderer;
    }

    internal void Begin(HudRenderContext context)
    {
        m_context = context;
        m_commands.Viewport(m_commands.WindowDimension);
        m_commands.UpdateRenderDimension(m_commands.WindowDimension, m_commands.WindowDimension);
    }

    public void Clear(Color color, float alpha)
    {
        if (m_context == null)
            return;

        Dimension dim = m_commands.WindowDimension;
        m_commands.FillRect(new((0, 0), (dim.Vector)), color, alpha);
    }

    public void Clear(Box2I box, Color color, float alpha)
    {
        if (m_context == null)
            return;

        var imageBox = new ImageBox2I(box.Min, box.Max);
        m_commands.FillRect(imageBox, color, alpha);
    }

    public void Point(Vec2I point, Color color, Align window = Align.TopLeft, float alpha = 1.0f)
    {
        // Not implemented in the legacy renderer.
    }

    public void Points(Vec2I[] points, Color color, Align window = Align.TopLeft, float alpha = 1.0f)
    {
        // Not implemented in the legacy renderer.
    }

    public void Line(Seg2D seg, Color color, Align window = Align.TopLeft)
    {
        // Not implemented in the legacy renderer.
    }

    public void Lines(Seg2D[] segs, Color color, Align window = Align.TopLeft)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawBox(HudBox box, Color color, Align window = Align.TopLeft, Align anchor = Align.TopLeft, float alpha = 1.0f)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawBoxes(HudBox[] boxes, Color color, Align window = Align.TopLeft, Align anchor = Align.TopLeft, float alpha = 1.0f)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillBox(HudBox box, Color color, Align window = Align.TopLeft, Align anchor = Align.TopLeft, float alpha = 1.0f)
    {
        if (m_context == null)
            return;

        Vec2I origin = box.Min;
        Dimension dim = box.Dimension;
        Vec2I pos = GetDrawingCoordinateFromAlign(origin.X, origin.Y, dim.Width, dim.Height, window, anchor);

        ImageBox2I imgBox = new(pos, pos + dim.Vector);
        m_commands.FillRect(imgBox, color, alpha);
    }

    public void FillBoxes(HudBox[] boxes, Color color, Align window = Align.TopLeft, Align anchor = Align.TopLeft, float alpha = 1.0f)
    {
        // Not implemented in the legacy renderer.
    }

    public void Image(string texture, HudBox area, out HudBox drawArea, Align window = Align.TopLeft,
        Align anchor = Align.TopLeft, Align? both = null, ResourceNamespace resourceNamespace = ResourceNamespace.Global,
        Color? color = null, float scale = 1.0f, float alpha = 1.0f, int colorMapIndex = 0, int upscalingFactor = 1,
        BrightmapDefinition? brightmap = null, ImageBox2I? crop = null)
    {
        Image(texture, out drawArea, area, null, window, anchor, both, resourceNamespace, color, scale, alpha, false, colorMapIndex, upscalingFactor, brightmap, crop);
    }

    public void Image(string texture, Vec2I origin, out HudBox drawArea, Align window = Align.TopLeft,
        Align anchor = Align.TopLeft, Align? both = null, ResourceNamespace resourceNamespace = ResourceNamespace.Global,
        Color? color = null, float scale = 1.0f, float alpha = 1.0f, int colorMapIndex = 0, int upscalingFactor = 1,
        BrightmapDefinition? brightmap = null, ImageBox2I? crop = null)
    {
        Image(texture, out drawArea, null, origin, window, anchor, both, resourceNamespace, color, scale, alpha, false, colorMapIndex, upscalingFactor, brightmap, crop);
    }

    private void Image(string texture, out HudBox drawArea, HudBox? area = null, Vec2I? origin = null,
        Align window = Align.TopLeft, Align anchor = Align.TopLeft, Align? both = null,
        ResourceNamespace resourceNamespace = ResourceNamespace.Global, Color? color = null,
        float scale = 1.0f, float alpha = 1.0f, bool drawFuzz = false, int colorMapIndex = 0, int upscalingFactor = 1,
        BrightmapDefinition? brightmap = null, ImageBox2I? crop = null)
    {
        drawArea = default;

        if (m_context == null)
            return;

        window = both ?? window;
        anchor = both ?? anchor;

        Vec2I location = (origin?.X ?? area?.Left ?? 0, origin?.Y ?? area?.Top ?? 0);
        Dimension drawDim = (0, 0);
        
        if (area != null)
        {
            drawDim = area.Value.Dimension;
        }
        else if (crop != null)
        {
            drawDim = new Dimension(crop.Value.Width, crop.Value.Height);
        }
        else if (Textures.TryGet(texture, out var handle, resourceNamespace, upscalingFactor))
        {
            drawDim = handle.Dimension;
        }

        drawDim.Scale(scale / upscalingFactor);

        Vec2I pos = GetDrawingCoordinateFromAlign(location.X, location.Y, drawDim.Width, drawDim.Height,
            window, anchor);

        m_commands.DrawImage(texture, resourceNamespace, pos.X, pos.Y, drawDim.Width, drawDim.Height,
            color ?? Color.White, alpha, m_context.DrawColorMap, m_context.DrawFuzz, m_context.DrawPalette, colorMapIndex, brightmap, crop);

        drawArea = (location, location + drawDim.Vector);
    }

    public void Text(RenderableString str, Vec2I origin, Align window = Align.TopLeft, Align anchor = Align.TopLeft,
        Align? both = null, float alpha = 1)
    {
        window = both ?? window;
        anchor = both ?? anchor;
        Vec2I pos = GetDrawingCoordinateFromAlign(origin.X, origin.Y, str.DrawArea.Width, str.DrawArea.Height,
            window, anchor);
        m_commands.DrawText(str, pos.X, pos.Y, alpha, m_context?.DrawPalette ?? false);
    }

    public void Text(string text, string font, int fontSize, Vec2I origin, out Dimension drawArea,
        TextAlign textAlign = TextAlign.Left, Align window = Align.TopLeft, Align anchor = Align.TopLeft,
        Align? both = null, int maxWidth = Int32.MaxValue, int maxHeight = Int32.MaxValue, float scale = 1.0f,
        float alpha = 1.0f)
    {
        drawArea = default;

        if (m_context == null)
            return;

        window = both ?? window;
        anchor = both ?? anchor;

        Font? fontObject = m_archiveCollection.GetFont(font);
        if (fontObject == null)
            return;

        int scaledFontSize = (int)(fontSize * scale);
        var renderableString = RenderableString.Get(text, fontObject, scaledFontSize, textAlign, maxWidth);
        drawArea = renderableString.DrawArea;

        Vec2I pos = GetDrawingCoordinateFromAlign(origin.X, origin.Y, drawArea.Width, drawArea.Height,
            window, anchor);

        m_commands.DrawText(renderableString, pos.X, pos.Y, 1.0f, m_context.DrawPalette);
    }

    public void Text(ReadOnlySpan<char> text, string font, int fontSize, Vec2I origin, out Dimension drawArea,
        TextAlign textAlign = TextAlign.Left, Align window = Align.TopLeft, Align anchor = Align.TopLeft,
        Align? both = null, int maxWidth = int.MaxValue, int maxHeight = int.MaxValue, Color? color = null,
        float scale = 1.0f, float alpha = 1.0f)
    {
        drawArea = default;
        if (m_context == null || text.Length == 0)
            return;

        Font? fontObject = m_archiveCollection.GetFont(font);
        if (fontObject == null)
            return;

        window = both ?? window;
        anchor = both ?? anchor;

        int scaledFontSize = (int)(fontSize * scale);

        var renderableString = RenderableString.Get(text, fontObject, scaledFontSize, textAlign, maxWidth, color);
        drawArea = renderableString.DrawArea;

        Vec2I pos = GetDrawingCoordinateFromAlign(origin.X, origin.Y, drawArea.Width, drawArea.Height,
            window, anchor);

        m_commands.DrawText(renderableString, pos.X, pos.Y, alpha, m_context.DrawPalette);
    }

    public int GetFontMaxHeight(string font, int defaultSize = 8)
    {
        var fontObj = m_archiveCollection.GetFont(font);
        if (fontObj == null || fontObj.IsTrueTypeFont)
            return defaultSize;

        return fontObj.MaxHeight / Math.Max(1, fontObj.UpscalingFactor);
    }

    public Dimension MeasureText(ReadOnlySpan<char> text, string font, int fontSize, int maxWidth = int.MaxValue,
        int maxHeight = int.MaxValue, float scale = 1.0f)
    {
        Font? fontObject = m_archiveCollection.GetFont(font);
        if (fontObject == null)
            return default;

        int scaledFontSize = (int)(fontSize * scale);
        var renderableString = RenderableString.Get(text, fontObject, scaledFontSize, TextAlign.Left, maxWidth);
        var drawArea = renderableString.DrawArea;
        renderableString.Free();
        return drawArea;
    }

    public void PushVirtualDimension(Dimension dimension, ResolutionScale? scale = null,
        float? aspectRatio = null)
    {
        ResolutionScale resolutionScale = scale ?? ResolutionScale.None;
        float ratio = aspectRatio ?? dimension.AspectRatio;
        ResolutionInfo resolutionInfo = new(dimension, resolutionScale, ratio);
        m_commands.SetVirtualResolution(resolutionInfo);
        m_resolutionInfos.Push(resolutionInfo);
    }

    public void PushAlpha(float alpha) => m_commands.SetAlpha(alpha);
    public void PopAlpha() => m_commands.SetAlpha(1);

    public void Offset(Vec2I offset, Action action)
    {
        var startOffset = m_commands.Offset;
        m_commands.SetOffset(offset);
        action();
        m_commands.SetOffset(startOffset);
    }

    public void AddOffset(Vec2I offset, Action action)
    {
        var startOffset = m_commands.Offset;
        m_commands.AddOffset(offset);
        action();
        m_commands.SetOffset(startOffset);
    }

    public void PushOffset(Vec2I offset) => m_commands.SetOffset(offset);
    public void AddOffset(Vec2I offset) => m_commands.AddOffset(offset);
    public void PopOffset() => m_commands.SetOffset(Vec2I.Zero);
    public Vec2I GetOffset() => m_commands.Offset;

    public void DrawPalette(bool set)
    {
        if (m_context != null)
            m_context.DrawPalette = set;
    }

    public void DrawColorMap(bool set)
    {
        if (m_context != null)
            m_context.DrawColorMap = set;
    }

    public void PopVirtualDimension()
    {
        if (m_resolutionInfos.TryPop(out _))
        {
            if (!m_resolutionInfos.Empty())
            {
                ResolutionInfo resolutionInfo = m_resolutionInfos.Peek();
                m_commands.SetVirtualResolution(resolutionInfo);
                return;
            }
        }

        ResolutionInfo windowResolutionInfo = new(Dimension, ResolutionScale.None, Dimension.AspectRatio);
        m_commands.SetVirtualResolution(windowResolutionInfo);
    }

    private Vec2I GetDrawingCoordinateFromAlign(int xOffset, int yOffset, int width, int height,
        Align windowAlign, Align imageAlign)
    {
        Vec2I offset = new Vec2I(xOffset, yOffset);
        Dimension window = Dimension;

        Vec2I windowPos = windowAlign switch
        {
            Align.TopLeft => new Vec2I(0, 0),
            Align.TopMiddle => new Vec2I(window.Width / 2, 0),
            Align.TopRight => new Vec2I(window.Width - 1, 0),
            Align.MiddleLeft => new Vec2I(0, window.Height / 2),
            Align.Center => new Vec2I(window.Width / 2, window.Height / 2),
            Align.MiddleRight => new Vec2I(window.Width - 1, window.Height / 2),
            Align.BottomLeft => new Vec2I(0, window.Height - 1),
            Align.BottomMiddle => new Vec2I(window.Width / 2, window.Height - 1),
            Align.BottomRight => new Vec2I(window.Width - 1, window.Height - 1),
            _ => throw new Exception($"Unsupported window alignment: {windowAlign}")
        };

        // This is relative to the window position.
        Vec2I imageOffset = imageAlign switch
        {
            Align.TopLeft => -new Vec2I(0, 0),
            Align.TopMiddle => -new Vec2I(width / 2, 0),
            Align.TopRight => -new Vec2I(width - 1, 0),
            Align.MiddleLeft => -new Vec2I(0, height / 2),
            Align.Center => -new Vec2I(width / 2, height / 2),
            Align.MiddleRight => -new Vec2I(width - 1, height / 2),
            Align.BottomLeft => -new Vec2I(0, height - 1),
            Align.BottomMiddle => -new Vec2I(width / 2, height - 1),
            Align.BottomRight => -new Vec2I(width - 1, height - 1),
            _ => throw new Exception($"Unsupported image alignment: {imageAlign}")
        };

        return windowPos + imageOffset + offset;
    }

    public void Dispose()
    {
        // Nothing to do
    }

    public void DrawHud()
    {
        m_commands.DrawHud();
    }

    public void BorderBox(HudBox box, Color color, int size)
    {
        HudBox topLine = new((box.TopLeft.X + size, box.TopLeft.Y), (box.TopRight.X - size, box.TopRight.Y + size));
        HudBox bottomLine = new((box.BottomLeft.X + size, box.BottomLeft.Y - size), (box.BottomRight.X - size, box.BottomRight.Y));
        HudBox leftLine = new(box.TopLeft, (box.BottomLeft.X + size, box.BottomLeft.Y));
        HudBox rightLine = new((box.TopRight.X - size, box.TopRight.Y), box.BottomRight);
        FillBox(topLine, color);
        FillBox(bottomLine, color);
        FillBox(leftLine, color);
        FillBox(rightLine, color);
    }
}
