using Game.Core.Quests;

namespace Game.Core.Dialogue;

/// <summary>
/// What a conversation reads and changes in the game, as an interface so the logic stays engine-free. The game's
/// implementation is the <c>DialogueController</c> node (QuestLog via the QuestTracker, the player's bag, the flags).
/// </summary>
public interface IDialogueContext
{
    QuestStatus StatusOfQuest(string questId);
    int ItemCount(string itemId);
    bool HasFlag(string flag);

    void StartQuest(string questId);
    void GiveItem(string itemId, int count);
    void TakeItem(string itemId, int count);
    void SetFlag(string flag, bool on);
}
