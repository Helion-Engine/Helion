using System;
using System.Diagnostics.CodeAnalysis;

namespace Helion.Dehacked;

public readonly struct AmmoKey(int ammoNumber, bool box) : IEquatable<AmmoKey>
{
    public readonly int AmmoNumber = ammoNumber;
    public readonly bool Box = box;

    public override int GetHashCode()
    {
        return HashCode.Combine(AmmoNumber, Box);
    }

    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        if (obj is AmmoKey key)
            return key.AmmoNumber == AmmoNumber && key.Box == Box;
        return false;
    }

    public bool Equals(AmmoKey other)
    {
        return other.AmmoNumber == AmmoNumber && other.Box == Box;
    }

    public static bool operator ==(AmmoKey left, AmmoKey right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(AmmoKey left, AmmoKey right)
    {
        return !(left == right);
    }
}
