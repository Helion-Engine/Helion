using Helion.Util.Profiling.Timers;

namespace Helion.Render;

public interface IProfileRenderCounts
{
    public ref DrawCounts GetDrawCounts();
    public ref DrawCounts GetVertexCounts();
}