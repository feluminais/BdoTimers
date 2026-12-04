using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BdoTimers.App.Controls;
using BdoTimers.Core.Diagnostics;
using BdoTimers.Core.Model;
using BdoTimers.Core.Seed;

namespace BdoTimers.App.Art;

/// <summary>
/// Pictures for tiles: bundled art for built-in bosses (Assets/Bosses/&lt;slug&gt;.jpg) and preset timers, and user pictures copied
/// into <see cref="ImagesDir"/>. Anything missing or undecodable shows the placeholder art. UI thread only.
/// </summary>
public sealed class ArtLibrary(string imagesDir)
{
    /// <summary>Wide enough for the zoomed-in crops; wider pictures are decoded down to it.</summary>
    const int MaxDecodeWidth = 1600;

    /// <summary>Where each boss's head is in its bundled picture, as fractions of width and height.</summary>
    static readonly IReadOnlyDictionary<string, Point> BossHeads = new Dictionary<string, Point>
    {
        ["bulgasal"] = new(0.46, 0.38),
        ["garmoth"] = new(0.70, 0.30),
        ["golden-pig-king"] = new(0.55, 0.32),
        ["karanda"] = new(0.55, 0.27),
        ["kutum"] = new(0.63, 0.48),
        ["kzarka"] = new(0.60, 0.65),
        ["muraka"] = new(0.52, 0.25),
        ["nouver"] = new(0.64, 0.44),
        ["offin"] = new(0.51, 0.40),
        ["quint"] = new(0.46, 0.24),
        ["sangoon"] = new(0.66, 0.20),
        ["uturi"] = new(0.61, 0.38),
        ["vell"] = new(0.62, 0.22),
    };

    /// <summary>The same for preset timers' bundled pictures; none means the centre.</summary>
    static readonly IReadOnlyDictionary<string, Point> PresetFocus = new Dictionary<string, Point>
    {
        [Presets.Fishing] = new(0.48, 0.42),
        [Presets.HorseRegistration] = new(0.32, 0.42),
        [Presets.HorseRegistrationRun] = new(0.32, 0.42),
        [Presets.GuildBosses] = new(0.35, 0.38),
        [Presets.GuildWar] = new(0.50, 0.37),
        [Presets.WarOfTheRoses] = new(0.50, 0.50),
    };

    readonly Dictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);

    public string ImagesDir { get; } = imagesDir;

    ImageSource Placeholder => (ImageSource)Application.Current.FindResource("PlaceholderArt");

    /// <summary>A boss's picture framed on its head; the user's picture for a timer, else a preset's bundled one, else
    /// the placeholder. A point set in the picture's editor replaces the bundled focus.</summary>
    public ArtPicture For(TimerDef timer)
    {
        var picture = timer.ImageFile is { } file ? new ArtPicture(Load(Path.Combine(ImagesDir, file)))
            : timer.Preset is { } preset ? PresetPicture(preset)
            : timer.IsBuiltIn ? BossPicture(timer) : new ArtPicture(Placeholder);
        if (timer.ImageFocus is not { } point || IsPlaceholder(picture)) return picture;
        // Bundled art is large enough to zoom in on its focus; a chosen picture only ever fills its box.
        return new ArtPicture(picture.Source, new Point(point.X, point.Y), mayZoom: timer.ImageFile is null);
    }

    /// <summary>True for the placeholder that stands in for a missing or unreadable picture.</summary>
    public bool IsPlaceholder(ArtPicture picture) => ReferenceEquals(picture.Source, Placeholder);

    ArtPicture PresetPicture(string preset)
    {
        if (preset != Presets.Farm && !PresetFocus.ContainsKey(preset)) return new ArtPicture(Placeholder);
        var extension = preset is Presets.GuildBosses or Presets.WarOfTheRoses ? "png" : "jpg";
        return new ArtPicture(Load($"pack://application:,,,/BdoTimers;component/Assets/Timers/{(preset == Presets.HorseRegistrationRun ? Presets.HorseRegistration : preset)}.{extension}"),
            PresetFocus.TryGetValue(preset, out var focus) ? focus : null);
    }

    ArtPicture BossPicture(TimerDef timer)
    {
        var slug = Slug(timer.Name);
        // A boss the player added has bundled art only under a bundled boss's name.
        if (timer.AddedByUser && !BossHeads.ContainsKey(slug)) return new ArtPicture(Placeholder);
        return new ArtPicture(Load($"pack://application:,,,/BdoTimers;component/Assets/Bosses/{slug}.jpg"),
            BossHeads.TryGetValue(slug, out var head) ? head : null);
    }

    /// <summary>The point of a picture that <paramref name="alignment"/> keeps in view, as fractions of its size.</summary>
    public static Point Anchor(PictureAlignment alignment) => alignment switch
    {
        PictureAlignment.Top => new(0.5, 0),
        PictureAlignment.Bottom => new(0.5, 1),
        PictureAlignment.Left => new(0, 0.5),
        PictureAlignment.Right => new(1, 0.5),
        _ => new(0.5, 0.5),
    };

    /// <summary>Pictures for a spawn group: at most two, since tiles split into two stacked halves.</summary>
    public IReadOnlyList<ArtPicture> For(IEnumerable<TimerDef> timers) => timers.Take(2).Select(For).ToList();

    /// <summary>A picture from the images folder, or null when it's missing or can't be read.</summary>
    public ImageSource? UserPicture(string file)
    {
        var picture = Load(Path.Combine(ImagesDir, file));
        return ReferenceEquals(picture, Placeholder) ? null : picture;
    }

    /// <summary>Copies a picture into the images folder and returns its new file name.</summary>
    public string Import(string sourcePath)
    {
        Directory.CreateDirectory(ImagesDir);
        var name = Guid.NewGuid().ToString("N") + Path.GetExtension(sourcePath).ToLowerInvariant();
        File.Copy(sourcePath, Path.Combine(ImagesDir, name));
        return name;
    }

    public void Delete(string? file)
    {
        if (file is null) return;
        var path = Path.Combine(ImagesDir, file);
        _cache.Remove(path);
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't delete picture {path}", ex);
        }
    }

    static string Slug(string name) => name.Trim().ToLowerInvariant().Replace(' ', '-');

    ImageSource Load(string location)
    {
        if (_cache.TryGetValue(location, out var cached)) return cached;
        ImageSource result;
        try
        {
            var uri = new Uri(location, UriKind.Absolute);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = uri;
            // Only ever down: scaling a narrower picture up would just multiply its memory.
            if (PixelWidth(uri) > MaxDecodeWidth) bitmap.DecodePixelWidth = MaxDecodeWidth;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            result = bitmap;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException
                                       or InvalidOperationException or ArgumentException or FormatException)
        {
            Log.Error($"Picture unavailable, using placeholder: {location}", ex);
            result = Placeholder;
        }
        _cache[location] = result;
        return result;
    }

    /// <summary>The picture's width from its header, without decoding it; the stream is closed again so a user's picture
    /// can still be replaced or deleted.</summary>
    static int PixelWidth(Uri uri)
    {
        using var stream = uri.IsFile
            ? File.OpenRead(uri.LocalPath)
            : Application.GetResourceStream(uri)?.Stream ?? throw new IOException($"No resource at {uri}");
        return BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.None).Frames[0].PixelWidth;
    }
}
