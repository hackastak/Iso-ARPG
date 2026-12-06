namespace Game.Core.Quests;

/// <summary>Journal and toast wording, engine-free and setting-neutral.</summary>
public static class QuestText
{
    /// <summary>The objective's line: its own <see cref="ObjectiveDef.Text"/>, or a generated one from the ids.</summary>
    public static string Describe(ObjectiveDef o)
    {
        if (!string.IsNullOrWhiteSpace(o.Text)) return o.Text.Trim();
        string where = string.IsNullOrEmpty(o.Area) ? "" : $" in {o.Area}";
        return o.Kind switch
        {
            ObjectiveKind.KillCount => $"Defeat {o.Required} {o.Target}{where}",
            ObjectiveKind.ReachArea => $"Go to {o.Target}",
            ObjectiveKind.CollectItem => $"Collect {o.Required} {o.Target}{where}",
            ObjectiveKind.TalkTo => $"Talk to {o.Target}",
            _ => o.Target,
        };
    }

    /// <summary>"Defeat the bandits 2/3", or "... (done)" when complete. Single-count objectives show no counter.</summary>
    public static string Line(ObjectiveDef o, int progress)
    {
        string text = Describe(o);
        if (progress >= o.Required) return $"{text} (done)";
        return o.Required > 1 ? $"{text} {progress}/{o.Required}" : text;
    }

    public static string Toast(QuestUpdate u) => u.Kind switch
    {
        QuestUpdateKind.Started => $"New quest: {u.Quest.Title}",
        QuestUpdateKind.Progressed => $"{u.Quest.Title}: {Describe(u.Quest.Objectives[u.Objective])} {u.Progress}/{u.Required}",
        QuestUpdateKind.Completed => $"Quest complete: {u.Quest.Title}",
        _ => u.Quest.Title,
    };
}
