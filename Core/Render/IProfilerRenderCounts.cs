using Helion.Util.Profiling.Timers;

namespace Helion.Render;

public interface IProfilerRenderCounts
{
    public ref DrawCounts GetDrawCounts();
    public ref DrawCounts GetVertexCounts();
}