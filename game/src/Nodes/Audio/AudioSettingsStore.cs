using Game.Core.Audio;
using Godot;

namespace Game.Nodes.Audio;

/// <summary>
/// Reads and writes the player's volume settings in <c>user://settings.cfg</c>: a file of its own, not the game save,
/// so saves, their version and their migration are untouched. Other sections of the file are kept as they are.
/// </summary>
public static class AudioSettingsStore
{
    public const string Path = Game.Nodes.Shell.UserSettingsStore.Path;

    public static AudioSettings Load()
    {
        try
        {
            if (!FileAccess.FileExists(Path)) return AudioSettings.Default;
            using FileAccess? f = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
            return f == null ? AudioSettings.Default : AudioSettings.Read(SettingsFile.Parse(f.GetAsText()));
        }
        catch (System.Exception e)
        {
            GD.PushWarning($"AudioSettingsStore: could not read {Path}: {e.Message}");
            return AudioSettings.Default;
        }
    }

    public static void Save(AudioSettings settings)
    {
        try
        {
            SettingsFile file = SettingsFile.Parse(FileAccess.FileExists(Path) ? ReadText() : "");
            settings.Write(file);
            using FileAccess? f = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
            if (f == null)
            {
                GD.PushWarning($"AudioSettingsStore: could not write {Path} (error {FileAccess.GetOpenError()}).");
                return;
            }
            f.StoreString(file.Serialize());
        }
        catch (System.Exception e)
        {
            GD.PushWarning($"AudioSettingsStore: could not write {Path}: {e.Message}");
        }
    }

    private static string ReadText()
    {
        using FileAccess? f = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
        return f?.GetAsText() ?? "";
    }
}
