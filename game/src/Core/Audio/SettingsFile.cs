using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Game.Core.Audio;

/// <summary>
/// A tiny reader/writer for the INI-style user settings file (user://settings.cfg, the same text format as Godot's
/// ConfigFile). It keeps sections it doesn't know, so other systems can add theirs later (the audio, display and input
/// sections of the settings file share one file this way). Numbers and booleans are plain text; strings are written in
/// double quotes like ConfigFile does. Unreadable lines are skipped.
/// </summary>
public sealed class SettingsFile
{
    private readonly List<string> _order = new();
    private readonly Dictionary<string, Dictionary<string, string>> _sections = new();

    public static SettingsFile Parse(string? text)
    {
        var file = new SettingsFile();
        string section = "";
        foreach (string raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                file.Touch(section);
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq <= 0 || section.Length == 0) continue;
            file.Touch(section)[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return file;
    }

    public float GetFloat(string section, string key, float fallback)
    {
        if (!_sections.TryGetValue(section, out Dictionary<string, string>? keys) || !keys.TryGetValue(key, out string? v)) return fallback;
        return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && float.IsFinite(f) ? f : fallback;
    }

    public void SetFloat(string section, string key, float value)
        => Touch(section)[key] = value.ToString("0.###", CultureInfo.InvariantCulture);

    public int GetInt(string section, string key, int fallback)
    {
        if (!_sections.TryGetValue(section, out Dictionary<string, string>? keys) || !keys.TryGetValue(key, out string? v)) return fallback;
        return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback;
    }

    public void SetInt(string section, string key, int value)
        => Touch(section)[key] = value.ToString(CultureInfo.InvariantCulture);

    public bool GetBool(string section, string key, bool fallback)
    {
        if (!_sections.TryGetValue(section, out Dictionary<string, string>? keys) || !keys.TryGetValue(key, out string? v)) return fallback;
        return v switch { "true" => true, "false" => false, _ => fallback };
    }

    public void SetBool(string section, string key, bool value) => Touch(section)[key] = value ? "true" : "false";

    /// <summary>A string value (written in double quotes; <c>\\</c> and <c>\"</c> are escapes). An unquoted value is returned as it is.</summary>
    public string GetString(string section, string key, string fallback)
    {
        if (!_sections.TryGetValue(section, out Dictionary<string, string>? keys) || !keys.TryGetValue(key, out string? v)) return fallback;
        if (v.Length >= 2 && v[0] == '"' && v[^1] == '"') return v[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
        return v;
    }

    public void SetString(string section, string key, string value)
        => Touch(section)[key] = "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", " ") + "\"";

    public string Serialize()
    {
        var sb = new StringBuilder();
        foreach (string name in _order)
        {
            sb.Append('[').Append(name).Append("]\n\n");
            foreach (KeyValuePair<string, string> kv in _sections[name]) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
            sb.Append('\n');
        }
        return sb.ToString();
    }

    private Dictionary<string, string> Touch(string section)
    {
        if (!_sections.TryGetValue(section, out Dictionary<string, string>? keys))
        {
            _sections[section] = keys = new Dictionary<string, string>();
            _order.Add(section);
        }
        return keys;
    }
}
