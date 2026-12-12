using System.Collections.Generic;

namespace Game.Core.Interaction;

/// <summary>
/// Which input actions are swallowed while a conversation is open, so windows, the camp and the like can't be used behind the
/// dialogue box. The names are the input action names of <c>InputSetup</c> (a test keeps them in step). The dialogue box
/// consumes them; Esc, E, Enter, the number keys and the movement keys are the conversation's own. Quick save and load (F5, F9)
/// pass through: saving itself is refused during a conversation, loading is allowed. The hunger debug keys (F6, Shift+F6, F7)
/// and the path overlay key (N) are raw keys, not actions, so <c>HungerController</c> and <c>PathProbe</c> check for a conversation
/// (and for the pause) themselves. The world is paused during a conversation as well, so nothing but the dialogue box and the
/// quick-load key gets input then.
/// </summary>
public static class ConversationInput
{
    public static readonly IReadOnlyList<string> BlockedActions = new[]
    {
        "inventory", "journal", "crafting", "options", "rest",
    };
}
