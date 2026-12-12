namespace Game.Core.Shell;

/// <summary>Why a save is refused right now.</summary>
public enum SaveBlock
{
    None,
    Dead,
    Travelling,
    Conversation,
}

/// <summary>
/// When the game may be saved: not while dead, mid-travel (a door, an area swap or a boat trip is fading) or in a
/// conversation. F5, the camp's rest and the pause menu's Save button all use this one rule, so they always agree.
/// </summary>
public static class SaveRules
{
    public static SaveBlock Check(bool dead, bool travelling, bool conversationOpen)
        => dead ? SaveBlock.Dead
         : travelling ? SaveBlock.Travelling
         : conversationOpen ? SaveBlock.Conversation
         : SaveBlock.None;

    /// <summary>The line shown when a save is refused ("" for <see cref="SaveBlock.None"/>).</summary>
    public static string Message(SaveBlock block) => block switch
    {
        SaveBlock.Dead => "Can't save while dead",
        SaveBlock.Travelling => "Can't save while travelling",
        SaveBlock.Conversation => "Can't save during a conversation",
        _ => "",
    };
}
