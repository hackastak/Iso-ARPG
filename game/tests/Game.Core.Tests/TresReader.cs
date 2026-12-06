using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Game.Core.Tests;

/// <summary>A minimal reader for Godot text resources (.tres): ext_resources, sub-resources and the main [resource]'s one-line properties.</summary>
internal sealed class Tres
{
    public Dictionary<string, string> Ext { get; } = new();
    public Dictionary<string, Dictionary<string, string>> Subs { get; } = new();
    public Dictionary<string, string> Main { get; } = new();

    public static Tres Read(string relative)
    {
        var t = new Tres();
        Dictionary<string, string>? cur = null;
        foreach (string raw in RepoFiles.Read(relative).Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.StartsWith('['))
            {
                Match ext = Regex.Match(raw, "^\\[ext_resource [^\\]]*path=\"res://([^\"]+)\" id=\"([^\"]+)\"\\]");
                Match sub = Regex.Match(raw, "^\\[sub_resource [^\\]]*id=\"([^\"]+)\"\\]");
                if (ext.Success) t.Ext[ext.Groups[2].Value] = ext.Groups[1].Value;
                else if (sub.Success) t.Subs[sub.Groups[1].Value] = cur = new Dictionary<string, string>();
                else if (raw.StartsWith("[resource]")) cur = t.Main;
                else cur = null;
                continue;
            }
            Match prop = Regex.Match(raw, "^(\\w+) = (.*)$");
            if (cur != null && prop.Success) cur[prop.Groups[1].Value] = prop.Groups[2].Value;
        }
        return t;
    }

    public static string Str(Dictionary<string, string> props, string key) =>
        props.TryGetValue(key, out string? v) && Regex.Match(v, "^\"(.*)\"$") is { Success: true } m ? m.Groups[1].Value : "";

    public static int Int(Dictionary<string, string> props, string key, int fallback) =>
        props.TryGetValue(key, out string? v) && int.TryParse(v, out int n) ? n : fallback;

    public static bool Bool(Dictionary<string, string> props, string key) => props.TryGetValue(key, out string? v) && v == "true";

    public static List<string> SubIds(Dictionary<string, string> props, string key) =>
        props.TryGetValue(key, out string? v)
            ? Regex.Matches(v, "SubResource\\(\"([^\"]+)\"\\)").Select(m => m.Groups[1].Value).ToList()
            : new List<string>();

    public static List<string> ExtIds(Dictionary<string, string> props, string key) =>
        props.TryGetValue(key, out string? v)
            ? Regex.Matches(v, "ExtResource\\(\"([^\"]+)\"\\)").Select(m => m.Groups[1].Value).ToList()
            : new List<string>();
}
