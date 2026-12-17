using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Helion.World.Entities.Definition.States;

public class EntityStates
{
    public int FrameCount { get; set; }
    public Dictionary<string, int> Labels = new(StringComparer.OrdinalIgnoreCase);

    public bool TryGetFrameByLabel(string label, [NotNullWhen(true)] out EntityFrame? frame)
    {
        if (!Labels.TryGetValue(label, out var index))
        {
            frame = null;
            return false;
        }

        frame = WorldStatic.Frames[index];
        return true;
    }
}
