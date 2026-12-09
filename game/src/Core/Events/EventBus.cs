using System;
using System.Collections.Generic;

namespace Game.Core.Events;

/// <summary>A gameplay event. Plain records, engine-free, so quests (and later achievements, stats...) can react to
/// what happens without the publisher knowing who listens.</summary>
public abstract record GameEvent;

/// <summary>An enemy died. <paramref name="EnemyType"/> is its <c>EnemyData</c> id (e.g. "bandit"),
/// <paramref name="AreaId"/> the area it spawned in ("" if not spawned by the level).</summary>
public sealed record EnemyKilled(string EnemyType, string AreaId) : GameEvent;

/// <summary>The player took <paramref name="Count"/> of an item off the ground (only what fit in the bag).</summary>
public sealed record ItemPickedUp(string ItemId, int Count) : GameEvent;

/// <summary>The player crafted <paramref name="Count"/> of an item (the total output of the craft, which may be several batches).
/// Not an <see cref="ItemPickedUp"/>: crafted items don't count as picked up. Nothing subscribes yet.</summary>
public sealed record ItemCrafted(string RecipeId, string ItemId, int Count) : GameEvent;

/// <summary>The current area changed to <paramref name="AreaId"/> (walking across a join, a door, a trip, a load or a new game).</summary>
public sealed record EnteredArea(string AreaId) : GameEvent;

/// <summary>The player talked to an NPC. Published by <c>DialogueController.Start</c> when a conversation opens; the quest
/// tracker (TalkTo objectives) and the audio director (the opening cue) subscribe.</summary>
public sealed record TalkedTo(string NpcId) : GameEvent;

/// <summary>A chest was opened (loot is granted separately; pickups still raise <see cref="ItemPickedUp"/>).</summary>
public sealed record ChestOpened(string ChestId, string AreaId) : GameEvent;

/// <summary>The player's hunger level changed (a worse level as the meter drains, a better one after eating). Published by
/// the <c>HungerController</c>; nothing subscribes yet (achievements, a status effect or an NPC remark could).</summary>
public sealed record HungerLevelChanged(Survival.HungerLevel Previous, Survival.HungerLevel Level) : GameEvent;

/// <summary>The player set up a camp in <paramref name="AreaId"/> (possibly moving the old one). Published by the
/// <c>CampController</c>; nothing subscribes yet.</summary>
public sealed record CampPlaced(string AreaId) : GameEvent;

/// <summary>The player rested at a camp (which also saves the game). <paramref name="Healed"/> is the health restored (0 when
/// there was nothing to heal or the cooldown was running). Nothing subscribes yet.</summary>
public sealed record RestedAtCamp(string AreaId, float Healed) : GameEvent;

/// <summary>
/// A small synchronous publish/subscribe hub. Subscribers get every event of the type they asked for (or a base type,
/// e.g. <see cref="GameEvent"/> for all of them), in subscription order. Publishing while handling is fine (the
/// subscriber list is copied first), and a subscriber that unsubscribes during a publish still gets that event.
/// Dispose the returned token to unsubscribe.
/// </summary>
public sealed class EventBus
{
    private readonly List<(Type Type, Action<GameEvent> Handler, object Token)> _subs = new();

    public int SubscriberCount => _subs.Count;

    public IDisposable Subscribe<T>(Action<T> handler) where T : GameEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        var token = new Subscription(this);
        _subs.Add((typeof(T), e => handler((T)e), token));
        return token;
    }

    public void Publish(GameEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Type t = e.GetType();
        foreach ((Type type, Action<GameEvent> handler, _) in _subs.ToArray())
            if (type.IsAssignableFrom(t)) handler(e);
    }

    /// <summary>Drops every subscriber.</summary>
    public void Clear() => _subs.Clear();

    private void Remove(object token) => _subs.RemoveAll(s => ReferenceEquals(s.Token, token));

    private sealed class Subscription : IDisposable
    {
        private EventBus? _bus;
        public Subscription(EventBus bus) => _bus = bus;
        public void Dispose()
        {
            _bus?.Remove(this);
            _bus = null;
        }
    }
}
