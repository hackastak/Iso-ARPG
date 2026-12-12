using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Audio;

namespace Game.Core.Shell;

/// <summary>An input action the player may rebind: its name in the input map (see <c>InputSetup</c> and project.godot), the label shown, and the default keys.</summary>
/// <param name="PrimaryDefault">Default physical keycode (a Godot <c>Key</c> value) of slot 0, the primary key.</param>
/// <param name="SecondaryDefault">Default physical keycode of slot 1; 0 = none.</param>
public sealed record BindableAction(string Id, string Label, int PrimaryDefault, int SecondaryDefault = 0);

/// <summary>What <see cref="KeyBindings.Bind"/> did.</summary>
public enum BindStatus
{
    /// <summary>The key is bound.</summary>
    Bound,
    /// <summary>The key was already in that slot.</summary>
    Unchanged,
    /// <summary>The key was bound and another slot that used it was given this slot's old key (see <see cref="BindResult.Other"/>).</summary>
    Swapped,
    /// <summary>A key the game keeps for itself (Esc, Enter, N, Delete, Backspace, Shift/Ctrl/Alt/Meta); nothing changed.</summary>
    Reserved,
    /// <summary>The swap would leave another action without its primary key; nothing changed.</summary>
    WouldLeaveUnbound,
    /// <summary>Unknown action, slot out of range or no key; nothing changed.</summary>
    Invalid,
}

public readonly record struct BindResult(BindStatus Status, string? Other = null, int OtherSlot = 0);

/// <summary>
/// The player's key bindings for the gameplay actions: two key slots per action (the second is empty unless set; the
/// movement actions have the arrow keys there by default). Keys are physical keycodes, the numbers of Godot's <c>Key</c> enum, so
/// this stays engine-free. A key is used by at most one slot (binding a key already used elsewhere swaps), the primary slot
/// is never empty, and a few keys are reserved. Stored in the settings file's [input] section as one text value per action,
/// e.g. <c>move_up="87,4194320"</c>; actions missing from the file keep their defaults. The mouse (the pointer action) isn't
/// rebindable here, and Esc is always the pause key.
/// </summary>
public sealed class KeyBindings
{
    public const string Section = "input";
    public const int Slots = 2;

    // Godot Key values (see Godot's Key enum). The defaults must match project.godot; a test checks that.
    public const int KeyEscape = 4194305;
    public const int KeyBackspace = 4194308;
    public const int KeyEnter = 4194309;
    public const int KeyKpEnter = 4194310;
    public const int KeyDelete = 4194312;
    public const int KeyShift = 4194325;
    public const int KeyCtrl = 4194326;
    public const int KeyMeta = 4194327;
    public const int KeyAlt = 4194328;
    public const int KeyN = 78;

    /// <summary>The rebindable actions in the order the settings screen lists them.</summary>
    public static readonly IReadOnlyList<BindableAction> Actions = new[]
    {
        new BindableAction("move_up", "Move up", 87, 4194320),
        new BindableAction("move_down", "Move down", 83, 4194322),
        new BindableAction("move_left", "Move left", 65, 4194319),
        new BindableAction("move_right", "Move right", 68, 4194321),
        new BindableAction("attack", "Attack", 32),
        new BindableAction("interact", "Interact / talk", 69),
        new BindableAction("inventory", "Inventory", 73),
        new BindableAction("crafting", "Crafting", 67),
        new BindableAction("journal", "Journal", 74),
        new BindableAction("track_quest", "Track quest", 84),
        new BindableAction("rest", "Rest at camp", 72),
        new BindableAction("options", "Settings", 79),
        new BindableAction("quick_save", "Quick save", 4194336),
        new BindableAction("quick_load", "Quick load", 4194340),
        new BindableAction("restart", "Restart after dying", 82),
    };

    private readonly Dictionary<string, int[]> _keys = new();

    private KeyBindings()
    {
        foreach (BindableAction a in Actions) _keys[a.Id] = new[] { a.PrimaryDefault, a.SecondaryDefault };
    }

    public static KeyBindings Defaults() => new();

    public static BindableAction? Find(string action) => Actions.FirstOrDefault(a => a.Id == action);

    /// <summary>True for keys the game keeps for itself: Esc (pause / back), Enter (confirm), Delete and Backspace (clear a slot), N (the path debug overlay) and the modifier keys.</summary>
    public static bool IsReserved(int key)
        => key is KeyEscape or KeyBackspace or KeyEnter or KeyKpEnter or KeyDelete or KeyShift or KeyCtrl or KeyMeta or KeyAlt or KeyN;

    /// <summary>The key in a slot (0 = none, also for an unknown action or slot).</summary>
    public int Get(string action, int slot)
        => _keys.TryGetValue(action, out int[]? k) && slot >= 0 && slot < Slots ? k[slot] : 0;

    /// <summary>The keys bound to an action, primary first, empty slots left out.</summary>
    public IReadOnlyList<int> KeysOf(string action)
        => _keys.TryGetValue(action, out int[]? k) ? k.Where(x => x != 0).ToList() : new List<int>();

    /// <summary>The action and slot that use a key, if any.</summary>
    public (string Action, int Slot)? UsedBy(int key)
    {
        if (key == 0) return null;
        foreach (BindableAction a in Actions)
            for (int s = 0; s < Slots; s++)
                if (_keys[a.Id][s] == key) return (a.Id, s);
        return null;
    }

    /// <summary>
    /// Binds a key to a slot. A key that another slot already uses moves here and that slot takes this slot's old key (a swap),
    /// unless that would leave an action without its primary key.
    /// </summary>
    public BindResult Bind(string action, int slot, int key)
    {
        if (!_keys.TryGetValue(action, out int[]? mine) || slot < 0 || slot >= Slots || key <= 0) return new BindResult(BindStatus.Invalid);
        if (IsReserved(key)) return new BindResult(BindStatus.Reserved);
        if (mine[slot] == key) return new BindResult(BindStatus.Unchanged);
        (string Action, int Slot)? used = UsedBy(key);
        if (used is not { } u)
        {
            mine[slot] = key;
            return new BindResult(BindStatus.Bound);
        }
        int old = mine[slot];
        if (old == 0 && u.Slot == 0) return new BindResult(BindStatus.WouldLeaveUnbound, u.Action, u.Slot);
        _keys[u.Action][u.Slot] = old;
        mine[slot] = key;
        return new BindResult(BindStatus.Swapped, u.Action, u.Slot);
    }

    /// <summary>Empties the secondary slot. The primary slot can't be cleared (the action would be unusable), only rebound. True if something changed.</summary>
    public bool Clear(string action, int slot)
    {
        if (!_keys.TryGetValue(action, out int[]? k) || slot < 1 || slot >= Slots || k[slot] == 0) return false;
        k[slot] = 0;
        return true;
    }

    public void ResetAction(string action)
    {
        if (Find(action) is { } a) _keys[action] = new[] { a.PrimaryDefault, a.SecondaryDefault };
    }

    public void ResetAll()
    {
        foreach (BindableAction a in Actions) ResetAction(a.Id);
    }

    public bool IsDefault => Actions.All(a => _keys[a.Id][0] == a.PrimaryDefault && _keys[a.Id][1] == a.SecondaryDefault);

    public bool IsActionDefault(string action) => Find(action) is { } a && _keys[action][0] == a.PrimaryDefault && _keys[action][1] == a.SecondaryDefault;

    public KeyBindings Clone()
    {
        var c = new KeyBindings();
        foreach (BindableAction a in Actions) c._keys[a.Id] = (int[])_keys[a.Id].Clone();
        return c;
    }

    public void Write(SettingsFile file)
    {
        foreach (BindableAction a in Actions) file.SetString(Section, a.Id, string.Join(",", _keys[a.Id]));
    }

    /// <summary>
    /// Reads the bindings; actions missing from the file keep their defaults. A file that doesn't make sense (a key used twice, an
    /// empty primary slot, a reserved or unreadable key) is ignored as a whole and the defaults are used.
    /// </summary>
    public static KeyBindings Read(SettingsFile file)
    {
        var result = new KeyBindings();
        foreach (BindableAction a in Actions)
        {
            string text = file.GetString(Section, a.Id, "");
            if (text.Length == 0) continue;
            string[] parts = text.Split(',');
            if (parts.Length > Slots) return Defaults();
            var keys = new int[Slots];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i].Trim(), out int k) || k < 0 || (k != 0 && IsReserved(k))) return Defaults();
                keys[i] = k;
            }
            if (keys[0] == 0) return Defaults();
            result._keys[a.Id] = keys;
        }
        var seen = new HashSet<int>();
        foreach (BindableAction a in Actions)
            foreach (int k in result._keys[a.Id])
                if (k != 0 && !seen.Add(k)) return Defaults();
        return result;
    }
}
