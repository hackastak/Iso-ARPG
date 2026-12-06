using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core.Dialogue;

/// <summary>Simple named on/off flags ("met_the_smith"), set by dialogue actions and tested by conditions. Saved (v4).</summary>
public sealed class GameFlags
{
    private readonly HashSet<string> _set = new(StringComparer.Ordinal);

    public bool Has(string name) => !string.IsNullOrEmpty(name) && _set.Contains(name);

    public void Set(string name, bool on)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (on) _set.Add(name);
        else _set.Remove(name);
    }

    public void Clear() => _set.Clear();

    public int Count => _set.Count;

    /// <summary>The names that are set, sorted (stable save files).</summary>
    public List<string> ToSave() => _set.OrderBy(x => x, StringComparer.Ordinal).ToList();

    /// <summary>Replaces the flags with a saved list (blank names are skipped).</summary>
    public void Load(IEnumerable<string>? saved)
    {
        _set.Clear();
        foreach (string s in saved ?? Enumerable.Empty<string>())
            if (!string.IsNullOrWhiteSpace(s)) _set.Add(s);
    }

    /// <summary>Flag names are letters, digits and underscores.</summary>
    public static bool IsValidName(string? name) =>
        !string.IsNullOrEmpty(name) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
}
