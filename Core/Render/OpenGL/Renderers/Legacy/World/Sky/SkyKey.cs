using Helion.Resources.Definitions;
using System;

namespace Helion.Render.OpenGL.Renderers.Legacy.World.Sky;

readonly struct SkyKey(int id, SkyOptions options, ISkyOffset? offset) : IEquatable<SkyKey>
{
    public readonly int Id = id;
    public readonly SkyOptions Options = options;
    public readonly ISkyOffset? Offset = offset;

    public override int GetHashCode()
    {
        return HashCode.Combine(Id, (int)Options, Offset?.GetHashCode());
    }

    public bool Equals(SkyKey other)
    {
        if (Offset == null)
        {
            return Id == other.Id && Options == other.Options &&
                Offset == other.Offset;
        }

        return Id == other.Id && Options == other.Options &&
            Offset.Equals(other.Offset);
    }

    public override bool Equals(object? obj)
    {
        return obj is SkyKey key && Equals(key);
    }
}
