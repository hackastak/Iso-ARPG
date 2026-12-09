#!/usr/bin/env python3
"""Vendors the free sound effects and music into game/audio/ and writes the Godot resources that use them (GD-17).

Sources (all free, CC0, no account; they stay outside the repo, never commit the zips):
  <assets>/audio-gd17/kenney/rpg-audio.zip           Kenney "RPG Audio"        https://kenney.nl/assets/rpg-audio
  <assets>/audio-gd17/kenney/impact-sounds.zip       Kenney "Impact Sounds"    https://kenney.nl/assets/impact-sounds
  <assets>/audio-gd17/kenney/interface-sounds.zip    Kenney "Interface Sounds" https://kenney.nl/assets/interface-sounds
  <assets>/audio-gd17/kenney/music-jingles.zip       Kenney "Music Jingles"    https://kenney.nl/assets/music-jingles
  <assets>/audio-gd17/village_old_tower_inn.ogg      RandomMind "Medieval: The Old Tower Inn" (loop version)
  <assets>/audio-gd17/harbor_rejoicing.ogg           RandomMind "Medieval: Rejoicing" (loop version)
  <assets>/audio-gd17/interior_old_tower_inn_muffled.ogg   the Old Tower Inn loop, low-passed (derived work, CC0)
  <assets>/audio-gd19/combat_medieval_battle.ogg     RandomMind "Medieval: Battle" (trimmed to 70 s; GD-19)
The music files are made from the WAVs on OpenGameArt with ffmpeg (see docs/audio.md, "Where the music came
from"). Default <assets> is ~/Developer/GODOT/assets.

Writes:
  game/audio/sfx/kenney_<pack>/<file>.ogg (+ .import, + LICENSE.txt)   only the files the CUES below use
  game/audio/music/<file>.ogg (+ .import with loop=true)
  game/resources/audio/audio_library.tres      AudioLibraryData: one SfxData per cue in CUES
  game/resources/audio/music/<id>.tres         one MusicData per track in MUSIC
Re-running is safe: files are only rewritten when their content changes and an existing .import keeps its uid.
Cue volumes were set from measured levels (ffmpeg volumedetect mean volume) so the cues sit together; see docs/audio.md.
"""
import hashlib, os, random, re, sys, zipfile

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "game"))
ASSETS = os.path.expanduser(sys.argv[1] if len(sys.argv) > 1 else "~/Developer/GODOT/assets")
AUDIO_SRC = os.path.join(ASSETS, "audio-gd17")
COMBAT_DEFAULT = "combat_medieval_battle"  # the MUSIC id the sound library uses for areas without their own combat track

PACKS = {  # key -> (zip name, folder in game/audio/sfx)
    "rpg": ("rpg-audio.zip", "kenney_rpg_audio"),
    "impact": ("impact-sounds.zip", "kenney_impact_sounds"),
    "ui": ("interface-sounds.zip", "kenney_interface_sounds"),
    "jingles": ("music-jingles.zip", "kenney_music_jingles"),
}

def impact(prefix, n): return [("impact", f"{prefix}_{i:03d}.ogg") for i in range(n)]

# id: streams [(pack, file)], volume_db, variance_db, pitch (min, max), cooldown, max_voices, ui bus, positional, max distance
CUES = [
    dict(id="player_swing", streams=[("rpg", "knifeSlice.ogg"), ("rpg", "knifeSlice2.ogg")], vol=-4.0, var=1.0, pitch=(0.92, 1.08), cd=0.0, voices=2, dist=800),
    dict(id="enemy_swing", streams=[("rpg", "knifeSlice.ogg"), ("rpg", "knifeSlice2.ogg")], vol=-6.0, var=1.0, pitch=(0.72, 0.88), cd=0.1, voices=3, dist=700),
    dict(id="hit_enemy", streams=impact("impactPunch_medium", 5), vol=0.0, var=1.5, pitch=(0.9, 1.1), cd=0.04, voices=4, dist=800),
    dict(id="player_hurt", streams=impact("impactPunch_heavy", 5), vol=0.0, var=1.0, pitch=(0.88, 1.0), cd=0.1, voices=2, dist=800),
    dict(id="enemy_death", streams=impact("impactSoft_heavy", 5), vol=-2.5, var=1.5, pitch=(0.85, 1.05), cd=0.05, voices=3, dist=800),
    dict(id="footstep", streams=impact("footstep_grass", 5), vol=-3.5, var=1.5, pitch=(0.9, 1.1), cd=0.12, voices=3, dist=600),
    dict(id="footstep_deck", streams=impact("footstep_wood", 5), vol=-9.5, var=1.5, pitch=(0.9, 1.1), cd=0.12, voices=3, dist=600),
    dict(id="footstep_interior", streams=impact("footstep_wood", 5), vol=-9.5, var=1.5, pitch=(0.85, 1.0), cd=0.12, voices=3, dist=600),
    dict(id="item_pickup", streams=[("rpg", "handleSmallLeather.ogg"), ("rpg", "handleSmallLeather2.ogg"), ("rpg", "handleCoins2.ogg")], vol=9.0, var=1.0, pitch=(0.95, 1.08), cd=0.05, voices=3, dist=800),
    dict(id="chest_open", streams=[("rpg", "creak1.ogg"), ("rpg", "creak2.ogg"), ("rpg", "creak3.ogg")], vol=0.0, var=1.0, pitch=(0.95, 1.05), cd=0.2, voices=1, dist=800),
    dict(id="door_open", streams=[("rpg", "doorOpen_1.ogg"), ("rpg", "doorOpen_2.ogg")], vol=-1.0, var=1.0, pitch=(0.95, 1.05), cd=0.3, voices=1, dist=800),
    dict(id="door_close", streams=[("rpg", f"doorClose_{i}.ogg") for i in (1, 2, 3, 4)], vol=-5.0, var=1.0, pitch=(0.95, 1.05), cd=0.3, voices=1, dist=800),
    dict(id="travel_depart", streams=impact("impactPlank_medium", 3), vol=0.0, var=1.0, pitch=(0.9, 1.0), cd=0.5, voices=1, positional=False),
    dict(id="travel_arrive", streams=impact("impactWood_medium", 3), vol=0.0, var=1.0, pitch=(0.85, 0.95), cd=0.5, voices=1, positional=False),
    dict(id="dialogue_open", streams=[("rpg", "cloth2.ogg"), ("rpg", "cloth3.ogg")], vol=4.0, var=1.0, pitch=(0.95, 1.05), cd=0.1, voices=1, positional=False),
    dict(id="dialogue_advance", streams=[("ui", "select_001.ogg"), ("ui", "select_002.ogg")], vol=-9.0, var=1.0, pitch=(0.9, 1.1), cd=0.05, voices=2, ui=True, positional=False),
    dict(id="quest_start", streams=[("jingles", "Pizzicato jingles/jingles_PIZZI03.ogg"), ("jingles", "Pizzicato jingles/jingles_PIZZI02.ogg")], vol=-7.5, var=0.0, pitch=(1.0, 1.0), cd=0.3, voices=1, ui=True, positional=False),
    dict(id="quest_progress", streams=[("ui", "pluck_001.ogg"), ("ui", "pluck_002.ogg")], vol=-5.0, var=1.0, pitch=(0.95, 1.05), cd=0.2, voices=2, ui=True, positional=False),
    dict(id="quest_complete", streams=[("jingles", "Steel jingles/jingles_STEEL03.ogg"), ("jingles", "Steel jingles/jingles_STEEL01.ogg")], vol=-7.0, var=0.0, pitch=(1.0, 1.0), cd=0.3, voices=1, ui=True, positional=False),
    dict(id="inventory_open", streams=[("rpg", "beltHandle1.ogg"), ("rpg", "beltHandle2.ogg")], vol=3.0, var=1.0, pitch=(0.95, 1.05), cd=0.1, voices=1, ui=True, positional=False),
    dict(id="inventory_close", streams=[("rpg", "clothBelt.ogg"), ("rpg", "clothBelt2.ogg")], vol=3.0, var=1.0, pitch=(0.95, 1.05), cd=0.1, voices=1, ui=True, positional=False),
    dict(id="journal_open", streams=[("rpg", "bookOpen.ogg")], vol=9.0, var=1.0, pitch=(0.95, 1.05), cd=0.1, voices=1, ui=True, positional=False),
    dict(id="journal_close", streams=[("rpg", "bookClose.ogg")], vol=-5.0, var=1.0, pitch=(0.95, 1.05), cd=0.1, voices=1, ui=True, positional=False),
    dict(id="craft_item", streams=[("rpg", "chop.ogg"), ("rpg", "metalLatch.ogg")], vol=-3.0, var=1.0, pitch=(0.95, 1.05), cd=0.08, voices=2, ui=True, positional=False),
    dict(id="ui_click", streams=[("ui", "click_001.ogg"), ("ui", "select_003.ogg")], vol=0.0, var=0.5, pitch=(0.95, 1.05), cd=0.03, voices=2, ui=True, positional=False),
]

MUSIC = [  # id, source file in AUDIO_SRC, volume_db, fade seconds
    dict(id="village_old_tower_inn", file="village_old_tower_inn.ogg", vol=-3.0, fade=2.5),
    dict(id="harbor_rejoicing", file="harbor_rejoicing.ogg", vol=-9.0, fade=2.5),
    dict(id="interior_muffled", file="interior_old_tower_inn_muffled.ogg", vol=-1.0, fade=1.5),
    # GD-19: the combat track (source folder audio-gd19: RandomMind's WAV trimmed to its 70 s of music and encoded)
    dict(id="combat_medieval_battle", file="combat_medieval_battle.ogg", vol=-6.0, fade=1.2, src="audio-gd19"),
]

IMPORT = """[remap]

importer="oggvorbisstr"
type="AudioStreamOggVorbis"
uid="{uid}"
path="res://.godot/imported/{name}-{md5}.oggvorbisstr"

[deps]

source_file="{res}"
dest_files=["res://.godot/imported/{name}-{md5}.oggvorbisstr"]

[params]

loop={loop}
loop_offset=0
bpm=0
beat_count=0
bar_beats=4
"""

def uid_text(n):
    chars = "abcdefghijklmnopqrstuvwxy01234567"  # Godot's alphabet has no 'z'
    s = ""
    while True:
        s = chars[n % 33] + s
        n //= 33
        if n == 0: break
    return "uid://" + s

def write(rel, data, binary=False):
    full = os.path.join(ROOT, rel)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    mode, kw = ("rb", {}) if binary else ("r", {"encoding": "utf-8"})
    old = open(full, mode, **kw).read() if os.path.exists(full) else None
    if old != data:
        if binary: open(full, "wb").write(data)
        else: open(full, "w", encoding="utf-8", newline="\n").write(data)

def write_import(rel_ogg, loop):
    res = "res://" + rel_ogg
    imp = os.path.join(ROOT, rel_ogg + ".import")
    uid = None
    if os.path.exists(imp):
        m = re.search(r'uid="(uid://[a-z0-9]+)"', open(imp, encoding="utf-8").read())
        if m: uid = m.group(1)
    if uid is None: uid = uid_text(random.SystemRandom().randrange(1, 2**63 - 1))
    write(rel_ogg + ".import", IMPORT.format(uid=uid, name=os.path.basename(rel_ogg), md5=hashlib.md5(res.encode()).hexdigest(),
                                             res=res, loop="true" if loop else "false"))

def fmt(x):
    s = f"{x:.4f}".rstrip("0").rstrip(".")
    return s if "." in s else s + ".0"

def main():
    zips = {k: zipfile.ZipFile(os.path.join(AUDIO_SRC, "kenney", z)) for k, (z, _) in PACKS.items()}
    members = {}
    for k, z in zips.items():
        for n in z.namelist(): members[(k, os.path.basename(n))] = n

    used = {}  # (pack, file) -> res path
    for cue in CUES:
        for (pack, f) in cue["streams"]:
            base = os.path.basename(f)
            member = members.get((pack, base))
            if member is None: sys.exit(f"{PACKS[pack][0]}: {f} not found")
            rel = f"audio/sfx/{PACKS[pack][1]}/{base}"
            write(rel, zips[pack].read(member), binary=True)
            write_import(rel, loop=False)
            used[(pack, f)] = "res://" + rel
    for pack, (_, folder) in PACKS.items():
        lic = members.get((pack, "License.txt"))
        if lic: write(f"audio/sfx/{folder}/LICENSE.txt", zips[pack].read(lic).decode("utf-8").replace("\r\n", "\n"))

    for t in MUSIC:
        src = os.path.join(ASSETS, t.get("src", "audio-gd17"), t["file"])
        if not os.path.exists(src): sys.exit(f"missing music file {src}")
        rel = f"audio/music/{t['file']}"
        write(rel, open(src, "rb").read(), binary=True)
        write_import(rel, loop=True)

    write("audio/music/SOURCES.txt", """Music in this folder (all CC0 1.0, free, no attribution required; see CREDITS.md at the repo root):

village_old_tower_inn.ogg           "Medieval: The Old Tower Inn" (loop version) by RandomMind
                                    https://opengameart.org/content/medieval-the-old-tower-inn
interior_old_tower_inn_muffled.ogg  the same loop, low-passed at 1.1 kHz and 6 dB quieter (derived by us; CC0 allows edits)
harbor_rejoicing.ogg                "Medieval: Rejoicing" (loop version) by RandomMind
                                    https://opengameart.org/content/medieval-rejoicing
combat_medieval_battle.ogg          "Medieval: Battle" by RandomMind (the first 70 s of battle.wav, last 0.2 s faded; it has no loop
                                    version, so it loops by restarting) https://opengameart.org/content/medieval-battle

Converted from the WAVs on OpenGameArt with ffmpeg (see docs/audio.md).
""")

    # --- the library ---
    paths = sorted(set(used.values()))
    ids = {p: f"s_{i + 1}" for i, p in enumerate(paths)}
    out = [f'[gd_resource type="Resource" script_class="AudioLibraryData" load_steps={len(paths) + len(CUES) + 4} format=3]', ""]
    out.append('[ext_resource type="Script" path="res://src/Data/AudioLibraryData.cs" id="1_lib"]')
    out.append('[ext_resource type="Script" path="res://src/Data/SfxData.cs" id="2_sfx"]')
    out.append(f'[ext_resource type="Resource" path="res://resources/audio/music/{COMBAT_DEFAULT}.tres" id="3_combat"]')
    for p in paths: out.append(f'[ext_resource type="AudioStream" path="{p}" id="{ids[p]}"]')
    out.append("")
    for c in CUES:
        out.append(f'[sub_resource type="Resource" id="Resource_{c["id"]}"]')
        out.append('script = ExtResource("2_sfx")')
        out.append(f'Id = "{c["id"]}"')
        refs = ", ".join(f'ExtResource("{ids[used[s]]}")' for s in c["streams"])
        out.append(f"Streams = Array[AudioStream]([{refs}])")
        out.append(f'VolumeDb = {fmt(c["vol"])}')
        if c.get("var"): out.append(f'VolumeVarianceDb = {fmt(c["var"])}')
        if c["pitch"][0] != 1.0: out.append(f'PitchMin = {fmt(c["pitch"][0])}')
        if c["pitch"][1] != 1.0: out.append(f'PitchMax = {fmt(c["pitch"][1])}')
        if c.get("ui"): out.append("Bus = 1")
        if c.get("cd"): out.append(f'Cooldown = {fmt(c["cd"])}')
        if c["voices"] != 4: out.append(f'MaxVoices = {c["voices"]}')
        if c.get("positional") is False: out.append("Positional = false")
        if c.get("dist") and c["dist"] != 900: out.append(f'MaxDistance = {fmt(c["dist"])}')
        out.append("")
    out.append("[resource]")
    out.append('script = ExtResource("1_lib")')
    out.append("Cues = Array[ExtResource(\"2_sfx\")]([" + ", ".join(f'SubResource("Resource_{c["id"]}")' for c in CUES) + "])")
    out.append('DefaultCombatMusic = ExtResource("3_combat")')
    out.append("CombatHoldSeconds = 5.0")
    out.append("CombatEnterDelay = 0.3")
    out.append("")
    write("resources/audio/audio_library.tres", "\n".join(out))

    # --- the tracks ---
    for t in MUSIC:
        res = f"res://audio/music/{t['file']}"
        txt = "\n".join([
            '[gd_resource type="Resource" script_class="MusicData" load_steps=3 format=3]', "",
            '[ext_resource type="Script" path="res://src/Data/MusicData.cs" id="1_music"]',
            f'[ext_resource type="AudioStream" path="{res}" id="2_stream"]', "",
            "[resource]", 'script = ExtResource("1_music")', f'Id = "{t["id"]}"', 'Stream = ExtResource("2_stream")',
            f'VolumeDb = {fmt(t["vol"])}', f'FadeSeconds = {fmt(t["fade"])}', ""])
        write(f"resources/audio/music/{t['id']}.tres", txt)

    n = len(used)
    size = sum(os.path.getsize(os.path.join(dp, f)) for dp, _, fs in os.walk(os.path.join(ROOT, "audio")) for f in fs)
    print(f"{len(CUES)} cues, {n} sfx files, {len(MUSIC)} tracks; game/audio is {size / 1024:.0f} KB")

main()
