using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Axiom.Audio;

/// <summary>Sends a mixer to the computer's sound output.</summary>
public sealed unsafe class Speaker : IDisposable
{
    private readonly SDL_AudioStream* stream;
    private GCHandle handle;

    private Speaker(SDL_AudioStream* stream, GCHandle handle)
    {
        this.stream = stream;
        this.handle = handle;
    }

    /// <summary>Returns null when the computer has no working sound output. The game then runs silent.</summary>
    public static Speaker? TryOpen(Mixer mixer)
    {
        if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) return null;
        var handle = GCHandle.Alloc(mixer);
        var format = new SDL_AudioSpec { format = SDL_AUDIO_F32, channels = 2, freq = Synth.Rate };
        var stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &format, &Fill, GCHandle.ToIntPtr(handle));
        if (stream == null) { handle.Free(); return null; }
        SDL_ResumeAudioStreamDevice(stream);
        return new(stream, handle);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Fill(nint user, SDL_AudioStream* stream, int needed, int total)
    {
        var mixer = (Mixer)GCHandle.FromIntPtr(user).Target!;
        Span<float> buffer = stackalloc float[1024];
        fixed (float* data = buffer)
            for (int left = needed / sizeof(float); left > 0; left -= buffer.Length)
            {
                var part = buffer[..Math.Min((left + 1) & ~1, buffer.Length)];
                mixer.Mix(part);
                SDL_PutAudioStreamData(stream, (nint)data, part.Length * sizeof(float));
            }
    }

    public void Dispose()
    {
        SDL_DestroyAudioStream(stream);
        handle.Free();
    }
}
