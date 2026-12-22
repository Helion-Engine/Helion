using System;

namespace Helion.World.Entities.Definition.States;

public class FrameArgs
{
    private enum ArgType
    {
        Undefined,
        Int,
        Double,
        String
    }

    public static readonly FrameArgs Default = new();

    public readonly object[] Values;
    private readonly ArgType[] m_types;

    public FrameArgs()
    {
        Values = [];
        m_types = [];
    }

    public FrameArgs(object[] args)
    {
        Values = args;
        m_types = new ArgType[args.Length];

        for (int i = 0; i < args.Length; i++)
            m_types[i] = GetType(args[i]);
    }

    private static ArgType GetType(object obj)
    {
        Type type = obj.GetType();
        if (type == typeof(int))
            return ArgType.Int;
        else if (type == typeof(double))
            return ArgType.Double;
        else if (type == typeof(string))
            return ArgType.String;

        return ArgType.Undefined;
    }

    public int GetInt(uint index, int defaultValue = 0)
    {
        if (m_types.Length > index)
        {
            if (m_types[index] == ArgType.Double)
                return (int)(double)Values[index];

            if (m_types[index] == ArgType.Int)
                return (int)Values[index];
        }

        return defaultValue;
    }

    public double GetDouble(uint index, double defaultValue = 0)
    {
        if (m_types.Length > index)
        {
            if (m_types[index] == ArgType.Double)
                return (double)Values[index];

            if (m_types[index] == ArgType.Int)
                return (int)Values[index];
        }

        return defaultValue;
    }

    public string GetString(uint index, string defaultValue = "")
    {
        if (m_types.Length > index && m_types[index] == ArgType.String)
            return (string)Values[index];

        return defaultValue;
    }
}
