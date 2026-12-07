using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Game.Core.Audio;

/// <summary>
/// A tiny reader/writer for the INI-style user settings file (user://settings.cfg, the same text format as Godot's
/// ConfigFile). It keeps sections it doesn't know, so other systems can add theirs later. Values are plain text; this
/// stores numbers only (strings would need Godot's quoting). Unreadable lines are skipped.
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
