#!/usr/bin/env python3
"""Static sanity check for Godot text scenes/resources (no engine needed).

Checks, for every .tscn/.tres under game/ (addons excluded):
  - ext_resource paths exist on disk
  - ExtResource("id") / SubResource("id") references are declared
  - node parent paths exist, and NodePath("...") values on a node resolve to a node in the same scene
    (paths that leave the scene, e.g. into an instanced child scene's internals, are reported as INFO)
  - for nodes/resources/sub-resources with a C# script, every non-builtin property set in the file is an [Export]
    on that class (or its C# base classes in the project), and the C# class name matches the file name
  - every ItemData resource under resources/items/ is listed in resources/items/item_database.tres
    (saves store item ids and look them up there)
  - every AreaData resource: its map exists, each exit's marker is in the map, and each exit leads to an existing
    area/exit that leads back (two-way, both seamless or both swap); every marker digit in the map has an exit or is
    a travel stop
  - every TravelRouteData resource: id set and unique, both stop areas exist and differ, each stop marker is in its
    map and isn't also an exit there, a stop belongs to one route, travel time 1-10 s, cost >= 0
  - every QuestData resource: id set and unique, title set, at least one objective; each objective has a target and
    a count >= 1 (ReachArea exactly 1), KillCount targets an EnemyData Id, ReachArea an area id, CollectItem an item
    id; an Area filter only on KillCount/CollectItem and naming an existing area; AutoStart EnterArea needs an
    existing StartArea, and StartArea is only set with EnterArea; rewards name an item in item_database.tres with
    count >= 1; every quest is listed in a QuestBookData
    and the optional marker target (TargetArea / TargetObject / TargetMarker / TargetCell): the area exists, an object is an NPC
    or chest placed in an area (in TargetArea if set), a marker is 1-9 and in the map, a cell is inside the map, and only one
    of object / marker / cell is set
  - every ChapterData resource: id set and unique, title set, its quests are in the quest book and each quest is in
    at most one chapter (Requirements are reserved and not checked)
  - every DialogueData resource: id set and unique; node ids set and unique, each node has text and is reachable
    (an Entry node, or the target of a choice); choice targets exist; at least one Entry and the last Entry has no
    conditions; at most 9 choices, and a node's choices are all text or all "continue" (empty text); conditions and
    actions name existing quests and items (HasItem / GiveItem / TakeItem counts >= 1) and valid flag names
  - every NpcData resource: id set and unique, display name, a Sprite and a DialogueData; every NpcPlacementData (in an
    AreaData's Npcs): the NPC exists, the cell is plain floor in the area's map, no two NPCs share a cell, facing 0-7;
    TalkTo quest objectives name an existing NPC id
  - every ChestData resource: id set and unique, a loot table and/or fixed items (item ids in item_database.tres, counts
    >= 1), closed and open sprites; a RequiredItem if set must be in the item database (unused at runtime); every
    ChestPlacementData (in an AreaData's Chests): the chest exists, the cell is plain floor, no two chests or an NPC
    share a cell
  - sound and music: every AudioLibraryData cue (SfxData) has a unique id, at least one stream that exists, pitch > 0 with
    min <= max, no negative variance/cooldown/voices, max distance > 0, and the library defines every id in
    src/Core/Audio/CueIds.cs; every MusicData has an id (unique) and a stream; every AreaData Music is a MusicData, an
    area's FootstepCue and a route's DepartCue/ArriveCue name a cue in the library (or are empty); the library's
    DefaultCombatMusic and every area's CombatMusic are MusicData resources, the combat hold/enter times are sane; every file under
    game/audio/ sits in a folder that CREDITS.md names (as "game/audio/<folder>/")
  - enemies and loot: every EnemyData has Stats set to a StatsData resource and no leftover MaxHealth/MoveSpeed;
    resources/loot/loot_rules.tres exists if any LootTableData has RollRarity on; every RarityData/AffixData listed
    there has a unique id, min <= max affixes/values, weight >= 0, and at least one tier has no affixes (Common)
  - crafting: every RecipeData is listed in resources/crafting/recipe_library.tres (which must exist if any recipe does); a
    recipe has a unique Id, a DisplayName, at least one input (an item in item_database.tres, Count >= 1, no item twice), an
    Output in item_database.tres, OutputCount >= 1 and no spaces in StationId; recipes with a test_ id are named "... (test)"
  - hunger: resources/survival/hunger.tres exists, is a HungerData, and its numbers make sense (max > 0, minutes > 0,
    0 <= HungryBelow <= PeckishBelow <= 1, WellFedAtOrAbove >= PeckishBelow, starvation damage >= 0, interval > 0); the Player scene
    has a Hunger node using it; every ItemData has HungerRestore >= 0, and every Consumable heals and/or feeds
  - camp: resources/survival/camp.tres exists, is a CampData, and its numbers make sense (station id set with no spaces, radius > 0,
    RestHealFraction 0..1, hunger cost and cooldown >= 0, MaxCamps >= 1, a Prop that is a PropData); the Player scene has a Camp node
    (CampController) using it; and every ItemData PlacesStation names the camp's station id
  - game shell: project.godot's main scene is a scene that exists (scenes/menu/MainMenu.tscn) and the GameSettings and AudioDirector
    autoloads point at scripts that exist; scenes/levels/TestLevel.tscn exists (New game loads it); resources/credits/credits.tres is a
    CreditsData whose sections have headings and lines with text, whose links are http(s), and that has the required line "Art by Gridwright"
    linking https://gridwrightstudio.itch.io (the C# tests also keep it in step with CREDITS.md)
Usage: python3 tools/check_scenes.py   (from the repo root). Exit code 1 on errors.
"""
import os, re, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "game")
ROOT = os.path.normpath(ROOT)
errors, infos = [], []

def res_to_fs(p):
    return os.path.join(ROOT, p[len("res://"):]) if p.startswith("res://") else None

# --- C# exports -------------------------------------------------------------------------------------------
cs_classes = {}  # path -> (class, base, set(exports))
for dp, dn, fn in os.walk(os.path.join(ROOT, "src")):
    for f in fn:
        if not f.endswith(".cs"): continue
        full = os.path.join(dp, f)
        src = open(full, encoding="utf-8").read()
        m = re.search(r"public\s+partial\s+class\s+(\w+)\s*:\s*([\w.]+)", src)
        if not m: continue
        exports = set(re.findall(r"\[Export[^\]]*\]\s*public\s+[\w.<>?\[\], ]+?\s+(\w+)\s*\{", src))
        rel = "res://" + os.path.relpath(full, ROOT).replace(os.sep, "/")
        cs_classes[rel] = (m.group(1), m.group(2), exports)
        if m.group(1) != os.path.splitext(f)[0]:
            errors.append(f"{rel}: class {m.group(1)} does not match file name")
by_name = {v[0]: v for v in cs_classes.values()}

def exports_of(script_path):
    if script_path not in cs_classes: return None
    cls, base, ex = cs_classes[script_path]
    ex = set(ex)
    while base in by_name:
        _, base, more = by_name[base]
        ex |= more
    return ex

# --- scenes -----------------------------------------------------------------------------------------------
HEADER = re.compile(r'^\[(\w+)(.*)\]\s*$')
ATTR = re.compile(r'(\w+)=("(?:[^"\\]|\\.)*"|\S+)')

def parse(path):
    sections, cur = [], None
    for line in open(path, encoding="utf-8"):
        line = line.rstrip("\n")
        m = HEADER.match(line)
        if m and not line.startswith("[\""):
            cur = {"kind": m.group(1), "attrs": dict((k, v.strip('"')) for k, v in ATTR.findall(m.group(2))), "props": {}, "raw": line}
            sections.append(cur)
        elif cur is not None and "=" in line and not line.startswith((" ", "\t", "\"", ",", "]", "}")):
            k, v = line.split("=", 1)
            cur["props"][k.strip()] = v.strip()
    return sections

for dp, dn, fn in os.walk(ROOT):
    if "/addons" in dp.replace(os.sep, "/") or "/.godot" in dp.replace(os.sep, "/") or "/tests" in dp: continue
    for f in fn:
        if not f.endswith((".tscn", ".tres")): continue
        full = os.path.join(dp, f)
        rel = os.path.relpath(full, ROOT)
        secs = parse(full)
        ext = {s["attrs"]["id"]: s["attrs"] for s in secs if s["kind"] == "ext_resource"}
        sub = {s["attrs"]["id"] for s in secs if s["kind"] == "sub_resource"}
        for i, a in ext.items():
            fs = res_to_fs(a.get("path", ""))
            if not fs or not os.path.exists(fs): errors.append(f"{rel}: ext_resource {i} missing file {a.get('path')}")
        text = open(full, encoding="utf-8").read()
        for i in re.findall(r'ExtResource\("([^"]+)"\)', text):
            if i not in ext: errors.append(f"{rel}: ExtResource(\"{i}\") not declared")
        for i in re.findall(r'SubResource\("([^"]+)"\)', text):
            if i not in sub: errors.append(f"{rel}: SubResource(\"{i}\") not declared")

        # node tree
        nodes = {}
        for s in secs:
            if s["kind"] != "node": continue
            a = s["attrs"]
            parent = a.get("parent")
            path = "." if parent is None else (a["name"] if parent == "." else parent + "/" + a["name"])
            if parent not in (None, ".") and parent not in nodes:
                errors.append(f"{rel}: node {a['name']} has unknown parent {parent}")
            nodes[path] = s
        def resolve(base, np):
            parts = [] if base == "." else base.split("/")
            for seg in np.split("/"):
                if seg == "..":
                    if not parts: return None
                    parts.pop()
                elif seg not in (".", ""):
                    parts.append(seg)
            return "/".join(parts) if parts else "."
        for path, s in nodes.items():
            for k, v in s["props"].items():
                for np in re.findall(r'NodePath\("([^"]*)"\)', v):
                    target = resolve(path, np)
                    if target is None: errors.append(f"{rel}: {path}.{k} = NodePath({np}) leaves the scene root")
                    elif target not in nodes:
                        segs = target.split("/")
                        inst = any("instance" in nodes.get("/".join(segs[:i]), {"attrs": {}})["attrs"] for i in range(1, len(segs)))
                        (infos if inst else errors).append(
                            f"{rel}: {path}.{k} -> {np} " + ("is inside an instanced scene (not checked)" if inst else "does not resolve"))
            npaths = s["attrs"].get("node_paths")
            if npaths:
                for k in re.findall(r'"(\w+)"', s["raw"].split("node_paths=")[1].split(")")[0]):
                    if k not in s["props"]: errors.append(f"{rel}: {path} lists node_path {k} but doesn't set it")
        # script exports
        for s in secs:
            if s["kind"] not in ("node", "resource", "sub_resource"): continue
            scr = s["props"].get("script")
            if not scr: continue
            m = re.match(r'ExtResource\("([^"]+)"\)', scr)
            if not m or m.group(1) not in ext: continue
            spath = ext[m.group(1)]["path"]
            ex = exports_of(spath)
            if ex is None: errors.append(f"{rel}: script {spath} has no C# class"); continue
            for k in s["props"]:
                if k == "script" or k[0].islower() or "/" in k: continue  # builtin props are snake_case
                if k not in ex: errors.append(f"{rel}: property {k} is not an [Export] of {spath}")
            sc = s["attrs"].get("script_class")
            if sc and sc != cs_classes[spath][0]: errors.append(f"{rel}: script_class {sc} != {cs_classes[spath][0]}")

# --- item database --------------------------------------------------------------------------------------
items_dir = os.path.join(ROOT, "resources", "items")
db_path = os.path.join(items_dir, "item_database.tres")
if os.path.isdir(items_dir):
    db = open(db_path, encoding="utf-8").read() if os.path.exists(db_path) else ""
    if not db: errors.append("resources/items/item_database.tres is missing")
    for dp, dn, fn in os.walk(items_dir):
        for f in fn:
            full = os.path.join(dp, f)
            if not f.endswith(".tres") or full == db_path: continue
            if 'script_class="ItemData"' not in open(full, encoding="utf-8").read(): continue
            res = "res://" + os.path.relpath(full, ROOT).replace(os.sep, "/")
            if f'path="{res}"' not in db: errors.append(f"{res} is not listed in item_database.tres")

# --- world areas ----------------------------------------------------------------------------------------
areas = {}  # id -> (rel, map text or None, [(name, marker, target_area, target_exit, seamless, use)])
for dp, dn, fn in os.walk(os.path.join(ROOT, "resources")):
    for f in fn:
        if not f.endswith(".tres"): continue
        full = os.path.join(dp, f)
        text = open(full, encoding="utf-8").read()
        if 'script_class="AreaData"' not in text: continue
        rel = os.path.relpath(full, ROOT)
        aid = (re.search(r'^Id = "([^"]*)"', text, re.M) or [None, ""])[1]
        mp = (re.search(r'^MapPath = "([^"]*)"', text, re.M) or [None, ""])[1]
        mfs = res_to_fs(mp) if mp else None
        mtext = open(mfs, encoding="utf-8").read() if mfs and os.path.exists(mfs) else None
        if mtext is None: errors.append(f"{rel}: map '{mp}' not found")
        exits = re.findall(r'Name = "([^"]*)"\nMarker = "([^"]*)"\nTargetArea = "([^"]*)"\nTargetExit = "([^"]*)"\n(Seamless = true\n)?(?:Use = (\d+)\n)?', text)
        if aid in areas: errors.append(f"{rel}: duplicate area id '{aid}'")
        areas[aid] = (rel, mtext, exits)
routes = []  # (rel, id, [(area, marker), (area, marker)], time, cost)
for dp, dn, fn in os.walk(os.path.join(ROOT, "resources")):
    for f in fn:
        if not f.endswith(".tres"): continue
        full = os.path.join(dp, f)
        text = open(full, encoding="utf-8").read()
        if 'script_class="TravelRouteData"' not in text: continue
        rel = os.path.relpath(full, ROOT)
        val = lambda k, d="": (re.search(rf'^{k} = "?([^"\n]*)"?$', text, re.M) or [None, d])[1]
        routes.append((rel, val("Id"), [(val("FromArea"), val("FromMarker")), (val("ToArea"), val("ToMarker"))],
                       float(val("TravelTime", "2.5")), int(val("Cost", "0"))))
stops = {}  # (area, marker) -> route id
route_ids = set()
for rel, rid, ends, time, cost in routes:
    if not rid: errors.append(f"{rel}: route has no Id")
    elif rid in route_ids: errors.append(f"{rel}: duplicate route id '{rid}'")
    route_ids.add(rid)
    if ends[0][0] == ends[1][0]: errors.append(f"{rel}: both stops are in '{ends[0][0]}'")
    if not 1.0 <= time <= 10.0: errors.append(f"{rel}: TravelTime {time} is not 1-10 s")
    if cost < 0: errors.append(f"{rel}: Cost {cost} is negative")
    for area, marker in ends:
        if (area, marker) in stops and stops[(area, marker)] != rid:
            errors.append(f"{rel}: stop {area}/{marker} is also a stop of route '{stops[(area, marker)]}'")
        stops[(area, marker)] = rid
        if area not in areas: errors.append(f"{rel}: stop area '{area}' doesn't exist"); continue
        if not re.fullmatch(r"[1-9]", marker): errors.append(f"{rel}: stop marker '{marker}' is not 1-9"); continue
        arel, mtext, exits = areas[area]
        if mtext is not None and marker not in mtext: errors.append(f"{rel}: stop marker '{marker}' is not in {area}'s map")
        if any(e[1] == marker for e in exits): errors.append(f"{rel}: stop marker '{marker}' is also an exit of {area}")
if routes: infos.append(f"routes: {len(routes)}: {', '.join(sorted(r[1] for r in routes))}")

for aid, (rel, mtext, exits) in areas.items():
    used = {m for (a, m) in stops if a == aid}
    for name, marker, ta, te, seamless, use in exits:
        used.add(marker)
        if use not in ("", "0", "1"): errors.append(f"{rel}: exit {name} has unknown Use = {use}")
        if use == "1" and seamless: errors.append(f"{rel}: exit {name} is a door (Use = Interact) and seamless")
        if mtext is not None and marker not in mtext: errors.append(f"{rel}: exit {name} marker '{marker}' is not in the map")
        if ta not in areas: errors.append(f"{rel}: exit {name} leads to unknown area '{ta}'"); continue
        back = [e for e in areas[ta][2] if e[0] == te]
        if not back: errors.append(f"{rel}: exit {name} leads to unknown exit '{ta}/{te}'")
        elif (back[0][2], back[0][3]) != (aid, name): errors.append(f"{rel}: exit {name} -> {ta}/{te} is one-way")
        elif bool(back[0][4]) != bool(seamless): errors.append(f"{rel}: exit {name} is seamless on one side only")
    if mtext is not None:
        for d in sorted(set(re.findall(r"[1-9]", mtext)) - used): errors.append(f"{rel}: map marker '{d}' has no exit and is no travel stop")
if areas: infos.append(f"world: {len(areas)} area(s): {', '.join(sorted(areas))}")

# --- quests and chapters --------------------------------------------------------------------------------
def tres_files(kind):
    for dp, dn, fn in os.walk(os.path.join(ROOT, "resources")):
        for f in sorted(fn):
            if not f.endswith(".tres"): continue
            full = os.path.join(dp, f)
            text = open(full, encoding="utf-8").read()
            if f'script_class="{kind}"' in text:
                yield "res://" + os.path.relpath(full, ROOT).replace(os.sep, "/"), full, text

def res_id(text, path):
    m = re.search(r'^Id = "([^"]*)"', text, re.M)
    return m.group(1) if m and m.group(1) else os.path.splitext(os.path.basename(path))[0]

def unq(v):
    return v[1:-1] if v and len(v) >= 2 and v[0] == '"' and v[-1] == '"' else (v or "")

def array_refs(v, kind):
    v = v or ""
    m = re.search(r"\(\[(.*)\]\)\s*$", v)  # typed array: Array[ExtResource("type")]([...items...])
    return re.findall(kind + r'\("([^"]+)"\)', m.group(1) if m else v)

item_ids = {}  # res path -> id (listed in item_database.tres only)
db_text = open(db_path, encoding="utf-8").read() if os.path.exists(db_path) else ""
for res, full, text in tres_files("ItemData"):
    if f'path="{res}"' in db_text: item_ids[res] = res_id(text, full)
enemy_ids = {res_id(text, full) for res, full, text in tres_files("EnemyData")}
npc_ids = {(re.search(r'^Id = "([^"]*)"', text, re.M) or [None, ""])[1] for res, full, text in tres_files("NpcData")}
KINDS = {0: "KillCount", 1: "ReachArea", 2: "CollectItem", 3: "TalkTo"}

# NPCs and chests standing in each area (ids), for the objective marker targets.
def placed_ids(kind, prop, placements):
    out = {}  # area id -> set of ids
    ids_by_res = {res: res_id(text, full) for res, full, text in tres_files(kind)}
    for aid, (arel, _mt, _ex) in areas.items():
        secs = parse(os.path.join(ROOT, arel))
        ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
        subs = {x["attrs"]["id"]: x["props"] for x in secs if x["kind"] == "sub_resource"}
        main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
        for sid in array_refs(main.get(placements), "SubResource"):
            ref = array_refs(subs.get(sid, {}).get(prop), "ExtResource")
            if ref and ids_by_res.get(ext.get(ref[0])): out.setdefault(aid, set()).add(ids_by_res[ext.get(ref[0])])
    return out
placed_npcs = placed_ids("NpcData", "Npc", "Npcs")
placed_chests = placed_ids("ChestData", "Chest", "Chests")

def check_aim(w, o, kind, area, target):
    """Marker target of an objective (TargetArea / TargetObject / TargetMarker / TargetCell)."""
    tarea, tobj, tmark = unq(o.get("TargetArea")), unq(o.get("TargetObject")), unq(o.get("TargetMarker"))
    cm = re.match(r"Vector2i\((-?\d+), (-?\d+)\)", o.get("TargetCell", ""))
    cell = (int(cm.group(1)), int(cm.group(2))) if cm and (int(cm.group(1)) >= 0 or int(cm.group(2)) >= 0) else None
    if not (tarea or tobj or tmark or cell): return
    if cell and (cell[0] < 0 or cell[1] < 0): errors.append(f"{w}: TargetCell {cell} needs both X and Y >= 0")
    if tmark and not re.fullmatch(r"[1-9]", tmark): errors.append(f"{w}: TargetMarker '{tmark}' must be one digit 1-9")
    if (1 if tobj else 0) + (1 if tmark else 0) + (1 if cell else 0) > 1: errors.append(f"{w}: pick one of TargetObject, TargetMarker or TargetCell")
    if tarea and tarea not in areas: errors.append(f"{w}: TargetArea '{tarea}' doesn't exist"); return
    if tobj:
        where = [a for a in areas if tobj in placed_npcs.get(a, ()) or tobj in placed_chests.get(a, ())]
        if tarea: where = [a for a in where if a == tarea]
        if not where: errors.append(f"{w}: TargetObject '{tobj}' is no NPC or chest placed" + (f" in '{tarea}'" if tarea else " in any area"))
        return
    base = tarea or (target if kind == 1 else area)
    if not base or base not in areas:
        if tmark or cell: errors.append(f"{w}: TargetMarker/TargetCell need an area (set TargetArea)")
        return
    mtext = areas[base][1]
    if mtext is None: return
    if tmark and tmark not in mtext: errors.append(f"{w}: TargetMarker '{tmark}' is not in the map of '{base}'")
    if cell:
        rows = mtext.rstrip("\n").split("\n")
        if not (cell[1] < len(rows) and cell[0] < max((len(r) for r in rows), default=0)):
            errors.append(f"{w}: TargetCell {cell} is outside the map of '{base}'")

quests = {}  # res path -> id
quest_seen = {}
for res, full, text in tres_files("QuestData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    subs = {x["attrs"]["id"]: x["props"] for x in secs if x["kind"] == "sub_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    qid = unq(main.get("Id"))
    quests[res] = qid
    if not qid: errors.append(f"{rel}: quest has no Id"); continue
    if qid in quest_seen: errors.append(f"{rel}: duplicate quest id '{qid}' (also {quest_seen[qid]})")
    quest_seen[qid] = rel
    if not unq(main.get("Title")).strip(): errors.append(f"{rel}: quest {qid} has no Title")
    objs = array_refs(main.get("Objectives"), "SubResource")
    if not objs: errors.append(f"{rel}: quest {qid} has no objectives")
    for n, sid in enumerate(objs, 1):
        o = subs.get(sid, {})
        kind = int(o.get("Kind", "0")); count = int(o.get("Count", "1"))
        target, area = unq(o.get("Target")), unq(o.get("Area"))
        w = f"{rel}: objective {n} ({KINDS.get(kind, kind)})"
        if kind not in KINDS: errors.append(f"{w}: unknown Kind")
        if not target: errors.append(f"{w}: no Target"); continue
        if count < 1: errors.append(f"{w}: Count {count} must be >= 1")
        if kind == 1 and count != 1: errors.append(f"{w}: Count must be 1")
        if area and kind not in (0, 2): errors.append(f"{w}: Area only applies to KillCount/CollectItem")
        if area and area not in areas: errors.append(f"{w}: area '{area}' doesn't exist")
        if kind == 0 and target not in enemy_ids: errors.append(f"{w}: enemy type '{target}' doesn't exist (EnemyData Id)")
        if kind == 1 and target not in areas: errors.append(f"{w}: area '{target}' doesn't exist")
        if kind == 2 and target not in item_ids.values(): errors.append(f"{w}: item '{target}' is not in item_database.tres")
        if kind == 3 and target not in npc_ids: errors.append(f"{w}: NPC '{target}' doesn't exist (NpcData Id)")
        check_aim(w, o, kind, area, target)
    for n, sid in enumerate(array_refs(main.get("Rewards"), "SubResource"), 1):
        r = subs.get(sid, {})
        ref = array_refs(r.get("Item"), "ExtResource")
        if not ref: errors.append(f"{rel}: reward {n} has no Item")
        elif ext.get(ref[0]) not in item_ids: errors.append(f"{rel}: reward {n} item {ext.get(ref[0])} is not in item_database.tres")
        if int(r.get("Count", "1")) < 1: errors.append(f"{rel}: reward {n} Count must be >= 1")
    auto, start = int(main.get("AutoStart", "0")), unq(main.get("StartArea"))
    if auto == 2 and not start: errors.append(f"{rel}: AutoStart EnterArea needs a StartArea")
    elif auto == 2 and start not in areas: errors.append(f"{rel}: StartArea '{start}' doesn't exist")
    elif auto != 2 and start: errors.append(f"{rel}: StartArea is set but AutoStart isn't EnterArea (2)")
    if main.get("IsTestData") == "true": infos.append(f"quest {qid} is TEST DATA ({rel})")

def ext_list(full, key):
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    return main, [ext.get(i, "") for i in array_refs(main.get(key), "ExtResource")]

in_book = set()
books = list(tres_files("QuestBookData"))
for res, full, text in books:
    for q in ext_list(full, "Quests")[1]:
        if q not in quests: errors.append(f"{os.path.relpath(full, ROOT)}: {q} is not a QuestData")
        in_book.add(q)
for q, qid in quests.items():
    if q not in in_book: errors.append(f"{q} (quest {qid}) is not listed in a QuestBookData")
chapter_of, chapter_ids = {}, set()
for res, full, text in tres_files("ChapterData"):
    rel = os.path.relpath(full, ROOT)
    main, qs = ext_list(full, "Quests")
    cid = unq(main.get("Id"))
    if not cid: errors.append(f"{rel}: chapter has no Id")
    elif cid in chapter_ids: errors.append(f"{rel}: duplicate chapter id '{cid}'")
    chapter_ids.add(cid)
    if not unq(main.get("Title")).strip(): errors.append(f"{rel}: chapter has no Title")
    if not any(res in ext_list(b[1], "Chapters")[1] for b in books): errors.append(f"{rel}: chapter is not listed in a QuestBookData")
    for q in qs:
        if q not in in_book: errors.append(f"{rel}: quest {q} is not in the quest book")
        elif q in chapter_of: errors.append(f"{rel}: quest {q} is also in chapter '{chapter_of[q]}'")
        else: chapter_of[q] = cid
if quests: infos.append(f"quests: {len(quests)} in {len(books)} book(s), {len(chapter_ids)} chapter(s): {', '.join(sorted(quests.values()))}")

# --- dialogues, NPCs and where they stand ---------------------------------------------------------------
COND_KINDS = {0: "QuestNotStarted", 1: "QuestActive", 2: "QuestComplete", 3: "HasItem", 4: "FlagSet", 5: "FlagNotSet"}
ACT_KINDS = {0: "StartQuest", 1: "GiveItem", 2: "TakeItem", 3: "SetFlag", 4: "ClearFlag"}
FLAG = re.compile(r"[A-Za-z0-9_]+")
all_quest_ids = set(quest_seen)
all_item_ids = set(item_ids.values())

def check_effects(rel, where, subs, ids, is_cond):
    kinds = COND_KINDS if is_cond else ACT_KINDS
    what = "condition" if is_cond else "action"
    for sid in ids:
        c = subs.get(sid, {})
        k = int(c.get("Kind", "1" if is_cond else "3"))
        t, n = unq(c.get("Target")), int(c.get("Count", "1"))
        w = f"{rel}: {where}: {what} {kinds.get(k, k)}"
        if k not in kinds: errors.append(f"{w}: unknown Kind"); continue
        if not t: errors.append(f"{w}: no Target"); continue
        quest_kind = (k in (0, 1, 2)) if is_cond else (k == 0)
        item_kind = (k == 3) if is_cond else (k in (1, 2))
        flag_kind = (k in (4, 5)) if is_cond else (k in (3, 4))
        if quest_kind and t not in all_quest_ids: errors.append(f"{w}: quest '{t}' doesn't exist")
        if item_kind:
            if n < 1: errors.append(f"{w}: Count {n} must be >= 1")
            if t not in all_item_ids: errors.append(f"{w}: item '{t}' is not in item_database.tres")
        if flag_kind and not FLAG.fullmatch(t): errors.append(f"{w}: flag name '{t}' must be letters, digits and underscores")

dialogue_ids = {}  # res path -> id
dialogue_seen = {}
for res, full, text in tres_files("DialogueData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    subs = {x["attrs"]["id"]: x["props"] for x in secs if x["kind"] == "sub_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    did = unq(main.get("Id"))
    dialogue_ids[res] = did
    if not did: errors.append(f"{rel}: dialogue has no Id"); continue
    if did in dialogue_seen: errors.append(f"{rel}: duplicate dialogue id '{did}' (also {dialogue_seen[did]})")
    dialogue_seen[did] = rel
    if main.get("IsTestData") == "true": infos.append(f"dialogue {did} is TEST DATA ({rel})")
    nodes = {}
    order = []
    for sid in array_refs(main.get("Nodes"), "SubResource"):
        n = subs.get(sid, {})
        nid = unq(n.get("Id"))
        if not nid: errors.append(f"{rel}: a node has no Id"); continue
        if nid in nodes: errors.append(f"{rel}: duplicate node id '{nid}'")
        nodes[nid] = n
        order.append(nid)
    if not nodes: errors.append(f"{rel}: dialogue {did} has no nodes"); continue
    entries = [i for i in order if nodes[i].get("Entry") == "true"]
    if not entries: errors.append(f"{rel}: dialogue {did} has no Entry node")
    elif array_refs(nodes[entries[-1]].get("Conditions"), "SubResource"):
        errors.append(f"{rel}: the last Entry node '{entries[-1]}' has conditions, so the conversation might not start")
    reach, todo = set(entries), list(entries)
    while todo:
        for cid in array_refs(nodes[todo.pop()].get("Choices"), "SubResource"):
            nxt = unq(subs.get(cid, {}).get("Next"))
            if nxt in nodes and nxt not in reach: reach.add(nxt); todo.append(nxt)
    for nid in order:
        n, w = nodes[nid], f"node '{nid}'"
        if not unq(n.get("Text")).strip(): errors.append(f"{rel}: {w} has no Text")
        if nid not in reach: errors.append(f"{rel}: {w} is unreachable (not an Entry and no choice leads to it)")
        check_effects(rel, w, subs, array_refs(n.get("Conditions"), "SubResource"), True)
        check_effects(rel, w, subs, array_refs(n.get("Actions"), "SubResource"), False)
        choices = array_refs(n.get("Choices"), "SubResource")
        if len(choices) > 9: errors.append(f"{rel}: {w} has {len(choices)} choices (at most 9)")
        blank = [not unq(subs.get(c, {}).get("Text")).strip() for c in choices]
        if any(blank) and not all(blank): errors.append(f"{rel}: {w} mixes continue links (empty Text) and text choices")
        for i, cid in enumerate(choices, 1):
            c = subs.get(cid, {})
            nxt = unq(c.get("Next"))
            if nxt and nxt not in nodes: errors.append(f"{rel}: {w} choice {i} leads to unknown node '{nxt}'")
            check_effects(rel, f"{w} choice {i}", subs, array_refs(c.get("Conditions"), "SubResource"), True)
            check_effects(rel, f"{w} choice {i}", subs, array_refs(c.get("Actions"), "SubResource"), False)

npcs = {}  # res path -> id
npc_seen = {}
used_dialogues = set()
for res, full, text in tres_files("NpcData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    nid = unq(main.get("Id"))
    npcs[res] = nid
    if not nid: errors.append(f"{rel}: NPC has no Id"); continue
    if nid in npc_seen: errors.append(f"{rel}: duplicate NPC id '{nid}' (also {npc_seen[nid]})")
    npc_seen[nid] = rel
    if not unq(main.get("DisplayName")).strip(): errors.append(f"{rel}: NPC {nid} has no DisplayName")
    if not array_refs(main.get("Sprite"), "ExtResource"): errors.append(f"{rel}: NPC {nid} has no Sprite")
    d = array_refs(main.get("Dialogue"), "ExtResource")
    if not d: errors.append(f"{rel}: NPC {nid} has no Dialogue")
    elif ext.get(d[0]) not in dialogue_ids: errors.append(f"{rel}: NPC {nid} dialogue {ext.get(d[0])} is not a DialogueData")
    else: used_dialogues.add(ext[d[0]])
    if main.get("IsTestData") == "true": infos.append(f"npc {nid} is TEST DATA ({rel})")
for res, did in dialogue_ids.items():
    if res not in used_dialogues: infos.append(f"dialogue {did} ({res}) is not used by any NPC")

FLOORS = set(".,:;='+")
placed = 0
for res, full, text in tres_files("AreaData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    subs = {x["attrs"]["id"]: x["props"] for x in secs if x["kind"] == "sub_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    aid = unq(main.get("Id"))
    rows = (areas.get(aid, (None, None, None))[1] or "").replace("\r\n", "\n").split("\n")
    cells = set()
    for n, sid in enumerate(array_refs(main.get("Npcs"), "SubResource"), 1):
        p = subs.get(sid, {})
        ref = array_refs(p.get("Npc"), "ExtResource")
        x, y, f = int(p.get("CellX", "0")), int(p.get("CellY", "0")), int(p.get("Facing", "3"))
        w = f"{rel}: NPC placement {n}"
        if not ref or ext.get(ref[0]) not in npcs: errors.append(f"{w}: no NpcData"); continue
        w += f" ({npcs[ext[ref[0]]]} at {x},{y})"
        placed += 1
        if (x, y) in cells: errors.append(f"{w}: another NPC stands on the same cell")
        cells.add((x, y))
        if not 0 <= f <= 7: errors.append(f"{w}: Facing {f} must be 0-7")
        if not (0 <= y < len(rows) and 0 <= x < len(rows[y]) and rows[y][x] in FLOORS):
            errors.append(f"{w}: the cell is not plain floor in the map (a wall, prop, marker, spawn, water or void is there)")
if npcs: infos.append(f"npcs: {len(npcs)} ({', '.join(sorted(npcs.values()))}), {placed} placed; dialogues: {len(dialogue_ids)}")

# --- chests and where they stand -------------------------------------------------------------------------
chest_ids = {}  # res path -> id
chest_seen = {}
for res, full, text in tres_files("ChestData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    cid = unq(main.get("Id"))
    chest_ids[res] = cid
    if not cid: errors.append(f"{rel}: chest has no Id"); continue
    if cid in chest_seen: errors.append(f"{rel}: duplicate chest id '{cid}' (also {chest_seen[cid]})")
    chest_seen[cid] = rel
    items = array_refs(main.get("Items"), "ExtResource")
    loot = array_refs(main.get("Loot"), "ExtResource")
    if not items and not loot: errors.append(f"{rel}: chest {cid} has no loot (add Items or Loot)")
    for i, ref in enumerate(items, 1):
        path = ext.get(ref, "")
        if path not in item_ids: errors.append(f"{rel}: fixed item {i} {path} is not in item_database.tres")
    if loot:
        lpath = ext.get(loot[0], "")
        lfs = res_to_fs(lpath) if lpath.startswith("res://") else None
        if not lfs or not os.path.exists(lfs): errors.append(f"{rel}: loot table {lpath} is missing")
        elif 'script_class="LootTableData"' not in open(lfs, encoding="utf-8").read():
            errors.append(f"{rel}: Loot {lpath} is not a LootTableData")
    key = array_refs(main.get("RequiredItem"), "ExtResource")
    if key and ext.get(key[0]) not in item_ids: errors.append(f"{rel}: RequiredItem {ext.get(key[0])} is not in item_database.tres")
    if not array_refs(main.get("ClosedSprite"), "SubResource") and not array_refs(main.get("ClosedSprite"), "ExtResource"):
        errors.append(f"{rel}: chest {cid} has no ClosedSprite")
    if not array_refs(main.get("OpenSprite"), "SubResource") and not array_refs(main.get("OpenSprite"), "ExtResource"):
        errors.append(f"{rel}: chest {cid} has no OpenSprite")

chest_cells = {}  # area -> set of (x,y)
placed_chests = 0
for res, full, text in tres_files("AreaData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    subs = {x["attrs"]["id"]: x["props"] for x in secs if x["kind"] == "sub_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    aid = unq(main.get("Id"))
    rows = (areas.get(aid, (None, None, None))[1] or "").replace("\r\n", "\n").split("\n")
    npc_cells = set()
    for sid in array_refs(main.get("Npcs"), "SubResource"):
        p = subs.get(sid, {})
        npc_cells.add((int(p.get("CellX", "0")), int(p.get("CellY", "0"))))
    cells = set()
    for n, sid in enumerate(array_refs(main.get("Chests"), "SubResource"), 1):
        p = subs.get(sid, {})
        ref = array_refs(p.get("Chest"), "ExtResource")
        x, y = int(p.get("CellX", "0")), int(p.get("CellY", "0"))
        w = f"{rel}: chest placement {n}"
        if not ref or ext.get(ref[0]) not in chest_ids: errors.append(f"{w}: no ChestData"); continue
        w += f" ({chest_ids[ext[ref[0]]]} at {x},{y})"
        placed_chests += 1
        if (x, y) in cells: errors.append(f"{w}: another chest stands on the same cell")
        cells.add((x, y))
        if (x, y) in npc_cells: errors.append(f"{w}: an NPC stands on the same cell")
        if not (0 <= y < len(rows) and 0 <= x < len(rows[y]) and rows[y][x] in FLOORS):
            errors.append(f"{w}: the cell is not plain floor in the map (a wall, prop, marker, spawn, water or void is there)")
    chest_cells[aid] = cells
if chest_ids: infos.append(f"chests: {len(chest_ids)} ({', '.join(sorted(chest_ids.values()))}), {placed_chests} placed")

# --- sound and music --------------------------------------------------------------------------------------
def num(props, key, default):
    v = props.get(key)
    try: return float(v) if v is not None else default
    except ValueError: return default

cue_src = open(os.path.join(ROOT, "src", "Core", "Audio", "CueIds.cs"), encoding="utf-8").read() \
    if os.path.exists(os.path.join(ROOT, "src", "Core", "Audio", "CueIds.cs")) else ""
required_cues = set(re.findall(r'public const string \w+ = "([^"]+)";', cue_src))
library_cues = set()
for res, full, text in tres_files("AudioLibraryData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    subs = {x["attrs"]["id"]: x["props"] for x in secs if x["kind"] == "sub_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    for n, sid in enumerate(array_refs(main.get("Cues"), "SubResource"), 1):
        p = subs.get(sid, {})
        cid = unq(p.get("Id"))
        w = f"{rel}: cue {n} ({cid or 'no id'})"
        if not cid: errors.append(f"{w}: no Id"); continue
        if cid in library_cues: errors.append(f"{w}: duplicate cue id")
        library_cues.add(cid)
        streams = array_refs(p.get("Streams"), "ExtResource")
        if not streams: errors.append(f"{w}: no Streams")
        for ref in streams:
            fs = res_to_fs(ext.get(ref, ""))
            if not fs or not os.path.exists(fs): errors.append(f"{w}: stream {ext.get(ref)} is missing")
        lo, hi = num(p, "PitchMin", 1.0), num(p, "PitchMax", 1.0)
        if lo <= 0 or hi <= 0: errors.append(f"{w}: pitch must be above 0")
        if lo > hi: errors.append(f"{w}: PitchMin is above PitchMax")
        if num(p, "VolumeVarianceDb", 0.0) < 0: errors.append(f"{w}: negative volume variance")
        if num(p, "Cooldown", 0.0) < 0: errors.append(f"{w}: negative cooldown")
        if num(p, "MaxVoices", 4) < 0: errors.append(f"{w}: negative MaxVoices")
        if num(p, "MaxDistance", 900.0) <= 0: errors.append(f"{w}: MaxDistance must be above 0")
    for cid in sorted(required_cues - library_cues):
        errors.append(f"{rel}: missing cue '{cid}' (listed in src/Core/Audio/CueIds.cs)")
if required_cues and not library_cues: errors.append("no AudioLibraryData found, but src/Core/Audio/CueIds.cs lists cues")

music_ids, music_paths = {}, set()
# the library's combat settings (GD-19): collected here, checked once the MusicData paths are known below
combat_libs = []
for res, full, text in tres_files("AudioLibraryData"):
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    combat_libs.append((os.path.relpath(full, ROOT), ext, main))

for res, full, text in tres_files("MusicData"):
    rel = os.path.relpath(full, ROOT)
    main = next((x["props"] for x in parse(full) if x["kind"] == "resource"), {})
    mid = unq(main.get("Id"))
    music_paths.add(res)
    if not mid: errors.append(f"{rel}: music track has no Id"); continue
    if mid in music_ids: errors.append(f"{rel}: duplicate music id '{mid}' (also {music_ids[mid]})")
    music_ids[mid] = rel
    if not array_refs(main.get("Stream"), "ExtResource"): errors.append(f"{rel}: music track {mid} has no Stream")
    if num(main, "FadeSeconds", 2.0) < 0: errors.append(f"{rel}: music track {mid} has a negative fade")

for rel, ext, main in combat_libs:
    for ref in array_refs(main.get("DefaultCombatMusic"), "ExtResource"):
        if ext.get(ref) not in music_paths: errors.append(f"{rel}: DefaultCombatMusic {ext.get(ref)} is not a MusicData")
    hold, delay = num(main, "CombatHoldSeconds", 5.0), num(main, "CombatEnterDelay", 0.3)
    if not 0 <= hold <= 30: errors.append(f"{rel}: CombatHoldSeconds {hold} is outside 0-30")
    if not 0 <= delay <= 5: errors.append(f"{rel}: CombatEnterDelay {delay} is outside 0-5")
    if "DefaultCombatMusic" in main: infos.append(f"audio: combat music holds {hold:g} s after the last aggroed enemy")

def cue_ok(v): return v == "" or v in library_cues
for res, full, text in tres_files("AreaData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    for ref in array_refs(main.get("Music"), "ExtResource"):
        if ext.get(ref) not in music_paths: errors.append(f"{rel}: Music {ext.get(ref)} is not a MusicData")
    for ref in array_refs(main.get("CombatMusic"), "ExtResource"):
        if ext.get(ref) not in music_paths: errors.append(f"{rel}: CombatMusic {ext.get(ref)} is not a MusicData")
    if not cue_ok(unq(main.get("FootstepCue"))): errors.append(f"{rel}: FootstepCue '{unq(main.get('FootstepCue'))}' is not in the sound library")
for res, full, text in tres_files("TravelRouteData"):
    rel = os.path.relpath(full, ROOT)
    main = next((x["props"] for x in parse(full) if x["kind"] == "resource"), {})
    for key, default in (("DepartCue", "travel_depart"), ("ArriveCue", "travel_arrive")):
        v = unq(main[key]) if key in main else default
        if not cue_ok(v): errors.append(f"{rel}: {key} '{v}' is not in the sound library")

credits_path = os.path.join(ROOT, "..", "CREDITS.md")
credits = open(credits_path, encoding="utf-8").read() if os.path.exists(credits_path) else ""
audio_root = os.path.join(ROOT, "audio")
if os.path.isdir(audio_root):
    folders = set()
    for dp, dn, fn in os.walk(audio_root):
        if any(f.endswith((".ogg", ".mp3", ".wav")) for f in fn):
            folders.add(os.path.relpath(dp, ROOT).replace(os.sep, "/"))
    for folder in sorted(folders):
        if f"game/{folder}/" not in credits: errors.append(f"game/{folder}/ has audio but CREDITS.md does not list it (as `game/{folder}/`)")
if library_cues: infos.append(f"audio: {len(library_cues)} cue(s), {len(music_ids)} music track(s)")

# --- enemy stats, rarity and affixes ------------------------------------------------------------------------
stats_paths = {res for res, full, text in tres_files("StatsData")}
for res, full, text in tres_files("EnemyData"):
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    refs = re.findall(r'ExtResource\("([^"]+)"\)', main.get("Stats", ""))
    if not refs or ext.get(refs[0]) not in stats_paths: errors.append(f"{rel}: Stats must be a StatsData resource (health, damage, armour, move speed)")
    for old in ("MaxHealth", "MoveSpeed"):
        if old in main: errors.append(f"{rel}: {old} moved to the StatsData in Stats (remove it here)")
rules_path = os.path.join(ROOT, "resources", "loot", "loot_rules.tres")
if any(re.search(r"^RollRarity = true", text, re.M) for res, full, text in tres_files("LootTableData")) and not os.path.exists(rules_path):
    errors.append("resources/loot/loot_rules.tres is missing but a loot table has RollRarity on")
if os.path.exists(rules_path):
    secs = parse(rules_path)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    tiers, affix_ids, has_plain = set(), set(), False
    for key, kind in (("Rarities", "RarityData"), ("Affixes", "AffixData")):
        for ref in array_refs(main.get(key), "ExtResource"):
            fs = res_to_fs(ext.get(ref, ""))
            if not fs or not os.path.exists(fs): continue
            text = open(fs, encoding="utf-8").read()
            rel = os.path.relpath(fs, ROOT)
            if f'script_class="{kind}"' not in text: errors.append(f"resources/loot/loot_rules.tres: {key} entry {rel} is not a {kind}"); continue
            props = next((x["props"] for x in parse(fs) if x["kind"] == "resource"), {})
            rid = res_id(text, fs)
            seen = tiers if kind == "RarityData" else affix_ids
            if rid in seen: errors.append(f"{rel}: duplicate {kind} id '{rid}'")
            seen.add(rid)
            if num(props, "Weight", 1) < 0: errors.append(f"{rel}: Weight must be >= 0")
            if kind == "RarityData":
                lo, hi = num(props, "MinAffixes", 0), num(props, "MaxAffixes", 0)
                if lo > hi: errors.append(f"{rel}: MinAffixes > MaxAffixes")
                if hi == 0: has_plain = True
            else:
                if num(props, "MinValue", 1) > num(props, "MaxValue", 3): errors.append(f"{rel}: MinValue > MaxValue")
                if num(props, "Step", 1) < 0: errors.append(f"{rel}: Step must be >= 0")
    if tiers and not has_plain: errors.append("resources/loot/loot_rules.tres: no rarity tier with 0 affixes (plain items need a Common tier)")
    infos.append(f"loot: {len(tiers)} rarity tier(s), {len(affix_ids)} affix(es)")

# --- crafting recipes -------------------------------------------------------------------------------------
lib_path = os.path.join(ROOT, "resources", "crafting", "recipe_library.tres")
lib_text = open(lib_path, encoding="utf-8").read() if os.path.exists(lib_path) else None
recipe_files = list(tres_files("RecipeData"))
if recipe_files and lib_text is None: errors.append("resources/crafting/recipe_library.tres is missing but recipes exist")
recipe_ids = {}
for res, full, text in recipe_files:
    rel = os.path.relpath(full, ROOT)
    secs = parse(full)
    ext = {x["attrs"]["id"]: x["attrs"].get("path", "") for x in secs if x["kind"] == "ext_resource"}
    subs = {x["attrs"]["id"]: x["props"] for x in secs if x["kind"] == "sub_resource"}
    main = next((x["props"] for x in secs if x["kind"] == "resource"), {})
    rid = unq(main.get("Id")) or os.path.splitext(os.path.basename(full))[0]
    if rid in recipe_ids: errors.append(f"{rel}: duplicate recipe id '{rid}' (also {recipe_ids[rid]})")
    recipe_ids[rid] = rel
    if lib_text is not None and f'path="{res}"' not in lib_text: errors.append(f"{res} is not listed in recipe_library.tres")
    if not unq(main.get("DisplayName")).strip(): errors.append(f"{rel}: recipe {rid} has no DisplayName")
    if rid.startswith("test_") and not unq(main.get("DisplayName")).endswith("(test)"): errors.append(f"{rel}: test recipe {rid} must be named '... (test)'")
    if " " in unq(main.get("StationId")): errors.append(f"{rel}: StationId must not contain spaces")
    inputs = array_refs(main.get("Inputs"), "SubResource")
    if not inputs: errors.append(f"{rel}: recipe {rid} has no inputs")
    seen_items = set()
    for n, sid in enumerate(inputs, 1):
        i = subs.get(sid, {})
        ref = array_refs(i.get("Item"), "ExtResource")
        if not ref: errors.append(f"{rel}: input {n} has no Item"); continue
        path = ext.get(ref[0])
        if path not in item_ids: errors.append(f"{rel}: input {n} item {path} is not in item_database.tres")
        if path in seen_items: errors.append(f"{rel}: input item {path} is listed twice")
        seen_items.add(path)
        if int(i.get("Count", "1")) < 1: errors.append(f"{rel}: input {n} Count must be >= 1")
    out = array_refs(main.get("Output"), "ExtResource")
    if not out: errors.append(f"{rel}: recipe {rid} has no Output")
    elif ext.get(out[0]) not in item_ids: errors.append(f"{rel}: Output {ext.get(out[0])} is not in item_database.tres")
    if int(main.get("OutputCount", "1")) < 1: errors.append(f"{rel}: OutputCount must be >= 1")
if lib_text is not None:
    for m in re.finditer(r'\[ext_resource type="Resource" path="(res://[^"]+)"', lib_text):
        fs = res_to_fs(m.group(1))
        if fs and os.path.exists(fs) and 'script_class="RecipeData"' not in open(fs, encoding="utf-8").read():
            errors.append(f"resources/crafting/recipe_library.tres: {m.group(1)} is not a RecipeData")
    infos.append(f"crafting: {len(recipe_files)} recipe(s)")

# --- hunger -----------------------------------------------------------------------------------------------
hunger_path = os.path.join(ROOT, "resources", "survival", "hunger.tres")
player_scene = os.path.join(ROOT, "scenes", "player", "Player.tscn")
if not os.path.exists(hunger_path):
    errors.append("resources/survival/hunger.tres is missing")
else:
    htext = open(hunger_path, encoding="utf-8").read()
    if 'script_class="HungerData"' not in htext: errors.append("resources/survival/hunger.tres is not a HungerData")
    hmain = next((x["props"] for x in parse(hunger_path) if x["kind"] == "resource"), {})
    hmax, hmin = num(hmain, "MaxHunger", 100), num(hmain, "MinutesFullToEmpty", 10)
    peck, hung, well = num(hmain, "PeckishBelow", 0.6), num(hmain, "HungryBelow", 0.3), num(hmain, "WellFedAtOrAbove", 0.85)
    if hmax <= 0: errors.append("hunger.tres: MaxHunger must be > 0")
    if hmin <= 0: errors.append("hunger.tres: MinutesFullToEmpty must be > 0")
    if not (0 <= hung <= peck <= 1): errors.append("hunger.tres: need 0 <= HungryBelow <= PeckishBelow <= 1")
    if well < peck: errors.append("hunger.tres: WellFedAtOrAbove must be >= PeckishBelow")
    if num(hmain, "StarvationDamage", 2) < 0: errors.append("hunger.tres: StarvationDamage must be >= 0")
    if num(hmain, "StarvationInterval", 3) <= 0: errors.append("hunger.tres: StarvationInterval must be > 0")
    infos.append(f"hunger: max {hmax:g}, {hmin:g} min full to empty, starvation {num(hmain, 'StarvationDamage', 2):g} per {num(hmain, 'StarvationInterval', 3):g} s")
if os.path.exists(player_scene):
    ptext = open(player_scene, encoding="utf-8").read()
    if 'name="Hunger"' not in ptext or "HungerController.cs" not in ptext: errors.append("scenes/player/Player.tscn has no Hunger node (HungerController)")
    if "resources/survival/hunger.tres" not in ptext: errors.append("scenes/player/Player.tscn: the Hunger node does not use resources/survival/hunger.tres")
for res, full, text in tres_files("ItemData"):
    rel = os.path.relpath(full, ROOT)
    iprops = next((x["props"] for x in parse(full) if x["kind"] == "resource"), {})
    feed, heal = num(iprops, "HungerRestore", 0), num(iprops, "HealAmount", 0)
    if feed < 0: errors.append(f"{rel}: HungerRestore must be >= 0")
    if iprops.get("Category") == "1" and feed <= 0 and heal <= 0: errors.append(f"{rel}: a Consumable must have HealAmount and/or HungerRestore")

# --- camp -------------------------------------------------------------------------------------------------
camp_path = os.path.join(ROOT, "resources", "survival", "camp.tres")
camp_station = None
if not os.path.exists(camp_path):
    errors.append("resources/survival/camp.tres is missing")
else:
    ctext = open(camp_path, encoding="utf-8").read()
    if 'script_class="CampData"' not in ctext: errors.append("resources/survival/camp.tres is not a CampData")
    cext = {m.group(2): m.group(1) for m in re.finditer(r'\[ext_resource [^\]]*path="(res://[^"]+)" id="([^"]+)"\]', ctext)}
    cmain = next((x["props"] for x in parse(camp_path) if x["kind"] == "resource"), {})
    camp_station = unq(cmain.get("StationId", '"campfire"')).strip()
    if not camp_station or " " in camp_station: errors.append("camp.tres: StationId must be set and have no spaces")
    if num(cmain, "StationRadius", 96) <= 0: errors.append("camp.tres: StationRadius must be > 0")
    if not (0 <= num(cmain, "RestHealFraction", 1) <= 1): errors.append("camp.tres: RestHealFraction must be 0..1")
    if num(cmain, "RestHungerCost", 15) < 0: errors.append("camp.tres: RestHungerCost must be >= 0")
    if num(cmain, "RestCooldownSeconds", 30) < 0: errors.append("camp.tres: RestCooldownSeconds must be >= 0")
    if num(cmain, "MaxCamps", 1) < 1: errors.append("camp.tres: MaxCamps must be >= 1")
    pm = re.search(r'ExtResource\("([^"]+)"\)', cmain.get("Prop", ""))
    pfs = res_to_fs(cext.get(pm.group(1), "")) if pm else None
    if not pfs or not os.path.exists(pfs): errors.append("camp.tres: Prop must be a PropData resource")
    elif 'script_class="PropData"' not in open(pfs, encoding="utf-8").read(): errors.append("camp.tres: Prop is not a PropData")
    infos.append(f"camp: station '{camp_station}', radius {num(cmain, 'StationRadius', 96):g}, rest heals {num(cmain, 'RestHealFraction', 1):g} of max for {num(cmain, 'RestHungerCost', 15):g} hunger, cooldown {num(cmain, 'RestCooldownSeconds', 30):g} s, max {num(cmain, 'MaxCamps', 1):g} camp(s)")
if os.path.exists(player_scene):
    ptext = open(player_scene, encoding="utf-8").read()
    if 'name="Camp"' not in ptext or "CampController.cs" not in ptext: errors.append("scenes/player/Player.tscn has no Camp node (CampController)")
    if "resources/survival/camp.tres" not in ptext: errors.append("scenes/player/Player.tscn: the Camp node does not use resources/survival/camp.tres")
placers = 0
for res, full, text in tres_files("ItemData"):
    rel = os.path.relpath(full, ROOT)
    iprops = next((x["props"] for x in parse(full) if x["kind"] == "resource"), {})
    places = unq(iprops.get("PlacesStation", '""')).strip()
    if places:
        placers += 1
        if camp_station is not None and places != camp_station: errors.append(f"{rel}: PlacesStation '{places}' is not the camp's station id '{camp_station}' (the camp is the only placeable thing)")
cooked = 0
for res, full, text in tres_files("RecipeData"):
    rprops = next((x["props"] for x in parse(full) if x["kind"] == "resource"), {})
    if camp_station and unq(rprops.get("StationId", '""')).strip() == camp_station: cooked += 1
infos.append(f"camp: {placers} placeable item(s), {cooked} recipe(s) cooked at the camp")

# --- game shell -------------------------------------------------------------------------------------------
proj = open(os.path.join(ROOT, "project.godot"), encoding="utf-8").read()
ms = re.search(r'^run/main_scene="([^"]+)"', proj, re.M)
if not ms or not os.path.exists(res_to_fs(ms.group(1)) or ""): errors.append("project.godot: run/main_scene is missing or does not exist")
elif "MainMenu.tscn" not in ms.group(1): errors.append(f"project.godot: the main scene should be the main menu (scenes/menu/MainMenu.tscn), not {ms.group(1)}")
for name, path in re.findall(r'^(\w+)="\*(res://[^"]+)"', proj, re.M):
    if not os.path.exists(res_to_fs(path)): errors.append(f"project.godot: autoload {name} -> {path} does not exist")
    if name in ("GameSettings", "AudioDirector"): infos.append(f"autoload: {name}")
if not os.path.exists(os.path.join(ROOT, "scenes", "levels", "TestLevel.tscn")): errors.append("scenes/levels/TestLevel.tscn is missing (New game loads it)")
credits_path = os.path.join(ROOT, "resources", "credits", "credits.tres")
if not os.path.exists(credits_path): errors.append("resources/credits/credits.tres is missing")
else:
    csecs = parse(credits_path)
    if 'script_class="CreditsData"' not in open(credits_path, encoding="utf-8").read(): errors.append("credits.tres is not a CreditsData")
    lines = [(unq(x["props"].get("Text")), unq(x["props"].get("Url"))) for x in csecs if x["kind"] == "sub_resource" and "Text" in x["props"]]
    heads = [unq(x["props"].get("Heading")) for x in csecs if x["kind"] == "sub_resource" and "Heading" in x["props"]]
    if not heads or any(not h for h in heads): errors.append("credits.tres: every section needs a Heading")
    for t, u in lines:
        if not t: errors.append("credits.tres: a line has no Text")
        if u and not re.match(r"https?://", u): errors.append(f"credits.tres: link '{u}' is not http(s)")
    if ("Art by Gridwright", "https://gridwrightstudio.itch.io") not in lines:
        errors.append('credits.tres: the required line "Art by Gridwright" linking https://gridwrightstudio.itch.io is missing')
    infos.append(f"credits: {len(heads)} section(s), {len(lines)} line(s)")

for i in infos: print("INFO ", i)
for e in errors: print("ERROR", e)
print(f"check_scenes: {len(errors)} error(s), {len(infos)} info")
sys.exit(1 if errors else 0)
