using BdoTimers.Core.Model;
using BdoTimers.Core.Seed;
using BdoTimers.Core.Storage;
using BdoTimers.Core.Text;

namespace BdoTimers.App.ViewModels.Panels;

/// <summary>Private timer settings; the scheduler continues using the saved timer until they are saved.</summary>
/// <param name="isNew">Saving adds the timer; until then nothing else knows it.</param>
public sealed class TimerEditor(AppServices services, TimerDef timer, bool isNew = false)
{
    public EditDraft<TimerDef> Draft { get; } = new(timer);
    public EditDraft<AppSettings> Settings { get; } = new(services.Settings.Current);
    public TimerDef Current => Draft.Current;
    public bool HasChanges => Draft.HasChanges || Settings.HasChanges;
    /// <summary>Voice lines are being generated on request; saving and closing don't wait for them.</summary>
    public bool IsGenerating { get; private set; }
    readonly HashSet<string> _pictures = timer.ImageFile is { } image ? [image] : [];
    public event Action? Changed;

    public void Modify(Func<TimerDef, TimerDef> change, string? key = null)
    {
        var next = change(Current);
        if (next.Scheduled is { } spec)
        {
            BdoTimers.Core.Scheduling.ScheduleMath.ValidateDateRange(spec.StartDate, spec.EndDate);
            BdoTimers.Core.Scheduling.ScheduleMath.ValidateEveryWeeks(spec.EveryWeeks);
        }
        Draft.Update(change, key);
        if (Current.ImageFile is { } picture) _pictures.Add(picture);
        Changed?.Invoke();
    }

    /// <summary>Makes the draft's voice lines, even while its voice is off.</summary>
    public async Task GenerateAsync()
    {
        if (IsGenerating) return;
        IsGenerating = true;
        Changed?.Invoke();
        try
        {
            var data = services.Timers.Current;
            var timers = (isNew ? data.Timers.Append(timer) : data.Timers).Select(t =>
            {
                if (t.Id != timer.Id) return t;
                var edited = Draft.Apply(t);
                return edited with { Enabled = true, Alerts = edited.Alerts with { Tts = edited.Alerts.Tts with { Enabled = true } } };
            }).Where(t => BossRegions.IsEligible(data, t));
            // Include shared lines with this timer's peers as well as its individual lines.
            var lines = SpeechLines.ForTimers(timers, services.Settings.Current.DefaultLeadTimesMinutes, services.Clock, timer.Id);
            await services.Tts.GenerateLinesAsync(lines, services.Settings.Current.TtsVoice, services.Settings.Current.TtsRate);
        }
        finally { IsGenerating = false; Changed?.Invoke(); }
    }

    public void Save()
    {
        if (isNew) services.Timers.Upsert(Current);
        else if (services.Timers.Current.Timers.Any(t => t.Id == timer.Id)) services.Timers.Modify(timer.Id, Draft.Apply);
        else throw new InvalidOperationException("This timer has ended or been removed.");
        if (Settings.HasChanges) services.Settings.Update(Settings.Apply);
        services.PrepareVoiceLines();
    }

    public void Close()
    {
        foreach (var picture in _pictures) services.Undo.ReleasePicture(picture);
    }
}
