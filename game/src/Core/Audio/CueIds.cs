using System.Collections.Generic;

namespace Game.Core.Audio;

/// <summary>
/// Ids of the sound cues the game code plays. The cue definitions live in data (resources/audio/audio_library.tres);
/// code only names them. A cue the library lacks is silently skipped at runtime, and a test and tools/check_scenes.py
/// flag it. Setting-agnostic words: swap the streams in the data to change the sound, not the ids.
/// </summary>
public static class CueIds
{
    public const string PlayerSwing = "player_swing";
    public const string EnemySwing = "enemy_swing";
    public const string HitEnemy = "hit_enemy";
    public const string PlayerHurt = "player_hurt";
    public const string EnemyDeath = "enemy_death";
    public const string Footstep = "footstep";
    public const string FootstepDeck = "footstep_deck";
    public const string FootstepInterior = "footstep_interior";
    public const string ItemPickup = "item_pickup";
    public const string ChestOpen = "chest_open";
    public const string DoorOpen = "door_open";
    public const string DoorClose = "door_close";
    public const string TravelDepart = "travel_depart";
    public const string TravelArrive = "travel_arrive";
    public const string DialogueOpen = "dialogue_open";
    public const string DialogueAdvance = "dialogue_advance";
    public const string QuestStart = "quest_start";
    public const string QuestProgress = "quest_progress";
    public const string QuestComplete = "quest_complete";
    public const string InventoryOpen = "inventory_open";
    public const string InventoryClose = "inventory_close";
    public const string JournalOpen = "journal_open";
    public const string JournalClose = "journal_close";
    public const string CraftItem = "craft_item";
    public const string UiClick = "ui_click";

    /// <summary>Every id above (the shipped library must define all of them).</summary>
    public static readonly IReadOnlyList<string> All = new[]
    {
        PlayerSwing, EnemySwing, HitEnemy, PlayerHurt, EnemyDeath, Footstep, FootstepDeck, FootstepInterior, ItemPickup,
        ChestOpen, DoorOpen, DoorClose, TravelDepart, TravelArrive, DialogueOpen, DialogueAdvance, QuestStart,
        QuestProgress, QuestComplete, InventoryOpen, InventoryClose, JournalOpen, JournalClose, CraftItem, UiClick,
    };
}
