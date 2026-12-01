using BdoTimers.Core.Model;

namespace BdoTimers.Core.Sounds;

/// <summary>
/// A sound key is a built-in key (<see cref="BuiltInSounds"/>) or a user sound's file name inside the sounds folder.
/// User keys always have an extension, so they never clash with built-in keys.
/// </summary>
public static class SoundKeys
{
    /// <summary>The app-wide "No sound" choice: timers on Default play no sound, while voice and toast still alert.</summary>
    public const string None = "none";

    public static bool IsBuiltIn(string key) => BuiltInSounds.All.Contains(key);

    public static bool IsUserKey(string key) =>
        Path.HasExtension(key) && Path.GetFileName(key) == key && key.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>
    /// The sound to play for a timer: its own key if playable, else the app-wide sound if playable, else the built-in
    /// default. Covers keys from a newer version and user sounds that were removed. Null when the app-wide sound is
    /// <see cref="None"/>.
    /// </summary>
    public static string? Playable(string? key, string appDefault, Func<string, bool> userSoundExists)
    {
        foreach (var candidate in new[] { key, appDefault })
        {
            if (candidate == None) return null;
            if (candidate is not null && (IsBuiltIn(candidate) || IsUserKey(candidate) && userSoundExists(candidate)))
                return candidate;
        }
        return BuiltInSounds.Default;
    }
}
