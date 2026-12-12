using System;
using Game.Core.Audio;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>
/// The player's settings file, <c>user://settings.cfg</c>: a file of its own, never part of a save (so saves, their version and
/// their migration are untouched). It has an [audio] section (<c>AudioSettingsStore</c>), a [display] section and an [input]
/// section (<see cref="GameSettings"/>). Every write re-reads the file and changes only the caller's sections, so one system
/// can't wipe another's.
/// </summary>
public static class UserSettingsStore
{
    public const string Path = "user://settings.cfg";

    /// <summary>The file's contents (empty if it is missing or unreadable).</summary>
    public static SettingsFile Read()
    {
        try
        {
            if (!FileAccess.FileExists(Path)) return new SettingsFile();
            using FileAccess? f = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
            return f == null ? new SettingsFile() : SettingsFile.Parse(f.GetAsText());
        }
        catch (Exception e)
        {
            GD.PushWarning($"UserSettingsStore: could not read {Path}: {e.Message}");
            return new SettingsFile();
        }
    }

    /// <summary>Re-reads the file, lets <paramref name="change"/> edit it and writes it back.</summary>
    public static void Update(Action<SettingsFile> change)
    {
        try
        {
            SettingsFile file = Read();
            change(file);
            using FileAccess? f = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
            if (f == null)
            {
                GD.PushWarning($"UserSettingsStore: could not write {Path} (error {FileAccess.GetOpenError()}).");
                return;
            }
            f.StoreString(file.Serialize());
        }
        catch (Exception e)
        {
            GD.PushWarning($"UserSettingsStore: could not write {Path}: {e.Message}");
        }
    }
}
