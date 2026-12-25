using System.Text.Json.Nodes;
using Godot;
using MegaCrit.Sts2.Core.Saves;

namespace MusicToggle.MusicToggleCode;

/// <summary>
/// Persists the BGM volume to restore on unmute, so it survives game restarts.
/// </summary>
internal static class VolumeStore
{
    private const string DirectoryPath = "user://mod_configs";
    private const string FilePath = DirectoryPath + "/MusicToggle.json";
    private const string VolumeKey = "last_bgm_volume";
    private const float LastResortVolume = 0.5f;

    private static float? _volume;

    // The fallback isn't cached, so it follows the ambience slider until a volume is remembered.
    public static float Volume => (_volume ??= Load()) ?? FallbackVolume();

    public static void Remember(float volume)
    {
        if (!IsValid(volume) || volume == _volume)
        {
            return;
        }

        _volume = volume;
        Save(volume);
    }

    private static bool IsValid(float volume) => volume is > 0f and <= 1f;

    private static float FallbackVolume()
    {
        // Ambience can itself be 0, which would leave the music muted.
        var ambience = SaveManager.Instance.SettingsSave.VolumeAmbience;
        return IsValid(ambience) ? ambience : LastResortVolume;
    }

    private static float? Load()
    {
        try
        {
            if (!Godot.FileAccess.FileExists(FilePath))
            {
                return null;
            }

            var json = Godot.FileAccess.GetFileAsString(FilePath);
            var volume = JsonNode.Parse(json)?[VolumeKey]?.GetValue<float>();
            return volume is { } value && IsValid(value) ? value : null;
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Could not read {FilePath}: {e.Message}");
            return null;
        }
    }

    private static void Save(float volume)
    {
        try
        {
            DirAccess.MakeDirRecursiveAbsolute(DirectoryPath);
            using var file = Godot.FileAccess.Open(FilePath, Godot.FileAccess.ModeFlags.Write);
            if (file == null)
            {
                MainFile.Logger.Warn($"Could not write {FilePath}: {Godot.FileAccess.GetOpenError()}");
                return;
            }

            file.StoreString(new JsonObject { [VolumeKey] = volume }.ToJsonString());
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Could not write {FilePath}: {e.Message}");
        }
    }
}
