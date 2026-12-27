using System.IO;
using BdoTimers.App.Alerts;
using BdoTimers.Core.Sounds;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace BdoTimers.App.Tests;

public sealed class SoundChannelTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("bdo-sound-").FullName;
    readonly List<byte[]?> _heard = [];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    SoundChannel Channel(bool works = true) => new(new UserSounds(_folder), wave =>
    {
        lock (_heard) _heard.Add(wave);
        return works;
    });

    /// <summary>A full-scale tone in the player's sounds.</summary>
    string UserSound(double seconds)
    {
        var key = $"tone-{seconds}.wav";
        WaveFileWriter.CreateWaveFile16(Path.Combine(_folder, key), Tone(seconds));
        return key;
    }

    static ISampleProvider Tone(double seconds) =>
        new SignalGenerator(8000, 1) { Gain = 1, Type = SignalGeneratorType.Square }.Take(TimeSpan.FromSeconds(seconds));

    static WaveStream Speech(double seconds) =>
        new RawSourceWaveStream(new MemoryStream(new byte[(int)(24000 * seconds) * sizeof(float)]), WaveFormat.CreateIeeeFloatWaveFormat(24000, 1));

    static (TimeSpan Length, float Peak) Read(byte[]? wave)
    {
        using var reader = new WaveFileReader(new MemoryStream(wave!));
        var peak = 0f;
        while (reader.ReadNextSampleFrame() is { } frame) peak = Math.Max(peak, frame.Max(Math.Abs));
        return (reader.TotalTime, peak);
    }

    static Task Soon(Task task) => task.WaitAsync(TimeSpan.FromSeconds(10));

    async Task Heard(int count)
    {
        for (var i = 0; i < 500; i++)
        {
            lock (_heard) if (_heard.Count >= count) return;
            await Task.Delay(10);
        }
        Assert.Fail($"{count} calls to the speaker expected, {_heard.Count} made");
    }

    [Fact]
    public async Task A_sound_plays_at_its_volume_and_completes_when_it_ended()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Soon(Channel().PlayAsync(UserSound(.4), .25f));
        Assert.True(clock.Elapsed >= TimeSpan.FromSeconds(.4), $"completed after {clock.Elapsed}");
        var (length, peak) = Read(Assert.Single(_heard));
        Assert.Equal(.4, length.TotalSeconds, .01);
        Assert.Equal(.25, peak, .01);
    }

    [Fact]
    public async Task A_new_sound_ends_the_one_before_and_a_late_cancel_leaves_the_new_one_playing()
    {
        var channel = Channel();
        using var cancelled = new CancellationTokenSource();
        var first = channel.PlayAsync(UserSound(9), 1, cancelled.Token);
        await Heard(1);
        var second = channel.PlayAsync(Speech(1), 1);
        await Soon(first);
        cancelled.Cancel();
        await Soon(second);
        Assert.Equal(2, _heard.Count);
        Assert.DoesNotContain(null, _heard);
    }

    [Fact]
    public async Task Cancelling_stops_the_sound_and_one_cancelled_before_it_starts_is_never_heard()
    {
        var channel = Channel();
        using var cancel = new CancellationTokenSource();
        var playing = channel.PlayAsync(Speech(9), 1, cancel.Token);
        await Heard(1);
        cancel.Cancel();
        await Soon(playing);
        Assert.Null(_heard[1]);
        await Soon(channel.PlayAsync(Speech(9), 1, cancel.Token));
        Assert.Equal(2, _heard.Count);
    }

    [Fact]
    public async Task A_long_sound_is_cut_and_long_speech_is_not()
    {
        var channel = Channel();
        using var cancel = new CancellationTokenSource();
        var sound = channel.PlayAsync(UserSound(20), 1, cancel.Token);
        await Heard(1);
        var speech = channel.PlayAsync(Speech(20), 1, cancel.Token);
        await Heard(2);
        cancel.Cancel();
        await Soon(Task.WhenAll(sound, speech));
        Assert.Equal(15, Read(_heard[0]).Length.TotalSeconds, .01);
        Assert.Equal(20, Read(_heard[1]).Length.TotalSeconds, .01);
    }

    [Fact]
    public async Task A_sound_that_cannot_play_is_reported() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Soon(Channel(works: false).PlayAsync(UserSound(.1), 1)));

    /// <summary>
    /// On the real output, silent. NAudio's WaveOut ended the test process here. Without an output device, as on a
    /// build server, every sound is refused instead.
    /// </summary>
    [Fact]
    public async Task Bursts_of_sounds_leave_the_app_running()
    {
        var channel = new SoundChannel(new UserSounds(_folder));
        var key = UserSound(1);
        var refused = 0;
        async Task Play(Task playing)
        {
            try { await Soon(playing); }
            catch (InvalidOperationException) { Interlocked.Increment(ref refused); }
        }
        var all = new List<Task>();
        CancellationTokenSource? preview = null;
        for (var i = 0; i < 150; i++)
        {
            preview?.Cancel();
            preview = new CancellationTokenSource();
            all.Add(Play(channel.PlayAsync(key, 0, preview.Token)));
            if (i % 4 == 0) all.Add(Play(channel.PlayAsync(Speech(.1), 0)));
            await Task.Delay(Random.Shared.Next(12));
        }
        preview?.Cancel();
        await Task.WhenAll(all);
        if (WaveOut.DeviceCount > 0) Assert.Equal(0, refused);
    }
}
