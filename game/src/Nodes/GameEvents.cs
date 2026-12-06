using Game.Core.Events;

namespace Game.Nodes;

/// <summary>
/// The game's one <see cref="EventBus"/> (engine-free hub in Core). Gameplay code publishes here (enemy deaths in
/// <see cref="Enemies.Enemy"/>, pickups in <see cref="Items.PlayerInventory"/>, area changes in <see cref="LevelBuilder"/>);
/// systems such as the <see cref="Quests.QuestTracker"/> subscribe without being wired to the publishers. It is static
/// and outlives scene reloads, so a node that subscribes must dispose its subscription in _ExitTree.
/// </summary>
public static class GameEvents
{
    public static EventBus Bus { get; } = new();

    public static void Publish(GameEvent e) => Bus.Publish(e);
}
