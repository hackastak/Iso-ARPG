using System;

namespace Game.Core.Items;

/// <summary>
/// A fixed number of slots, each empty or holding one <see cref="ItemStack"/> (never more than the item's
/// MaxStack). Engine-free; the Godot <c>PlayerInventory</c> node owns one and the UI draws it.
/// </summary>
public sealed class Inventory
{
    private readonly ItemStack?[] _slots;

    public ItemCatalog Catalog { get; }
    public int Size => _slots.Length;

    /// <summary>Raised after any change to the slots.</summary>
    public event Action? Changed;

    public Inventory(int size, ItemCatalog catalog)
    {
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size), "Inventory needs at least one slot.");
        _slots = new ItemStack?[size];
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public ItemStack? this[int slot] => InRange(slot) ? _slots[slot] : null;

    public bool IsEmpty(int slot) => InRange(slot) && _slots[slot] == null;

    public int FirstEmpty()
    {
        for (int i = 0; i < _slots.Length; i++) if (_slots[i] == null) return i;
        return -1;
    }

    public int CountOf(string itemId)
    {
        int n = 0;
        foreach (ItemStack? s in _slots) if (s is { } st && st.ItemId == itemId) n += st.Count;
        return n;
    }

    /// <summary>How many more of this item would fit (topping up stacks first, then empty slots).</summary>
    public int RoomFor(string itemId)
    {
        int max = Catalog.Get(itemId).MaxStack;
        long room = 0;
        foreach (ItemStack? s in _slots)
        {
            if (s == null) room += max;
            else if (s.Value.ItemId == itemId) room += Math.Max(0, max - s.Value.Count);
        }
        return (int)Math.Min(room, int.MaxValue);
    }

    /// <summary>
    /// Adds up to <paramref name="count"/> items: tops up existing stacks of the same item first (in slot order), then
    /// fills empty slots. Returns how many did NOT fit (0 = all added). Throws for unknown item ids.
    /// </summary>
    public int Add(string itemId, int count)
    {
        if (count <= 0) return 0;
        int max = Catalog.Get(itemId).MaxStack;
        int left = count;

        for (int i = 0; i < _slots.Length && left > 0; i++)
        {
            if (_slots[i] is not { } s || s.ItemId != itemId || s.Count >= max) continue;
            int put = Math.Min(left, max - s.Count);
            _slots[i] = s with { Count = s.Count + put };
            left -= put;
        }
        for (int i = 0; i < _slots.Length && left > 0; i++)
        {
            if (_slots[i] != null) continue;
            int put = Math.Min(left, max);
            _slots[i] = new ItemStack(itemId, put);
            left -= put;
        }
        if (left != count) Changed?.Invoke();
        return left;
    }

    /// <summary>Takes up to <paramref name="count"/> from one slot. Returns what was taken (null if the slot was empty).</summary>
    public ItemStack? TakeAt(int slot, int count = int.MaxValue)
    {
        if (!InRange(slot) || _slots[slot] is not { } s || count <= 0) return null;
        int take = Math.Min(count, s.Count);
        _slots[slot] = take >= s.Count ? null : s with { Count = s.Count - take };
        Changed?.Invoke();
        return new ItemStack(s.ItemId, take);
    }

    /// <summary>Removes up to <paramref name="count"/> of an item, last slots first. Returns how many were removed.</summary>
    public int Remove(string itemId, int count)
    {
        int left = count;
        for (int i = _slots.Length - 1; i >= 0 && left > 0; i--)
        {
            if (_slots[i] is not { } s || s.ItemId != itemId) continue;
            int take = Math.Min(left, s.Count);
            _slots[i] = take >= s.Count ? null : s with { Count = s.Count - take };
            left -= take;
        }
        int removed = Math.Max(0, count) - Math.Max(0, left);
        if (removed > 0) Changed?.Invoke();
        return removed;
    }

    /// <summary>
    /// Drag-and-drop: into an empty slot = move; onto the same stackable item = merge as much as fits (the rest stays
    /// in <paramref name="from"/>); anything else = swap. Returns false if nothing happened.
    /// </summary>
    public bool Move(int from, int to)
    {
        if (!InRange(from) || !InRange(to) || from == to || _slots[from] is not { } a) return false;
        if (_slots[to] is { } b && b.ItemId == a.ItemId)
        {
            int max = Catalog.Get(a.ItemId).MaxStack;
            int put = Math.Min(a.Count, max - b.Count);
            if (put <= 0)
            {
                (_slots[from], _slots[to]) = (_slots[to], _slots[from]); // both full: just swap (no-op visually)
                Changed?.Invoke();
                return true;
            }
            _slots[to] = b with { Count = b.Count + put };
            _slots[from] = put >= a.Count ? null : a with { Count = a.Count - put };
        }
        else
        {
            (_slots[from], _slots[to]) = (_slots[to], _slots[from]);
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Puts a stack into a slot, replacing what was there (used when equipping swaps an item back, and when loading).
    /// The item must exist and the count must fit its stack size.
    /// </summary>
    public void SetSlot(int slot, ItemStack? stack)
    {
        if (!InRange(slot)) throw new ArgumentOutOfRangeException(nameof(slot));
        if (stack is { } s)
        {
            int max = Catalog.Get(s.ItemId).MaxStack;
            if (s.Count < 1 || s.Count > max) throw new ArgumentOutOfRangeException(nameof(stack), $"Count {s.Count} must be 1..{max}.");
        }
        _slots[slot] = stack;
        Changed?.Invoke();
    }

    public void Clear()
    {
        Array.Clear(_slots);
        Changed?.Invoke();
    }

    private bool InRange(int slot) => slot >= 0 && slot < _slots.Length;
}
