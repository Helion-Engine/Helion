using Helion.Audio;
using Helion.Maps.Specials;
using Helion.Resources.Definitions.Decorate.States;
using Helion.Util;
using Helion.Util.Extensions;
using Helion.World.Sound;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static Helion.Util.Assertion.Assert;

namespace Helion.Resources.Definitions.Decorate.Parser;

/// <summary>
/// Handles parsing of the states section of a definition.
/// </summary>
public partial class DecorateParser
{
    private static readonly HashSet<string> FramePropertyKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "BRIGHT", "CANRAISE", "FAST", "LIGHT", "NODELAY", "OFFSET", "SLOW",
    };

    private readonly Dictionary<string, object> ParamConstants = new(StringComparer.OrdinalIgnoreCase)
    {
        {"CHAN_AUTO", (int)SoundChannel.Auto },
        {"CHAN_WEAPON", (int)SoundChannel.Weapon },
        {"CHAN_VOICE", (int)SoundChannel.Voice },
        {"CHAN_ITEM", (int)SoundChannel.Item },
        {"CHAN_BODY", (int)SoundChannel.Default },
        {"CHAN_5", (int)SoundChannel.Channel5 },
        {"CHAN_6", (int)SoundChannel.Channel6 },
        {"CHAN_7", (int)SoundChannel.Channel7 },

        {"CHANF_DEFAULT", (int)ZDoomSoundFlags.Default },
        {"CHANF_LISTENERZ", (int)ZDoomSoundFlags.ListenerZ },
        {"CHANF_MAYBE_LOCAL", (int)ZDoomSoundFlags.MaybeLocal },
        {"CHANF_UI", (int)ZDoomSoundFlags.Ui },
        {"CHANF_NOPAUSE", (int)ZDoomSoundFlags.NoPause },
        {"CHANF_LOOP", (int)ZDoomSoundFlags.Loop },
        {"CHANF_OVERLAP", (int)ZDoomSoundFlags.Overlap },
        {"CHANF_LOCAL", (int)ZDoomSoundFlags.Local },
        {"CHANF_NOSTOP", (int)ZDoomSoundFlags.NoStop },
        {"CHANF_FORCE", (int)ZDoomSoundFlags.Force },
        {"CHANF_LOOPING", (int)ZDoomSoundFlags.Looping },

        {"ATTN_NONE", ZDoomAttenuation.None },
        {"ATTN_NORM", ZDoomAttenuation.Normal },
        {"ATTN_IDLE", ZDoomAttenuation.Idle },
        {"ATTN_STATIC", ZDoomAttenuation.Static },
    };

    private static bool IsValidFrameLetter(char frame)
    {
        return frame == '#' || frame == '-' || frame == '_' || frame == '\\' ||
               (frame >= '[' && frame <= ']') ||
               (frame >= '0' && frame <= '9') ||
               (frame >= 'A' && frame <= 'Z') ||
               (frame >= 'a' && frame <= 'z');
    }

    private static bool TryGetStateBranch(string text, out ActorStateBranch branchType)
    {
        switch (text.ToUpperInvariant())
        {
        case "FAIL":
            branchType = ActorStateBranch.Fail;
            return true;
        case "GOTO":
            branchType = ActorStateBranch.Goto;
            return true;
        case "LOOP":
            branchType = ActorStateBranch.Loop;
            return true;
        case "STOP":
            branchType = ActorStateBranch.Stop;
            return true;
        case "WAIT":
            branchType = ActorStateBranch.Wait;
            return true;
        }

        branchType = ActorStateBranch.None;
        return false;
    }

    private void CreateActorStateLabel(string label)
    {
        m_immediatelySeenLabel = label;
        m_currentDefinition.States.Labels[label] = m_frameIndex;
    }

    private int ConsumeActorFrameTicks()
    {
        if (ConsumeIf("random"))
        {
            // We don't check for negative numbers because it's probably
            // not allowed.
            Consume('(');
            int low = ConsumeInteger();
            Consume(',');
            int high = ConsumeInteger();
            Consume(')');

            // Right now we don't support random. I don't know if we ever
            // want to until a lot of stuff is implemented because it would
            // be a pain to do prediction with. Therefore we'll just take
            // the average of it.
            (int min, int max) = MathHelper.MinMax(low, high);
            return (min + max) / 2;
        }

        int tickAmount = ConsumeSignedInteger();
        if (tickAmount < -1)
            throw MakeException($"No negative tick durations allowed (unless it is -1) on actor '{m_currentDefinition.Name}'");
        return tickAmount;
    }

    private ActorFrameProperties ConsumeActorFrameKeywordsIfAny()
    {
        ActorFrameProperties properties = new ActorFrameProperties();

        // These can probably come in any order, so we'll need a looping
        // dictionary. Apparently we have to watch out for new lines when
        // dealing with `fast` and `slow`.
        while (true)
        {
            string? value = PeekCurrentText();
            if (value == null)
                throw MakeException($"Ran out of tokens when reading actor frame properties on actor '{m_currentDefinition.Name}'");

            string upperKeyword = value.ToUpperInvariant();
            if (!FramePropertyKeywords.Contains(upperKeyword))
                break;

            // Note: In the future we will need to possibly *not* consume
            // if its 'fast' or 'slow' and on another line since that may
            // be a valid sprite frame. This is why we moved the string
            // consumer into each block because some of them might not do
            // consumption (whenever we get around to implementing that).
            switch (upperKeyword)
            {
            case "BRIGHT":
                ConsumeString();
                properties.Bright = true;
                break;
            case "CANRAISE":
                ConsumeString();
                properties.CanRaise = true;
                break;
            case "FAST":
                // TODO: Make sure it's on the same line (ex: if it's a sprite).
                ConsumeString();
                properties.Fast = true;
                break;
            case "LIGHT":
                ConsumeString();
                Consume('(');
                properties.Light = ConsumeString();
                Consume(')');
                break;
            case "NODELAY":
                ConsumeString();
                properties.NoDelay = true;
                break;
            case "OFFSET":
                ConsumeString();
                Consume('(');
                int x = ConsumeSignedInteger();
                Consume(',');
                int y = ConsumeSignedInteger();
                Consume(')');
                properties.Offset = (x, y);
                break;
            case "SLOW":
                ConsumeString();
                // TODO: Make sure it's on the same line (ex: if it's a sprite).
                properties.Slow = true;
                break;
            }
        }

        return properties;
    }

    private void ConsumeActorStateFrames(string sprite)
    {
        string frames = ConsumeString();
        int ticks = ConsumeActorFrameTicks();
        ActorFrameProperties properties = ConsumeActorFrameKeywordsIfAny();
        ActorActionFunction? actionFunction = ConsumeActionFunctionIfAny();

        foreach (char frame in frames)
        {
            if (!IsValidFrameLetter(frame))
                throw MakeException($"Invalid actor frame letter: {frame} (ascii ordinal {(int)frame})");

            ActorFrame actorFrame = new ActorFrame(sprite, frame - 'A', ticks, properties, actionFunction);
            m_currentDefinition.States.Frames.Add(actorFrame);
            m_frameIndex++;
        }
    }

    private readonly List<object> m_argList = new();
    private readonly StringBuilder m_argStringBuilder = new();

    private object[] ConsumeActionFunctionArguments()
    {
        if (!ConsumeIf('('))
            return [];

        const string quote = "\"";
        m_argList.Clear();
        m_argStringBuilder.Clear();

        // For now we're just going to consume everything, and will do an
        // implementation later when we can make an AST.
        int rightParenToFind = 1;
        while (rightParenToFind > 0)
        {
            m_argStringBuilder.Clear();
            if (ConsumeIf(')'))
            {
                rightParenToFind--;
                continue;
            }

            if (ConsumeIf('('))
            {
                rightParenToFind++;
                continue;
            }

            if (ConsumeIf(','))
                continue;

            if (ConsumeIf(quote))
            {
                while (true)
                {
                    string text = ConsumeString();
                    if (text == quote)
                        break;

                    m_argStringBuilder.Append(text);
                }
            }
            else
            {
                var param = ConsumeActionParam();
                if (param.GetType() == typeof(int))
                    param = ParseIntParams(param);

                m_argList.Add(param);
                continue;
            }

            m_argList.Add(m_argStringBuilder.ToString());
        }

        if (m_argList.Count == 0)
            return [];

        return [.. m_argList];
    }

    private object ParseIntParams(object param)
    {
        var intParam = (int)param;
        while (Peek('|'))
        {
            Consume();
            var nextParam = ConsumeActionParam();
            if (nextParam.GetType() != typeof(int))
                throw MakeException("Expect int or int type constant for flags");
            intParam |= (int)nextParam;
        }
        param = intParam;
        return param;
    }

    private object ConsumeActionParam()
    {
        var text = PeekCurrentText();
        if (text != null && ParamConstants.TryGetValue(text, out var value))
        {
            ConsumeString();
            return value;
        }

        int? iValue = ConsumeIfInt();
        if (iValue != null)
            return iValue;
        double? dValue = ConsumeIfFloat();
        if (dValue != null)
            return dValue;

        return ConsumeString();
    }

    private ActorActionFunction? ConsumeActionFunctionIfAny()
    {
        var text = PeekCurrentText() ?? throw MakeException($"Ran out of tokens when reading an actor frame action function on actor '{m_currentDefinition.Name}'");

        // It is possible that no such action function exists and we would be reading a label or frame.
        if (text.StartsWithIgnoreCase("A_") || text.StartsWithIgnoreCase("MBF21_") || ActionSpecialHelper.Exists(text))
        {
            string functionName = string.Intern(ConsumeIdentifier());
            return new ActorActionFunction(functionName, ConsumeActionFunctionArguments());
        }

        return null;
    }

    private void HandleLabelOverride(ActorStateBranch branchType)
    {
        string upperImmediateLabel = m_immediatelySeenLabel?.ToUpperInvariant() ?? "";
        Invariant(!upperImmediateLabel.Empty(), "Forgot to set immediate label when parsing actor states");

        if (branchType != ActorStateBranch.Goto)
        {
            // This assumes no one will ever use Wait/Fail/Loop for flow
            // overriding, and if they do then we will kill the state.
            // No one should be doing that anyways.
            m_currentDefinition.States.FlowOverrides[upperImmediateLabel] = new ActorFlowOverride();
            return;
        }

        string label = ConsumeIdentifier();
        string? parent = null;
        int? offset = null;

        if (ConsumeIf(':'))
        {
            Consume(':');
            parent = label;
            label = ConsumeString();
        }

        if (ConsumeIf('+'))
            offset = ConsumeInteger();

        ActorFlowOverride gotoOverride = new ActorFlowOverride(label, parent, offset);
        m_currentDefinition.States.FlowOverrides[upperImmediateLabel] = gotoOverride;
    }

    private void HandleFrameGotoFlowControl(ActorFrame frame, ActorStateBranch branchType)
    {
        string parent = "";
        string label = ConsumeIdentifier();
        int offset = 0;

        if (ConsumeIf(':'))
        {
            Consume(':');
            parent = label;
            label = ConsumeString();
        }

        if (ConsumeIf('+'))
            offset = ConsumeInteger();

        frame.FlowControl = new ActorFlowControl(branchType, parent, label, offset);
    }

    private void ApplyStateBranch(ActorStateBranch branchType)
    {
        if (m_immediatelySeenLabel != null)
        {
            HandleLabelOverride(branchType);
            return;
        }

        if (m_currentDefinition.States.Frames.Empty())
            throw MakeException("Cannot have a flow control label when no frames were defined");

        ActorFrame frame = m_currentDefinition.States.Frames.Last();

        if (branchType != ActorStateBranch.Goto)
        {
            frame.FlowControl = new ActorFlowControl(branchType);
            return;
        }

        HandleFrameGotoFlowControl(frame, branchType);
    }

    private void ConsumeActorStateElement()
    {
        // TODO: Need to eventually support periods like "Some.Label".
        string text = string.Intern(ConsumeString());

        if (TryGetStateBranch(text, out ActorStateBranch branchType))
        {
            ApplyStateBranch(branchType);
            m_immediatelySeenLabel = null;
        }
        else if (ConsumeIf(':'))
            CreateActorStateLabel(text);
        else
        {
            ConsumeActorStateFrames(text);
            m_immediatelySeenLabel = null;
        }
    }
}
