using Helion.Resources;
using Helion.Resources.Definitions;
using System;

namespace Helion.Render.OpenGL.Renderers.Legacy.World.Sky;

readonly struct SkyKey(int id, SkyOptions options, ISkyOffset? offset) : IEquatable<SkyKey>
{
    public readonly int Id = id;
    public readonly SkyOptions Options = options;
    // This is unique based on reference since different implementations can return a different state at any time.
    public readonly ISkyOffset? Offset = offset;

    public override int GetHashCode()
    {
        return HashCode.Combine(Id, (int)Options, Offset);
    }

    public bool Equals(SkyKey other)
    {
        return Id == other.Id && Options == other.Options &&
            ReferenceEquals(Offset, other.Offset);
    }

    public override bool Equals(object? obj)
    {
        return obj is SkyKey key && Equals(key);
    }
}
