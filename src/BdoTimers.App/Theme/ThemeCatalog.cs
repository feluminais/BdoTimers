using System.Windows;
using System.Windows.Media;

namespace BdoTimers.App.Theme;

/// <summary>
/// One built-in preset: a few colours from a widely used editor theme's published palette. Every brush role derives
/// from them, so a role added to Tokens.xaml needs a derivation here rather than an edit to each preset.
/// </summary>
internal sealed record ThemePreset(
    string Id, string Name,
    string Bg, string Card, string Panel, string Raised, string Control,
    string Text, string Subtle, string Past,
    string Accent, string Timers, string Good, string Amber, string Ember, string Danger)
{
    public ResourceDictionary Build()
    {
        Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        var bg = C(Bg); var card = C(Card); var raised = C(Raised); var text = C(Text); var past = C(Past);
        var accent = C(Accent); var timers = C(Timers); var good = C(Good);
        var brushes = new Dictionary<string, Brush>
        {
            ["BgBrush"] = Solid(bg),
            ["CardBrush"] = Solid(card),
            ["PanelBrush"] = Solid(C(Panel)),
            ["RaisedBrush"] = Solid(raised),
            ["ControlFillBrush"] = Solid(C(Control)),
            ["HairlineBrush"] = Solid(past, 0x32),
            ["HairlineStrongBrush"] = Solid(past, 0x55),
            ["HairlineHoverBrush"] = Solid(past, 0x88),
            ["HoverFillBrush"] = Solid(accent, 0x1D),
            ["HoverTextBrush"] = Solid(text),
            ["TextBrush"] = Solid(text),
            ["SubtleBrush"] = Solid(C(Subtle)),
            ["PastBrush"] = Solid(past),
            ["AccentBrush"] = Solid(accent),
            ["AccentSoftBrush"] = Solid(accent, 0xAA),
            ["AccentFillBrush"] = Solid(accent, 0x23),
            ["AccentTextBrush"] = Solid(accent),
            ["DangerBrush"] = Solid(C(Danger)),
            ["DangerFillBrush"] = Solid(Mix(C(Danger), bg, .5)),
            ["FocusBrush"] = Solid(Mix(accent, text, .4)),
            ["UpdateBrush"] = Solid(good),
            ["AmberBrush"] = Solid(C(Amber)),
            ["EmberBrush"] = Solid(C(Ember)),
            ["GoodBrush"] = Solid(good),
            ["TimersAccentBrush"] = Solid(timers),
            ["OnBronzeBrush"] = Solid(bg),
            ["IndigoCardBrush"] = Solid(Mix(timers, card, .03)),
            ["IndigoRaisedBrush"] = Solid(Mix(timers, raised, .1)),
            ["IndigoLineBrush"] = Solid(timers, 0x2B),
            ["IndigoLineStrongBrush"] = Solid(timers, 0x4D),
            ["IndigoLineHoverBrush"] = Solid(timers, 0x7A),
            ["IndigoHoverFillBrush"] = Solid(timers, 0x17),
            ["ForestCardBrush"] = Solid(Mix(good, card, .03)),
            ["ForestRaisedBrush"] = Solid(Mix(good, raised, .1)),
            ["ForestLineBrush"] = Solid(good, 0x2B),
            ["ForestLineStrongBrush"] = Solid(good, 0x4D),
            ["ForestLineHoverBrush"] = Solid(good, 0x7A),
            ["ForestHoverFillBrush"] = Solid(good, 0x17),
            ["ForestAccentBrush"] = Solid(good),
        };
        var bronze = new LinearGradientBrush(Mix(text, accent, .2), accent, 90);
        bronze.Freeze();
        brushes["BronzeBrush"] = bronze;

        var dictionary = new ResourceDictionary();
        foreach (var (key, brush) in brushes) dictionary[key] = brush;
        return dictionary;
    }

    static SolidColorBrush Solid(Color color, byte alpha = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    /// <summary>Blends <paramref name="amount"/> of <paramref name="tint"/> into <paramref name="base"/>.</summary>
    static Color Mix(Color tint, Color @base, double amount)
    {
        byte Channel(byte t, byte b) => (byte)Math.Round(b + (t - b) * amount);
        return Color.FromRgb(Channel(tint.R, @base.R), Channel(tint.G, @base.G), Channel(tint.B, @base.B));
    }
}

/// <summary>
/// Built-in presets, ordered by how widely each editor theme is used (VS Code Marketplace installs, then ports to
/// other apps). Classic is the app's own palette in Tokens.xaml and needs no entry.
/// </summary>
internal static class ThemeCatalog
{
    public static readonly IReadOnlyList<ThemePreset> Presets =
    [
        new("github-dark", "GitHub Dark", Bg: "#010409", Card: "#0D1117", Panel: "#151B23", Raised: "#212830",
            Control: "#262C36", Text: "#F0F6FC", Subtle: "#B7BDC8", Past: "#9198A1", Accent: "#4493F8",
            Timers: "#AB7DF8", Good: "#3FB950", Amber: "#D29922", Ember: "#F0883E", Danger: "#FF7B72"),
        new("one-dark", "One Dark", Bg: "#1B1D23", Card: "#1E2227", Panel: "#1E2227", Raised: "#282C34",
            Control: "#2C313A", Text: "#D7DAE0", Subtle: "#ABB2BF", Past: "#7F848E", Accent: "#61AFEF",
            Timers: "#C678DD", Good: "#98C379", Amber: "#E5C07B", Ember: "#D19A66", Danger: "#E06C75"),
        new("dracula", "Dracula", Bg: "#191A21", Card: "#21222C", Panel: "#282A36", Raised: "#343746",
            Control: "#44475A", Text: "#F8F8F2", Subtle: "#D6D6E6", Past: "#8A97C9", Accent: "#BD93F9",
            Timers: "#8BE9FD", Good: "#50FA7B", Amber: "#F1FA8C", Ember: "#FFB86C", Danger: "#FF6E6E"),
        new("night-owl", "Night Owl", Bg: "#010E1A", Card: "#011627", Panel: "#011627", Raised: "#0B2942",
            Control: "#13344F", Text: "#D6DEEB", Subtle: "#C5D2E4", Past: "#8BA1B6", Accent: "#82AAFF",
            Timers: "#C792EA", Good: "#ADDB67", Amber: "#ECC48D", Ember: "#F78C6C", Danger: "#EF5350"),
        new("tokyo-night", "Tokyo Night", Bg: "#0C0E14", Card: "#16161E", Panel: "#1A1B26", Raised: "#292E42",
            Control: "#3B4261", Text: "#C0CAF5", Subtle: "#A9B1D6", Past: "#737AA2", Accent: "#7AA2F7",
            Timers: "#BB9AF7", Good: "#9ECE6A", Amber: "#E0AF68", Ember: "#FF9E64", Danger: "#F7768E"),
        new("catppuccin-mocha", "Catppuccin Mocha", Bg: "#11111B", Card: "#181825", Panel: "#1E1E2E",
            Raised: "#313244", Control: "#45475A", Text: "#CDD6F4", Subtle: "#BAC2DE", Past: "#9399B2",
            Accent: "#CBA6F7", Timers: "#89B4FA", Good: "#A6E3A1", Amber: "#F9E2AF", Ember: "#FAB387",
            Danger: "#F38BA8"),
        new("gruvbox-dark", "Gruvbox Dark", Bg: "#1D2021", Card: "#1D2021", Panel: "#1D2021", Raised: "#282828",
            Control: "#32302F", Text: "#FBF1C7", Subtle: "#D5C4A1", Past: "#A89984", Accent: "#8EC07C",
            Timers: "#83A598", Good: "#B8BB26", Amber: "#FABD2F", Ember: "#FE8019", Danger: "#FB4934"),
    ];

    public static ThemePreset? Find(string? id) => Presets.FirstOrDefault(preset => preset.Id == id);
}
