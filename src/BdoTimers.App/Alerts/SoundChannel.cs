using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using BdoTimers.Core.Diagnostics;
using BdoTimers.Core.Model;
using BdoTimers.Core.Sounds;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace BdoTimers.App.Alerts;

/// <summary>
/// Plays the alert sounds and the speech through Windows' own <c>PlaySound</c>, one at a time: a new one ends the one
/// that plays. NAudio only decodes, as its <c>WaveOut</c> crashes the process when sounds start and stop within
/// milliseconds of each other.
/// </summary>
/// <param name="speaker">Takes a WAV file to play in place of the last one, or null to end it; false when it can't.</param>
public sealed partial class SoundChannel(UserSounds userSounds, Func<byte[]?, bool>? speaker = null)
{
    /// <summary>A long sound of the player's own stops here, so the speech and the next alert aren't held up.</summary>
    static readonly TimeSpan LongestSound = TimeSpan.FromSeconds(15);

    /// <summary>Windows starts a sound a little after it is asked to and doesn't tell when it ended.</summary>
    static readonly TimeSpan StartDelay = TimeSpan.FromMilliseconds(150);

    readonly Func<byte[]?, bool> _speaker = speaker ?? PlayWave;
    readonly Dictionary<string, byte[]> _builtIns = [];
    readonly Lock _gate = new();
    // Ends the wait of the sound that plays, once another replaces it.
    TaskCompletionSource? _playing;
    // Windows reads the last sound from this memory until another replaces it.
    byte[]? _wave;

    /// <summary>
    /// Plays a sound key: the bundled WAV for a built-in key, the file for a user sound. A user sound that fails to
    /// open plays the built-in default instead. Completes when playback ends, is cancelled or gives way to another sound.
    /// </summary>
    public Task PlayAsync(string key, float volume, CancellationToken cancel = default) =>
        PlayAsync(() => Open(key), LongestSound, volume, cancel);

    /// <summary>Plays any audio (e.g. generated speech) the same way, then disposes it.</summary>
    public Task PlayAsync(WaveStream source, float volume, CancellationToken cancel = default) =>
        PlayAsync(() => source, null, volume, cancel);

    async Task PlayAsync(Func<WaveStream> open, TimeSpan? longest, float volume, CancellationToken cancel)
    {
        var (wave, length) = await Task.Run(() => Wave(open, longest, volume)).ConfigureAwait(false);
        var playing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (cancel.IsCancellationRequested) return;
            if (!_speaker(wave)) throw new InvalidOperationException("Windows couldn't play the sound");
            _playing?.SetResult();
            _playing = playing;
            _wave = wave;
        }
        await Task.WhenAny(Task.Delay(length + StartDelay, cancel), playing.Task).ConfigureAwait(false);
        lock (_gate)
        {
            if (_playing != playing) return;
            _playing = null;
            if (!cancel.IsCancellationRequested) return;
            _speaker(null);
            _wave = null;
        }
    }

    /// <summary>The audio as a 16-bit WAV file with the volume mixed in, and how long it plays.</summary>
    static (byte[] Wave, TimeSpan Length) Wave(Func<WaveStream> open, TimeSpan? longest, float volume)
    {
        using var source = open();
        var samples = source.ToSampleProvider();
        if (longest is { } limit) samples = samples.Take(limit);
        var loud = new VolumeSampleProvider(samples) { Volume = Math.Clamp(volume, 0f, 1f) }.ToWaveProvider16();
        using var file = new MemoryStream();
        WaveFileWriter.WriteWavFileToStream(file, loud);
        // Windows gets its address, so it has to stay where it is.
        var wave = GC.AllocateUninitializedArray<byte>((int)file.Length, pinned: true);
        file.GetBuffer().AsSpan(0, wave.Length).CopyTo(wave);
        return (wave, TimeSpan.FromSeconds((double)wave.Length / loud.WaveFormat.AverageBytesPerSecond));
    }

    /// <summary>True when the file decodes as audio; checked before a file is added to the user's sounds.</summary>
    public static bool CanDecode(string path)
    {
        try
        {
            using var reader = new AudioFileReader(path);
            return reader.TotalTime > TimeSpan.Zero;
        }
        // Decoders fail with many exception types (COM, format, IO); any of them means the file is unusable.
        catch (Exception)
        {
            return false;
        }
    }

    WaveStream Open(string key)
    {
        if (SoundKeys.IsBuiltIn(key)) return BuiltIn(key);
        var path = userSounds.PathFor(key);
        try { return new AudioFileReader(path); }
        catch (Exception ex)
        {
            Log.Error($"Sound file unreadable, playing the built-in default instead: {path}", ex);
            return BuiltIn(BuiltInSounds.Default);
        }
    }

    /// <summary>The bundled WAV, read once per key; alerts can play from several threads.</summary>
    WaveStream BuiltIn(string key)
    {
        byte[] bytes;
        lock (_builtIns)
        {
            if (!_builtIns.TryGetValue(key, out bytes!))
            {
                using var stream = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/Sounds/{key}.wav"))!.Stream;
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                _builtIns[key] = bytes = copy.ToArray();
            }
        }
        return new WaveFileReader(new MemoryStream(bytes));
    }

    static unsafe bool PlayWave(byte[]? pinned)
    {
        const uint async = 0x1, noDefault = 0x2, memory = 0x4;
        // PlaySound answers before it opens the device, so a missing one is noticed here.
        if (pinned is not null && waveOutGetNumDevs() == 0) return false;
        fixed (byte* sound = pinned) return PlaySound(sound, 0, async | noDefault | memory);
    }

    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool PlaySound(byte* sound, nint module, uint flags);

    [LibraryImport("winmm.dll")]
    private static partial uint waveOutGetNumDevs();
}
