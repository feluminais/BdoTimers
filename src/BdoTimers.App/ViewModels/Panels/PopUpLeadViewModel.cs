using System.Globalization;
using BdoTimers.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BdoTimers.App.ViewModels.Panels;

/// <summary>An overlay pop-up's switch and how long before the time it shows, typed as a number and a unit.</summary>
public sealed partial class PopUpLeadViewModel : ObservableObject
{
    readonly Action<OverlayAlert> _apply;
    OverlayAlert _popUp;
    int _seconds;
    bool _loading;

    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private string _amount = "";
    [ObservableProperty] private Choice _unit;
    [ObservableProperty] private bool _amountInvalid;

    public IReadOnlyList<Choice> Units { get; } = [new("s", 1), new("min", 60)];

    public PopUpLeadViewModel(OverlayAlert popUp, Action<OverlayAlert> apply)
    {
        _apply = apply;
        _popUp = popUp;
        _unit = Units[1];
        Load(popUp);
    }

    /// <summary>Shows <paramref name="popUp"/> without saving it.</summary>
    public void Load(OverlayAlert popUp)
    {
        _loading = true;
        _popUp = popUp;
        _seconds = (int)popUp.Lead.TotalSeconds;
        var minutes = _seconds % 60 == 0;
        IsOn = popUp.Enabled;
        Unit = Units[minutes ? 1 : 0];
        Amount = (minutes ? _seconds / 60 : _seconds).ToString(CultureInfo.InvariantCulture);
        AmountInvalid = false;
        _loading = false;
    }

    partial void OnIsOnChanged(bool value) => Save();

    partial void OnAmountChanged(string value) => ReadLead();

    partial void OnUnitChanged(Choice value) => ReadLead();

    /// <summary>A lead that doesn't read keeps the last good one saved.</summary>
    void ReadLead()
    {
        if (_loading) return;
        var valid = int.TryParse(Amount, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            && amount >= 1 && (long)amount * (int)Unit.Value! <= OverlayAlert.MaxLeadSeconds;
        AmountInvalid = !valid;
        if (!valid) return;
        _seconds = amount * (int)Unit.Value!;
        Save();
    }

    void Save()
    {
        if (_loading) return;
        _popUp = (_popUp with { Enabled = IsOn }).WithLead(_seconds);
        _apply(_popUp);
    }
}
