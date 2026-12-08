using System.IO;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The combat music pieces that live in the data files (GD-19).</summary>
public class CombatMusicWiringTests
{
    [Fact]
    public void TheSoundLibraryHasADefaultCombatTrack_WithSaneTimings()
    {
        Tres lib = Tres.Read("resources/audio/audio_library.tres");
        string combat = Assert.Single(Tres.ExtIds(lib.Main, "DefaultCombatMusic"));
        string path = lib.Ext[combat];
        Assert.Equal("resources/audio/music/combat_medieval_battle.tres", path);

        Tres track = Tres.Read(path);
        Assert.Equal("combat_medieval_battle", Tres.Str(track.Main, "Id"));
        string stream = Assert.Single(Tres.ExtIds(track.Main, "Stream"));
        Assert.True(File.Exists(RepoFiles.GamePath(track.Ext[stream])), track.Ext[stream]);
        Assert.Contains("loop=true", RepoFiles.Read(track.Ext[stream] + ".import"));

        double hold = double.Parse(lib.Main["CombatHoldSeconds"], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(hold, 4.0, 6.0);
    }

    [Fact]
    public void TheCombatTrackIsCredited()
    {
        string credits = File.ReadAllText(Path.GetFullPath(Path.Combine(RepoFiles.GamePath("."), "..", "CREDITS.md")));
        Assert.Contains("https://opengameart.org/content/medieval-battle", credits);
        Assert.Contains("combat_medieval_battle.ogg", credits);
        Assert.Matches("Medieval: Battle[^\\n]*RandomMind \\| CC0 1\\.0 \\| \\$0", credits);
    }

    [Fact]
    public void TheCombatSourceFilesStayOutOfTheRepo()
    {
        foreach (string file in Directory.GetFiles(RepoFiles.GamePath("audio"), "*", SearchOption.AllDirectories))
            Assert.DoesNotContain("battle_", Path.GetFileName(file)); // the downloaded wav/mp3 live in ~/Developer/GODOT/assets/
    }
}
