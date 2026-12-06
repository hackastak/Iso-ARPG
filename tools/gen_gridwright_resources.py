#!/usr/bin/env python3
"""Vendors the Gridwright 2x art into game/art/gridwright/ and writes the Godot resources that use it.

Reads the purchased zips directly (they stay outside the repo; never commit them):
  <assets>/isometric-tileset-pixel-art-32x32-blocks-buildings-full-pack.zip      (Gridwright Isometric Tiles v1.0)
  <assets>/isometric-characters-pixel-art-8-directions-animated-full-pack.zip    (Gridwright Isometric Characters v1.0)
  <assets>/isometric-interiors-pixel-art-32x32-furniture-walls-full-pack.zip     (Gridwright Isometric Interiors v1.0)
  <assets>/isometric-harbor-pixel-art-port-ships-docks-lighthouse-full-pack.zip  (Gridwright Isometric Harbor v1.0)
Default <assets> is ~/Developer/GODOT/assets. Only 2x files are copied (2x = our 64x32 tiles; 1x/3x/Preview are not).

Writes:
  game/art/gridwright/tiles/      Sheets/*_2x.png + .json (all 12 categories), isometric.json, LICENSE.txt, README.txt
  game/art/gridwright/characters/ <name>/<name>_<anim>.png + <name>.json for CHARACTERS, effects/shadow.png,
                                  LICENSE.txt, README.txt
  a .png.import next to every copied PNG (lossless, no mipmaps, same settings as the placeholder tiles; an existing
  .import keeps its uid)
  game/resources/tilesets/gridwright_2x.tres   TileSet: source 0 floors, 1 blocks (collision), 2 fences/walls/hedges
                                                (collision); layout matches Game.Core.Tiles.GridwrightTiles
  game/resources/props/gridwright/*.tres       one PropData per map letter in PROPS / OBJECTS below
  game/resources/props/gridwright_props.tres   PropSetData listing them (LevelBuilder.Props)
  game/art/gridwright/interiors/  Sheets/<INTERIOR_SHEETS>_2x.png + .json only, isometric.json, LICENSE.txt, README.txt
  game/resources/props/interiors/*.tres        one PropData per letter in INTERIOR_PROPS (furniture)
  game/resources/props/interior_props.tres     PropSetData for interiors (AreaData.Props of an interior)
  game/resources/interiors/walls_<style>.tres  WallFinishData per style in WALL_STYLES (AreaData.Walls)
  game/art/gridwright/harbor/     Sheets/<HARBOR_SHEETS>_2x.png + .json only, isometric.json, LICENSE.txt, README.txt
  game/resources/props/harbor/*.tres           one PropData per letter in HARBOR_PROPS / HARBOR_OBJECTS (listed in the
                                                outdoor set gridwright_props.tres, after the Tiles letters)
  game/resources/harbor/dock_deck.tres         DeckFinishData: the dock deck pieces drawn on '+' cells
  The TileSet also gets source 3: the harbor floors (water for '~').

Usage: python3 tools/gen_gridwright_resources.py [--assets DIR]   (from anywhere; safe to re-run)
"""
import argparse, hashlib, json, os, random, re, sys, zipfile

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "game"))
TILES_ZIP = "isometric-tileset-pixel-art-32x32-blocks-buildings-full-pack.zip"
CHARS_ZIP = "isometric-characters-pixel-art-8-directions-animated-full-pack.zip"
TILES_DIR = "art/gridwright/tiles"
CHARS_DIR = "art/gridwright/characters"
INTERIORS_ZIP = "isometric-interiors-pixel-art-32x32-furniture-walls-full-pack.zip"
INTERIORS_DIR = "art/gridwright/interiors"
# Only the interior sheets we use (2x): walls, furniture categories and their shadows.
INTERIOR_SHEETS = ["walls", "bedroom", "kitchen", "living", "shop", "shadows"]
WALL_STYLES = ["plaster", "planks", "stone"]
# Furniture letters, only meaningful in interior maps (an interior's AreaData.Props is the interior prop set, so these
# letters don't clash with the outdoor ones). Lower case: one cell. Upper case: fills its footprint (cols x rows).
# Not used: w f h (walls), e (enemy), P (player). sw pieces stand against the ne (back right) wall, se pieces
# against the nw (back left) wall.
INTERIOR_PROPS = {
    "b": ("barrel", "Barrel"),
    "c": ("crate", "Crate"),
    "s": ("stool", "Stool"),
    "t": ("round_table", "Table"),
    "l": ("floor_lamp", "Lamp"),
    "m": ("nightstand_sw", "Nightstand"),
    "k": ("kitchen_counter_sw", "Counter"),
    "n": ("stove_sw", "Stove"),
    "g": ("goods_shelf_sw", "Shelf"),
    "q": ("bookshelf_se", "Bookshelf"),
    "r": ("wardrobe_se", "Wardrobe"),
    "a": ("armchair_sw", "Armchair"),
    "d": ("dining_chair_se", "Chair"),
    "x": ("fireplace_ne", "Fireplace"),
    "y": ("fireplace_nw", "Fireplace"),
}
INTERIOR_OBJECTS = {
    "B": ("bed_single_se", "Bed"),
    "D": ("bed_double_sw", "Double bed"),
    "T": ("dining_table_nwse", "Table"),
    "K": ("shop_counter_sw", "Counter"),
    "R": ("dresser_sw", "Dresser"),
    "V": ("tavern_table_se", "Table"),
}
HARBOR_ZIP = "isometric-harbor-pixel-art-port-ships-docks-lighthouse-full-pack.zip"
HARBOR_DIR = "art/gridwright/harbor"
# Only the harbor sheets we use (2x): floors (water), docks (deck pieces), the props below and their shadows.
HARBOR_SHEETS = ["floors", "docks", "ships", "buildings", "market", "lights", "water", "cargo", "shadows"]
# Harbor letters. Outdoor maps share one letter set (gridwright_props.tres), so these take letters the Tiles props
# leave free. Ships and buoys float: put them on water ('~') cells, one cell off the shore.
HARBOR_PROPS = {
    "q": ("rope_coil", "Rope coil"),
    "y": ("anchor", "Anchor"),
}
HARBOR_OBJECTS = {
    "B": ("rowboat_se", "Rowboat"),
    "W": ("warehouse_sw", "Warehouse"),
    "F": ("fish_stall_sw", "Fish stall"),
    "K": ("crane_ne", "Crane"),
    "H": ("lighthouse", "Lighthouse"),
    "U": ("buoy", "Buoy"),
}
# Moored boats: the pack's _f1.._f4 is a rowing cycle. Keep one still frame and bob them like a buoy (amplitude px;
# period matches the buoy's 4 frames at 6 fps). The buoy itself keeps its frames (that loop is the bob).
BOB = {"rowboat_se": 2.0}
# DeckFinishData property -> harbor sprite (Game.Core.World.DeckPiece names).
DECK_PIECES = {"Nesw": "dock_nesw", "Nwse": "dock_nwse", "EndNe": "dock_end_ne", "EndNw": "dock_end_nw",
               "EndSe": "dock_end_se", "EndSw": "dock_end_sw"}
SCALE = 2

# Characters to vendor (2x sheets). knight = player, skeleton = the Bandit enemy for now.
CHARACTERS = ["knight", "skeleton"]

# Map letter -> Gridwright sprite. Lower case: props (one cell, small blocking diamond). Upper case: large objects
# (their letter fills the whole footprint in the map). Animated sprites list their frames; fps per README.
PROPS = {
    "o": ("rock_large", "Rock"),
    "t": ("tree_oak_large", "Oak"),
    "p": ("tree_pine", "Pine"),
    "i": ("tree_birch", "Birch"),
    "d": ("tree_dead", "Dead tree"),
    "u": ("bush_green", "Bush"),
    "r": ("stump", "Stump"),
    "x": ("campfire", "Campfire"),
    "z": ("brazier", "Brazier"),
    "b": ("barrel", "Barrel"),
    "c": ("crate", "Crate"),
    "k": ("crates_stack", "Crates"),
    "s": ("sacks", "Sacks"),
    "v": ("woodpile", "Woodpile"),
    "l": ("lamp_post_lit", "Lamp post"),
    "g": ("signpost", "Signpost"),
    "a": ("haystack", "Haystack"),
    "n": ("tent", "Tent"),
    "m": ("anvil", "Anvil"),
    "j": ("chest_closed", "Chest"),
}
OBJECTS = {
    "C": ("cottage_left", "Cottage"),
    "S": ("stone_house_left", "Stone house"),
    "L": ("log_cabin_right", "Log cabin"),
    "D": ("woodcutter_shed_left", "Woodcutter's shed"),
    "T": ("tower_left", "Tower"),
    "E": ("mine_entrance_left", "Mine entrance"),
    "O": ("well", "Well"),
    "M": ("market_stall_nwse", "Market stall"),
    "N": ("market_stall_nesw", "Market stall"),
}
ANIM_FPS = {"campfire": 8, "brazier": 8, "fireplace_ne": 8, "fireplace_nw": 8}

IMPORT_TEMPLATE = """[remap]

importer="texture"
type="CompressedTexture2D"
uid="{uid}"
path="res://.godot/imported/{name}-{md5}.ctex"
metadata={{
"vram_texture": false
}}

[deps]

source_file="{res}"
dest_files=["res://.godot/imported/{name}-{md5}.ctex"]

[params]

compress/mode=0
compress/high_quality=false
compress/lossy_quality=0.7
compress/uastc_level=0
compress/rdo_quality_loss=0.0
compress/hdr_compression=1
compress/normal_map=0
compress/channel_pack=0
mipmaps/generate=false
mipmaps/limit=-1
roughness/mode=0
roughness/src_normal=""
process/channel_remap/red=0
process/channel_remap/green=1
process/channel_remap/blue=2
process/channel_remap/alpha=3
process/fix_alpha_border=true
process/premult_alpha=false
process/normal_map_invert_y=false
process/hdr_as_srgb=false
process/hdr_clamp_exposure=false
process/size_limit=0
detect_3d/compress_to=1
"""

def uid_text(n):
    # Godot's uid alphabet has no 'z' (it rewrote ours on import); stay in a-y and 0-7, which it accepts.
    chars = "abcdefghijklmnopqrstuvwxy01234567"
    s = ""
    while True:
        s = chars[n % 33] + s
        n //= 33
        if n == 0: break
    return "uid://" + s

def write(rel, data, binary=False):
    full = os.path.join(ROOT, rel)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    if binary:
        old = open(full, "rb").read() if os.path.exists(full) else None
        if old != data: open(full, "wb").write(data)
    else:
        old = open(full, encoding="utf-8").read() if os.path.exists(full) else None
        if old != data: open(full, "w", encoding="utf-8", newline="\n").write(data)

def write_import(rel_png):
    res = "res://" + rel_png
    imp = os.path.join(ROOT, rel_png + ".import")
    uid = None
    if os.path.exists(imp):
        m = re.search(r'uid="(uid://[a-z0-9]+)"', open(imp, encoding="utf-8").read())
        if m: uid = m.group(1)
    if uid is None:
        uid = uid_text(random.SystemRandom().randrange(1, 2**63 - 1))
    name = os.path.basename(rel_png)
    write(rel_png + ".import", IMPORT_TEMPLATE.format(uid=uid, name=name, md5=hashlib.md5(res.encode()).hexdigest(), res=res))

def copy_from_zip(z, prefix, member, dest_rel):
    data = z.read(prefix + member)
    write(dest_rel, data, binary=True)
    if dest_rel.endswith(".png"): write_import(dest_rel)
    return len(data)

def zip_prefix(z, folder_name):
    for n in z.namelist():
        if n.startswith(folder_name + "/"): return folder_name + "/"
    sys.exit(f"{folder_name}/ not found in zip")

# --- TileSet -------------------------------------------------------------------------------------------------------
def tileset(sheets, hsheets):
    def cells(sheet, rh, src=None):
        out = []
        for name, r in (src or sheets)[sheet]["sprites"].items():
            assert r["w"] == 64 and r["h"] == rh and r["x"] % 64 == 0 and r["y"] % rh == 0, (sheet, name, r)
            out.append((r["x"] // 64, r["y"] // rh, name))
        return out
    diamond = "PackedVector2Array(0, -16, 32, 0, 0, 16, -32, 0)"
    lines = ['[gd_resource type="TileSet" load_steps=9 format=3]', "",
             f'[ext_resource type="Texture2D" path="res://{TILES_DIR}/Sheets/floors_2x.png" id="1_floors"]',
             f'[ext_resource type="Texture2D" path="res://{TILES_DIR}/Sheets/blocks_2x.png" id="2_blocks"]',
             f'[ext_resource type="Texture2D" path="res://{TILES_DIR}/Sheets/fences_2x.png" id="3_fences"]',
             f'[ext_resource type="Texture2D" path="res://{HARBOR_DIR}/Sheets/floors_2x.png" id="4_harbor_floors"]', ""]
    lines += ['[sub_resource type="TileSetAtlasSource" id="TileSetAtlasSource_floors"]',
              'resource_name = "floors"', 'texture = ExtResource("1_floors")', "texture_region_size = Vector2i(64, 32)"]
    for x, y, _ in cells("floors", 32):
        lines.append(f"{x}:{y}/0 = 0")
    for sid, sheet, tex in (("blocks", "blocks", "2_blocks"), ("fences", "fences", "3_fences")):
        lines += ["", f'[sub_resource type="TileSetAtlasSource" id="TileSetAtlasSource_{sid}"]',
                  f'resource_name = "{sid}"', f'texture = ExtResource("{tex}")', "texture_region_size = Vector2i(64, 64)"]
        for x, y, _ in cells(sheet, 64):
            # 64x64 sprite, diamond at the bottom: draw 16 px up so the ground diamond sits on the cell; the whole
            # cell blocks (world layer), like the placeholder walls. Y-sort at the cell centre (y_sort_origin 0).
            lines += [f"{x}:{y}/0 = 0", f"{x}:{y}/0/texture_origin = Vector2i(0, 16)",
                      f"{x}:{y}/0/physics_layer_0/polygon_0/points = {diamond}"]
    # Harbor floors (water, deep water, cobble, sand, wharf boards; 3 variants each), flat like source 0, no collision
    # (water cells are blocked by a body the level builds, like room walls).
    lines += ["", '[sub_resource type="TileSetAtlasSource" id="TileSetAtlasSource_harbor_floors"]',
              'resource_name = "harbor_floors"', 'texture = ExtResource("4_harbor_floors")', "texture_region_size = Vector2i(64, 32)"]
    for x, y, _ in cells("floors", 32, hsheets):
        lines.append(f"{x}:{y}/0 = 0")
    lines += ["", "[resource]", "tile_shape = 1", "tile_layout = 5", "tile_size = Vector2i(64, 32)",
              "physics_layer_0/collision_layer = 1", "physics_layer_0/collision_mask = 0",
              'sources/0 = SubResource("TileSetAtlasSource_floors")',
              'sources/1 = SubResource("TileSetAtlasSource_blocks")',
              'sources/2 = SubResource("TileSetAtlasSource_fences")',
              'sources/3 = SubResource("TileSetAtlasSource_harbor_floors")', ""]
    write("resources/tilesets/gridwright_2x.tres", "\n".join(lines))

# --- Props ---------------------------------------------------------------------------------------------------------
def sheet_of(iso_entry):
    return iso_entry["file"].split("/")[2]  # PNG/1x/<category>/<name>.png

def prop_resource(glyph, sprite, title, iso, sheets, is_object, art_dir=TILES_DIR, out_dir="resources/props/gridwright"):
    frames = [sprite] if sprite in iso else [f"{sprite}_f{i}" for i in range(1, 5)]
    bob = BOB.get(sprite)
    if bob:  # still frame; PropInstance bobs the sprite
        frames = frames[:1]
    main = iso[frames[0]]
    cat = sheet_of(main)
    shadow = main.get("shadow")
    ext = [("Script", "res://src/Data/PropData.cs", "1_script"),
           ("Texture2D", f"res://{art_dir}/Sheets/{cat}_2x.png", "2_sheet")]
    if shadow:
        ext.append(("Texture2D", f"res://{art_dir}/Sheets/shadows_2x.png", "3_shadows"))
    subs = []
    def atlas(sid, tex, sheet, name):
        r = sheets[sheet]["sprites"][name]
        e = iso[name]
        assert (r["w"], r["h"]) == (e["size"][0] * SCALE, e["size"][1] * SCALE), (name, r, e["size"])
        subs.append(f'[sub_resource type="AtlasTexture" id="{sid}"]\natlas = ExtResource("{tex}")\n'
                    f'region = Rect2({r["x"]}, {r["y"]}, {r["w"]}, {r["h"]})\n')
    for i, f in enumerate(frames):
        atlas(f"AtlasTexture_f{i + 1}", "2_sheet", cat, f)
    if shadow:
        atlas("AtlasTexture_shadow", "3_shadows", "shadows", shadow)
    fw, fh = main["footprint"]
    ax, ay = main["anchor"]
    body = ["[resource]", 'script = ExtResource("1_script")', f'Glyph = "{glyph}"', f'DisplayName = "{title}"',
            f'SpriteName = "{sprite}"', 'Texture = SubResource("AtlasTexture_f1")']
    if len(frames) > 1:
        body.append("Frames = Array[Texture2D]([" + ", ".join(f'SubResource("AtlasTexture_f{i + 1}")' for i in range(len(frames))) + "])")
        body.append(f"Fps = {float(ANIM_FPS.get(sprite, 6))}")
    if bob:
        body.append(f"Bob = {float(bob)}")
        body.append("BobPeriod = 0.666667")  # 2/3 s, the buoy's 4 frames at 6 fps
    body.append(f"Anchor = Vector2({ax * SCALE}, {ay * SCALE})")
    body.append(f"Footprint = Vector2i({fw}, {fh})")
    if shadow:
        sx, sy = iso[shadow]["anchor"]
        body.append('Shadow = SubResource("AtlasTexture_shadow")')
        body.append(f"ShadowAnchor = Vector2({sx * SCALE}, {sy * SCALE})")
    head = f'[gd_resource type="Resource" script_class="PropData" load_steps={len(ext) + len(subs) + 1} format=3]\n\n'
    head += "".join(f'[ext_resource type="{t}" path="{p}" id="{i}"]\n' for t, p, i in ext) + "\n"
    text = head + "\n".join(subs) + "\n" + "\n".join(body) + "\n"
    rel = f"{out_dir}/{sprite}.tres"
    write(rel, text)
    return rel

def prop_set(rels, rel_out):
    ext = ['[ext_resource type="Script" path="res://src/Data/PropSetData.cs" id="1_script"]',
           '[ext_resource type="Script" path="res://src/Data/PropData.cs" id="2_propdata"]']
    ids = []
    for i, r in enumerate(rels):
        rid = f"{i + 3}_{os.path.splitext(os.path.basename(r))[0]}"
        ext.append(f'[ext_resource type="Resource" path="res://{r}" id="{rid}"]')
        ids.append(rid)
    text = (f'[gd_resource type="Resource" script_class="PropSetData" load_steps={len(ext) + 1} format=3]\n\n'
            + "\n".join(ext) + "\n\n[resource]\nscript = ExtResource(\"1_script\")\n"
            + 'Props = Array[ExtResource("2_propdata")]([' + ", ".join(f'ExtResource("{i}")' for i in ids) + "])\n")
    write(rel_out, text)

# Interior wall pieces per WallFinishData property (Game.Core.World.InteriorWallPiece names).
WALL_PIECES = {"Ne": "ne", "Nw": "nw", "Corner": "corner", "NeLow": "ne_low", "NwLow": "nw_low",
               "CornerLow": "corner_low", "NeDoorLow": "ne_door_low", "NwDoorLow": "nw_door_low"}

def wall_finish(style, iso, sheets):
    ext = [("Script", "res://src/Data/WallFinishData.cs", "1_script"),
           ("Texture2D", f"res://{INTERIORS_DIR}/Sheets/walls_2x.png", "2_sheet")]
    subs, body = [], ["[resource]", 'script = ExtResource("1_script")', f'Style = "{style}"']
    anchors = {}
    for prop, piece in WALL_PIECES.items():
        name = f"wall_{style}_{piece}"
        r, e = sheets["walls"]["sprites"][name], iso[name]
        assert (r["w"], r["h"]) == (e["size"][0] * SCALE, e["size"][1] * SCALE), name
        subs.append(f'[sub_resource type="AtlasTexture" id="AtlasTexture_{piece}"]\natlas = ExtResource("2_sheet")\n'
                    f'region = Rect2({r["x"]}, {r["y"]}, {r["w"]}, {r["h"]})\n')
        body.append(f'{prop} = SubResource("AtlasTexture_{piece}")')
        anchors["Low" if piece.endswith("low") else "Full"] = e["anchor"]
    for k, (ax, ay) in sorted(anchors.items()):
        body.append(f"{k}Anchor = Vector2({ax * SCALE}, {ay * SCALE})")
    head = f'[gd_resource type="Resource" script_class="WallFinishData" load_steps={len(ext) + len(subs) + 1} format=3]\n\n'
    head += "".join(f'[ext_resource type="{t}" path="{p}" id="{i}"]\n' for t, p, i in ext) + "\n"
    write(f"resources/interiors/walls_{style}.tres", head + "\n".join(subs) + "\n" + "\n".join(body) + "\n")

def deck_finish(iso, sheets):
    ext = [("Script", "res://src/Data/DeckFinishData.cs", "1_script"),
           ("Texture2D", f"res://{HARBOR_DIR}/Sheets/docks_2x.png", "2_sheet")]
    subs, body = [], ["[resource]", 'script = ExtResource("1_script")']
    for prop, name in DECK_PIECES.items():
        r, e = sheets["docks"]["sprites"][name], iso[name]
        assert (r["w"], r["h"]) == (e["size"][0] * SCALE, e["size"][1] * SCALE), name
        assert e["anchor"] == iso["dock_nesw"]["anchor"], name
        subs.append(f'[sub_resource type="AtlasTexture" id="AtlasTexture_{name}"]\natlas = ExtResource("2_sheet")\n'
                    f'region = Rect2({r["x"]}, {r["y"]}, {r["w"]}, {r["h"]})\n')
        body.append(f'{prop} = SubResource("AtlasTexture_{name}")')
    ax, ay = iso["dock_nesw"]["anchor"]
    body.append(f"Anchor = Vector2({ax * SCALE}, {ay * SCALE})")
    # The plank deck stands this high on its posts; the level draws it that much lower so the deck is at ground level.
    body.append(f"Lift = {float(iso['dock_nesw']['height'] * SCALE)}")
    head = f'[gd_resource type="Resource" script_class="DeckFinishData" load_steps={len(ext) + len(subs) + 1} format=3]\n\n'
    head += "".join(f'[ext_resource type="{t}" path="{p}" id="{i}"]\n' for t, p, i in ext) + "\n"
    write("resources/harbor/dock_deck.tres", head + "\n".join(subs) + "\n" + "\n".join(body) + "\n")

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--assets", default=os.path.expanduser("~/Developer/GODOT/assets"))
    args = ap.parse_args()
    total = 0
    with zipfile.ZipFile(os.path.join(args.assets, TILES_ZIP)) as z:
        pre = zip_prefix(z, "Gridwright Isometric Tiles")
        sheets = {}
        for n in z.namelist():
            m = re.match(re.escape(pre) + r"Sheets/(\w+)_2x\.(png|json)$", n)
            if m:
                total += copy_from_zip(z, pre, n[len(pre):], f"{TILES_DIR}/Sheets/{m.group(1)}_2x.{m.group(2)}")
                if m.group(2) == "json": sheets[m.group(1)] = json.loads(z.read(n))
        for f in ("isometric.json", "LICENSE.txt", "README.txt"):
            total += copy_from_zip(z, pre, f, f"{TILES_DIR}/{f}")
        iso = json.loads(z.read(pre + "isometric.json"))["sprites"]
    with zipfile.ZipFile(os.path.join(args.assets, CHARS_ZIP)) as z:
        pre = zip_prefix(z, "Gridwright Isometric Characters")
        for c in CHARACTERS:
            found = [n for n in z.namelist() if n.startswith(f"{pre}Sheets/2x/{c}/") and not n.endswith("/")]
            if not found: sys.exit(f"character {c} not in zip")
            for n in found:
                total += copy_from_zip(z, pre, n[len(pre):], f"{CHARS_DIR}/{c}/{os.path.basename(n)}")
        total += copy_from_zip(z, pre, "Effects/2x/shadow.png", f"{CHARS_DIR}/effects/shadow.png")
        for f in ("LICENSE.txt", "README.txt"):
            total += copy_from_zip(z, pre, f, f"{CHARS_DIR}/{f}")

    with zipfile.ZipFile(os.path.join(args.assets, INTERIORS_ZIP)) as z:
        pre = zip_prefix(z, "Gridwright Isometric Interiors")
        isheets = {}
        for cat in INTERIOR_SHEETS:
            for ext_ in ("png", "json"):
                total += copy_from_zip(z, pre, f"Sheets/{cat}_2x.{ext_}", f"{INTERIORS_DIR}/Sheets/{cat}_2x.{ext_}")
            isheets[cat] = json.loads(z.read(f"{pre}Sheets/{cat}_2x.json"))
        for f in ("isometric.json", "LICENSE.txt", "README.txt"):
            total += copy_from_zip(z, pre, f, f"{INTERIORS_DIR}/{f}")
        iiso = json.loads(z.read(pre + "isometric.json"))["sprites"]

    with zipfile.ZipFile(os.path.join(args.assets, HARBOR_ZIP)) as z:
        pre = zip_prefix(z, "Gridwright Isometric Harbor")
        hsheets = {}
        for cat in HARBOR_SHEETS:
            for ext_ in ("png", "json"):
                total += copy_from_zip(z, pre, f"Sheets/{cat}_2x.{ext_}", f"{HARBOR_DIR}/Sheets/{cat}_2x.{ext_}")
            hsheets[cat] = json.loads(z.read(f"{pre}Sheets/{cat}_2x.json"))
        for f in ("isometric.json", "LICENSE.txt", "README.txt"):
            total += copy_from_zip(z, pre, f, f"{HARBOR_DIR}/{f}")
        hiso = json.loads(z.read(pre + "isometric.json"))["sprites"]

    tileset(sheets, hsheets)
    rels = [prop_resource(g, s, t, iso, sheets, False) for g, (s, t) in PROPS.items()]
    rels += [prop_resource(g, s, t, iso, sheets, True) for g, (s, t) in OBJECTS.items()]
    hdir = (HARBOR_DIR, "resources/props/harbor")
    rels += [prop_resource(g, s, t, hiso, hsheets, False, *hdir) for g, (s, t) in HARBOR_PROPS.items()]
    rels += [prop_resource(g, s, t, hiso, hsheets, True, *hdir) for g, (s, t) in HARBOR_OBJECTS.items()]
    prop_set(rels, "resources/props/gridwright_props.tres")
    irels = [prop_resource(g, s, t, iiso, isheets, False, INTERIORS_DIR, "resources/props/interiors") for g, (s, t) in INTERIOR_PROPS.items()]
    irels += [prop_resource(g, s, t, iiso, isheets, True, INTERIORS_DIR, "resources/props/interiors") for g, (s, t) in INTERIOR_OBJECTS.items()]
    prop_set(irels, "resources/props/interior_props.tres")
    for style in WALL_STYLES: wall_finish(style, iiso, isheets)
    deck_finish(hiso, hsheets)
    print(f"Copied {total / 1024:.0f} KiB of Gridwright files; wrote the TileSet, {len(rels)} + {len(irels)} PropData, "
          f"the two prop sets, {len(WALL_STYLES)} wall finishes and the dock deck.")

if __name__ == "__main__":
    main()
