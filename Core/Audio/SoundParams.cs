using Helion.Resources.Definitions.SoundInfo;
using Helion.World.Sound;

namespace Helion.Audio;

// TODO these values are all test values that sound ok for now
public struct SoundParams(ISoundSource soundSource, bool loop = false, Attenuation attenuation = Attenuation.Default, float volume = SoundParams.MaxVolume,
    SoundType type = SoundType.Default, SoundChannel channel = SoundChannel.Default, SoundContext context = default, float attenuationFactor = 1f, float pitch = 1f, float offsetNormalized = 0f)
{
    public const float MaxVolume = 1.0f;
    public const float DefaultRolloff = 2.5f;
    public const float DefaultReference = 296.0f;
    public const float DefaultMaxDistance = 1752.0f;
    public const float DefaultRadius = 32.0f;

    public ISoundSource SoundSource { get; set; } = soundSource;
    public bool Loop { get; set; } = loop;
    public bool Relative { get; set; }
    public float Volume { get; set; } = volume;
    public float AttenuationFactor { get; set; } = attenuationFactor;
    public float Pitch { get; set; } = pitch;
    public float OffsetNormalized { get; set; } = offsetNormalized;
    public Attenuation Attenuation { get; set; } = attenuation;
    public SoundType SoundType { get; set; } = type;
    public SoundChannel Channel { get; set; } = channel;
    public SoundContext Context { get; set; } = context;
}
