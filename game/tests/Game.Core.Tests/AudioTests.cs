using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Audio;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Sound and music logic: cue scheduling, crossfades, volume maths, footsteps and the settings file.</summary>
public class AudioTests
{
    private static CueDef Cue(string id = "c", int streams = 3, float cooldown = 0f, int voices = 4, float varDb = 0f,
        float pMin = 1f, float pMax = 1f) => new(id, streams, VolumeDb: -3f, VolumeVarianceDb: varDb, PitchMin: pMin,
        PitchMax: pMax, Cooldown: cooldown, MaxVoices: voices);

    // --- cue scheduling ----------------------------------------------------------------------------------------

    [Fact]
    public void PickStream_NeverRepeatsTheLastWhenThereIsAChoice()
    {
        var rng = new Random(1);
        int last = -1;
        for (int i = 0; i < 500; i++)
        {
            int pick = CueScheduler.PickStream(4, last, rng);
            Assert.InRange(pick, 0, 3);
            Assert.NotEqual(last, pick);
            last = pick;
        }
        Assert.Equal(0, CueScheduler.PickStream(1, 0, rng));
        Assert.Equal(0, CueScheduler.PickStream(0, -1, rng));
    }

    [Fact]
    public void PickStream_UsesEveryStream()
    {
        var rng = new Random(7);
        var seen = new HashSet<int>();
        int last = -1;
        for (int i = 0; i < 200; i++) seen.Add(last = CueScheduler.PickStream(5, last, rng));
        Assert.Equal(5, seen.Count);
    }

    [Fact]
    public void Cooldown_BlocksRepeatsUntilItHasPassed()
    {
        var s = new CueScheduler();
        CueDef cue = Cue(cooldown: 0.5f);
        var rng = new Random(2);
        Assert.NotNull(s.Request(cue, 10.0, rng));
        Assert.Null(s.Request(cue, 10.3, rng));
        Assert.NotNull(s.Request(cue, 10.5, rng));
    }

    [Fact]
    public void Cooldown_IsPerCue()
    {
        var s = new CueScheduler();
        var rng = new Random(2);
        Assert.NotNull(s.Request(Cue("a", cooldown: 1f), 0, rng));
        Assert.NotNull(s.Request(Cue("b", cooldown: 1f), 0, rng));
        Assert.Null(s.Request(Cue("a", cooldown: 1f), 0.1, rng));
    }

    [Fact]
    public void VoiceLimit_StopsNewPlaysUntilAVoiceIsReleased()
    {
        var s = new CueScheduler();
        CueDef cue = Cue(voices: 2);
        var rng = new Random(3);
        Assert.NotNull(s.Request(cue, 0, rng));
        Assert.NotNull(s.Request(cue, 0, rng));
        Assert.Null(s.Request(cue, 0, rng));
        Assert.Equal(2, s.ActiveVoices("c"));
        s.Release("c");
        Assert.Equal(1, s.ActiveVoices("c"));
        Assert.NotNull(s.Request(cue, 0, rng));
    }

    [Fact]
    public void VoiceLimit_ZeroMeansUnlimited_AndReleaseNeverGoesNegative()
    {
        var s = new CueScheduler();
        CueDef cue = Cue(voices: 0);
        var rng = new Random(3);
        for (int i = 0; i < 50; i++) Assert.NotNull(s.Request(cue, 0, rng));
        for (int i = 0; i < 80; i++) s.Release("c");
        Assert.Equal(0, s.ActiveVoices("c"));
        s.Release("never-played");
    }

    [Fact]
    public void Request_AppliesVolumeAndPitchVarianceWithinRange()
    {
        var s = new CueScheduler();
        CueDef cue = Cue(varDb: 2f, pMin: 0.9f, pMax: 1.1f, voices: 0);
        var rng = new Random(4);
        for (int i = 0; i < 300; i++)
        {
            CuePlay play = s.Request(cue, i, rng)!.Value;
            Assert.InRange(play.VolumeDb, -5f, -1f);
            Assert.InRange(play.PitchScale, 0.9f, 1.1f);
            Assert.InRange(play.StreamIndex, 0, 2);
        }
    }

    [Fact]
    public void Request_WithoutVarianceIsExact_AndNoStreamsNeverPlays()
    {
        var s = new CueScheduler();
        CuePlay play = s.Request(Cue(), 0, new Random(5))!.Value;
        Assert.Equal(-3f, play.VolumeDb);
        Assert.Equal(1f, play.PitchScale);
        Assert.Null(s.Request(Cue("none", streams: 0), 0, new Random(5)));
    }

    [Fact]
    public void Request_SwappedPitchRangeStillWorks()
    {
        var s = new CueScheduler();
        CuePlay play = s.Request(Cue(pMin: 1.2f, pMax: 0.8f), 0, new Random(5))!.Value;
        Assert.InRange(play.PitchScale, 0.8f, 1.2f);
    }

    [Fact]
    public void CueValidation_FlagsBadCues()
    {
        var errors = CueValidation.Validate(new[]
        {
            Cue("ok"), Cue("ok"), Cue("", 1), Cue("empty", 0), Cue("p", pMin: 1.5f, pMax: 1f), Cue("z", pMin: 0f, pMax: 1f),
            Cue("neg", cooldown: -1f), Cue("v", varDb: -1f), Cue("m", voices: -1),
        });
        Assert.Contains(errors, e => e.Contains("'ok'") && e.Contains("twice"));
        Assert.Contains(errors, e => e.Contains("no id"));
        Assert.Contains(errors, e => e.Contains("'empty'") && e.Contains("no audio streams"));
        Assert.Contains(errors, e => e.Contains("'p'") && e.Contains("PitchMin"));
        Assert.Contains(errors, e => e.Contains("'z'") && e.Contains("above 0"));
        Assert.Contains(errors, e => e.Contains("'neg'") && e.Contains("cooldown"));
        Assert.Contains(errors, e => e.Contains("'v'") && e.Contains("variance"));
        Assert.Contains(errors, e => e.Contains("'m'") && e.Contains("voices"));
        Assert.Empty(CueValidation.Validate(new[] { Cue("fine", 2, 0.1f) }));
    }

    [Fact]
    public void CueValidation_Missing_ListsWhatIsNotDefined()
    {
        Assert.Equal(new[] { "b" }, CueValidation.Missing(new[] { "a", "c" }, new[] { "a", "b" }));
        Assert.Empty(CueValidation.Missing(new[] { "a" }, Array.Empty<string>()));
    }

    // --- crossfade ---------------------------------------------------------------------------------------------

    [Fact]
    public void Crossfade_FirstTrackFadesInFromSilence()
    {
        var f = new MusicCrossfader();
        Assert.Equal(CrossfadeResult.Started, f.Request("a", 2f));
        Assert.Equal("a", f.Current);
        Assert.Null(f.Previous);
        Assert.Equal(0f, f.CurrentGain, 3);
        f.Tick(1f);
        Assert.InRange(f.CurrentGain, 0.65f, 0.75f); // sin(45 deg)
        f.Tick(5f);
        Assert.Equal(1f, f.CurrentGain, 3);
        Assert.False(f.IsFading);
    }

    [Fact]
    public void Crossfade_SameTrackIsUnchanged_SoSharedMusicCarriesOn()
    {
        var f = new MusicCrossfader();
        f.Request("a", 1f);
        f.Tick(2f);
        Assert.Equal(CrossfadeResult.Unchanged, f.Request("a", 1f));
        Assert.Equal(1f, f.CurrentGain, 3);
        Assert.False(f.IsFading);
    }

    [Fact]
    public void Crossfade_OutgoingFadesOutAsIncomingFadesIn_WithEqualPower()
    {
        var f = new MusicCrossfader();
        f.Request("a", 0f);
        Assert.Equal(1f, f.CurrentGain, 3);
        f.Request("b", 2f);
        Assert.Equal("b", f.Current);
        Assert.Equal("a", f.Previous);
        Assert.Equal(1f, f.PreviousGain, 3);
        Assert.Equal(0f, f.CurrentGain, 3);
        f.Tick(1f);
        float sum = f.CurrentGain * f.CurrentGain + f.PreviousGain * f.PreviousGain;
        Assert.Equal(1f, sum, 3); // equal power
        f.Tick(1f);
        Assert.Equal(1f, f.CurrentGain, 3);
        Assert.Null(f.Previous);
        Assert.Equal(0f, f.PreviousGain);
    }

    [Fact]
    public void Crossfade_ZeroSecondsSwitchesAtOnce()
    {
        var f = new MusicCrossfader();
        f.Request("a", 0f);
        f.Request("b", 0f);
        Assert.Equal("b", f.Current);
        Assert.Null(f.Previous);
        Assert.Equal(1f, f.CurrentGain, 3);
    }

    [Fact]
    public void Crossfade_RequestMidFadeKeepsTheReachedVolume_NoPop()
    {
        var f = new MusicCrossfader();
        f.Request("a", 0f);
        f.Request("b", 2f);
        f.Tick(1f);
        float bGain = f.CurrentGain;
        f.Request("c", 2f);
        Assert.Equal("c", f.Current);
        Assert.Equal("b", f.Previous);
        Assert.Equal(bGain, f.PreviousGain, 3);
        Assert.Equal(0f, f.CurrentGain, 3);
    }

    [Fact]
    public void Crossfade_BackToTheFadingOutTrackResumesIt()
    {
        var f = new MusicCrossfader();
        f.Request("a", 0f);
        f.Request("b", 2f);
        f.Tick(0.5f);
        float aGain = f.PreviousGain;
        Assert.Equal(CrossfadeResult.Resumed, f.Request("a", 2f));
        Assert.Equal("a", f.Current);
        Assert.Equal("b", f.Previous);
        Assert.Equal(aGain, f.CurrentGain, 3); // continues from where it was
    }

    [Fact]
    public void Crossfade_NullFadesEverythingOut()
    {
        var f = new MusicCrossfader();
        f.Request("a", 0f);
        f.Request(null, 1f);
        Assert.Null(f.Current);
        Assert.Equal("a", f.Previous);
        Assert.Equal(0f, f.CurrentGain);
        f.Tick(2f);
        Assert.Null(f.Previous);
        Assert.Equal(0f, f.PreviousGain);
    }

    // --- volume ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(0.5f, -6.0206f)]
    [InlineData(0.1f, -20f)]
    public void VolumeMath_LinearToDb(float linear, float db)
    {
        Assert.Equal(db, VolumeMath.LinearToDb(linear), 2);
        Assert.Equal(linear, VolumeMath.DbToLinear(db), 3);
    }

    [Fact]
    public void VolumeMath_SilenceAndClamping()
    {
        Assert.Equal(VolumeMath.SilenceDb, VolumeMath.LinearToDb(0f));
        Assert.Equal(VolumeMath.SilenceDb, VolumeMath.LinearToDb(-1f));
        Assert.Equal(VolumeMath.SilenceDb, VolumeMath.LinearToDb(float.NaN));
        Assert.Equal(0f, VolumeMath.DbToLinear(VolumeMath.SilenceDb));
        Assert.Equal(0f, VolumeMath.SliderToDb(5f));
        Assert.Equal(VolumeMath.SilenceDb, VolumeMath.SliderToDb(-2f));
        Assert.True(VolumeMath.IsSilent(0f));
        Assert.False(VolumeMath.IsSilent(0.2f));
    }

    // --- footsteps ---------------------------------------------------------------------------------------------

    [Fact]
    public void Footsteps_OneStepPerStrideWhileWalking()
    {
        var t = new FootstepTimer(stride: 50f, minSpeed: 20f);
        int steps = 0;
        for (int i = 0; i < 100; i++) if (t.Update(200f, 0.01f)) steps++; // 1 s at 200 px/s = 200 px
        Assert.InRange(steps, 3, 4);
    }

    [Fact]
    public void Footsteps_StandingMakesNoSound_AndStartingSoundsAfterHalfAStride()
    {
        var t = new FootstepTimer(stride: 50f, minSpeed: 20f);
        for (int i = 0; i < 50; i++) Assert.False(t.Update(5f, 0.02f));
        // 25 px to go at 100 px/s: no step for the first 0.2 s, one by 0.26 s.
        bool early = false;
        for (int i = 0; i < 20; i++) early |= t.Update(100f, 0.01f);
        Assert.False(early);
        bool later = false;
        for (int i = 0; i < 10; i++) later |= t.Update(100f, 0.01f);
        Assert.True(later);
    }

    [Fact]
    public void Footsteps_FasterWalkingStepsMoreOften_AndHugeTicksGiveOneStep()
    {
        int Count(float speed)
        {
            var t = new FootstepTimer(50f, 20f);
            int n = 0;
            for (int i = 0; i < 200; i++) if (t.Update(speed, 0.01f)) n++;
            return n;
        }
        Assert.True(Count(300f) > Count(150f));
        var big = new FootstepTimer(50f, 20f);
        Assert.True(big.Update(100f, 10f));
        Assert.False(big.Update(100f, 0.001f));
    }

    // --- settings file -----------------------------------------------------------------------------------------

    [Fact]
    public void Settings_RoundTripThroughTheFile()
    {
        var file = new SettingsFile();
        new AudioSettings(0.5f, 0.25f, 1f).Write(file);
        AudioSettings back = AudioSettings.Read(SettingsFile.Parse(file.Serialize()));
        Assert.Equal(0.5f, back.Master, 3);
        Assert.Equal(0.25f, back.Music, 3);
        Assert.Equal(1f, back.Sfx, 3);
    }

    [Fact]
    public void Settings_SerializedTextIsConfigFileStyle()
    {
        var file = new SettingsFile();
        new AudioSettings(0.8f, 0.6f, 0.8f).Write(file);
        Assert.Equal("[audio]\n\nmaster=0.8\nmusic=0.6\nsfx=0.8\n\n", file.Serialize());
    }

    [Fact]
    public void Settings_MissingOrBrokenFilesGiveDefaults()
    {
        Assert.Equal(AudioSettings.Default, AudioSettings.Read(SettingsFile.Parse(null)));
        Assert.Equal(AudioSettings.Default, AudioSettings.Read(SettingsFile.Parse("")));
        Assert.Equal(AudioSettings.Default, AudioSettings.Read(SettingsFile.Parse("garbage\n[audio\nmaster")));
        AudioSettings partial = AudioSettings.Read(SettingsFile.Parse("[audio]\nmusic=0.1\nsfx=oops\n"));
        Assert.Equal(AudioSettings.Default.Master, partial.Master);
        Assert.Equal(0.1f, partial.Music, 3);
        Assert.Equal(AudioSettings.Default.Sfx, partial.Sfx);
    }

    [Fact]
    public void Settings_ValuesAreClamped_AndNanFallsBack()
    {
        AudioSettings s = AudioSettings.Read(SettingsFile.Parse("[audio]\nmaster=7\nmusic=-1\nsfx=nan\n"));
        Assert.Equal(1f, s.Master);
        Assert.Equal(0f, s.Music);
        Assert.Equal(AudioSettings.Default.Sfx, s.Sfx);
        Assert.Equal(AudioSettings.Default.Master, new AudioSettings(float.NaN, 0f, 0f).Clamped().Master);
    }

    [Fact]
    public void Settings_KeepOtherSectionsAndCommentsAreSkipped()
    {
        SettingsFile file = SettingsFile.Parse("; hello\n[video]\nfullscreen=1\n\n[audio]\nmaster=0.3\n");
        new AudioSettings(0.9f, 0.1f, 0.2f).Write(file);
        string text = file.Serialize();
        Assert.Contains("[video]\n\nfullscreen=1", text);
        Assert.Equal(0.9f, AudioSettings.Read(SettingsFile.Parse(text)).Master, 3);
        Assert.True(text.IndexOf("[video]", StringComparison.Ordinal) < text.IndexOf("[audio]", StringComparison.Ordinal));
    }

    [Fact]
    public void Settings_UseTheInvariantCulture()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var file = new SettingsFile();
            new AudioSettings(0.55f, 0.5f, 0.5f).Write(file);
            Assert.Contains("master=0.55", file.Serialize());
            Assert.Equal(0.55f, AudioSettings.Read(SettingsFile.Parse(file.Serialize())).Master, 3);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void CueIds_AreUniqueAndComplete()
    {
        Assert.Equal(CueIds.All.Count, CueIds.All.Distinct().Count());
        var constants = typeof(CueIds).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!).ToList();
        Assert.Equal(constants.OrderBy(x => x), CueIds.All.OrderBy(x => x));
    }
}
