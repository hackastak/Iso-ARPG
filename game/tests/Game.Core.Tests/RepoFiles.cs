namespace Game.Core.Tests;

/// <summary>Finds files of the Godot project (game/) from the test output folder.</summary>
internal static class RepoFiles
{
    public static string GamePath(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, "project.godot");
            if (File.Exists(candidate)) return Path.Combine(dir.FullName, relative);
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"project.godot not found above {AppContext.BaseDirectory}");
    }

    public static string Read(string relative) => File.ReadAllText(GamePath(relative));
}
