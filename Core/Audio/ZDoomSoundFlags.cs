namespace Helion.Audio;

enum ZDoomSoundFlags
{
    Default = 0,        // No flags. Default.
    ListenerZ = 8,      // Play the sound from the listener's Z position instead of the caller's.
    MaybeLocal = 16,
    Ui = 32,            // Do not record sound in savegames.
    NoPause = 64,       // Do not pause this sound in menus.
    Loop = 256,
    NoStop = 4096,      // If the channel is occupied, do not play the sound.
    Overlap = 8192,     // Does not stop any sounds in the channel and instead plays over them.
    Local = 16384,      // only plays locally for the calling actor
    Transient = 32768,  // Sound isn't preserved in saves.
    Force = 65536,      // Play the sound even if it will be immediately paused upon doing so.
    Looping = Loop | NoStop // Combines CHANF_LOOP and CHANF_NOSTOP. It is equivalent to the looping parameter of A_PlaySound.
}
