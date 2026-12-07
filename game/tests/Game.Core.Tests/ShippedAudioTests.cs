using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core.Audio;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The shipped sound library (resources/audio) read straight from the .tres text, without Godot.</summary>
public class ShippedAudioTests
{
    private static List<(string Id, int Streams, string Block)> Cues()
    {
        string text = RepoFiles.Read("resources/audio/audio_library.tres");
        var list = new List<(string, int, string)>();
        foreach (Match m in Regex.Matches(text, "\\[sub_resource type=\"Resource\" id=\"[^\"]+\"\\]\\n(.*?)(?=\\n\\[|\\z)", RegexOptions.Singleline))
        {
            string block = m.Groups[1].Value;
            string id = Regex.Match(block, "\\nId = \"([^\"]*)\"").Groups[1].Value;
            int streams = Regex.Matches(Regex.Match(block, "\\nStreams = (.*)").Groups[1].Value, "ExtResource\\(").Count;
            list.Add((id, streams, block));
        }
        return list;
    }

    [Fact]
    public void Library_DefinesEveryCueTheCodePlays()
    {
        Assert.Empty(CueValidation.Missing(Cues().Select(c => c.Id), CueIds.All));
    }

    [Fact]
    public void Library_CuesAreValid()
    {
        var core = Cues().Select(c => new CueDef(c.Id, c.Streams)).ToList();
        Assert.Equal(CueIds.All.Count, core.Count);
        Assert.Empty(CueValidation.Validate(core));
    }

    [Fact]
    public void Library_EveryStreamFileExistsAndIsOgg()
    {
        string text = RepoFiles.Read("resources/audio/audio_library.tres");
        var paths = Regex.Matches(text, "type=\"AudioStream\" path=\"res://([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(paths);
        foreach (string p in paths)
        {
            Assert.True(File.Exists(RepoFiles.GamePath(p)), $"{p} is missing");
            Assert.EndsWith(".ogg", p);
            Assert.True(File.Exists(RepoFiles.GamePath(p + ".import")), $"{p}.import is missing");
        }
    }

    [Fact]
    public void Library_PitchAndLimitsAreSane()
    {
        foreach ((string id, _, string block) in Cues())
        {
            double Num(string key, double def) =>
                Regex.Match(block, $"\\n{key} = ([-0-9.]+)") is { Success: true } m ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : def;
            Assert.True(Num("PitchMin", 1) <= Num("PitchMax", 1), id);
            Assert.InRange(Num("PitchMin", 1), 0.25, 4);
            Assert.InRange(Num("VolumeDb", 0), -40, 12);
            Assert.True(Num("Cooldown", 0) >= 0, id);
        }
    }

    [Fact]
    public void AreaMusic_ExistsAndTheTracksLoop()
    {
        int withMusic = 0;
        foreach (string file in Directory.GetFiles(RepoFiles.GamePath("resources/world/areas"), "*.tres"))
        {
            string text = File.ReadAllText(file);
            Match m = Regex.Match(text, "path=\"res://(resources/audio/music/[^\"]+\\.tres)\"");
            if (!m.Success) continue;
            withMusic++;
            Assert.True(File.Exists(RepoFiles.GamePath(m.Groups[1].Value)), m.Value);
        }
        Assert.Equal(6, withMusic); // every shipped area has music
        foreach (string file in Directory.GetFiles(RepoFiles.GamePath("audio/music"), "*.import"))
            Assert.Contains("loop=true", File.ReadAllText(file));
    }

    [Fact]
    public void EveryAudioFolderIsInTheCredits()
    {
        string credits = File.ReadAllText(Path.GetFullPath(Path.Combine(RepoFiles.GamePath("."), "..", "CREDITS.md")));
        string audioRoot = RepoFiles.GamePath("audio");
        var folders = Directory.GetFiles(audioRoot, "*.ogg", SearchOption.AllDirectories)
            .Select(f => Path.GetDirectoryName(f)!).Distinct().ToList();
        Assert.NotEmpty(folders);
        foreach (string folder in folders)
        {
            string rel = Path.GetRelativePath(RepoFiles.GamePath("."), folder).Replace('\\', '/');
            Assert.Contains($"game/{rel}/", credits);
        }
    }
}
