#!/usr/bin/env python3
"""Extract PROS Unity map prefabs and audio/icon assets into PROS-Web."""

from __future__ import annotations

import glob
import json
import math
import os
import re
import shutil
import sys
from pathlib import Path
from typing import Any

OUT_ROOT = Path(__file__).resolve().parent.parent
PROS_ROOT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(os.environ.get("PROS_SRC", str(OUT_ROOT.parent / "PROS")))

UNITY_BLOCK_RE = re.compile(r"--- !u!(\d+) &(-?\d+)\n(.*?)(?=\n--- !u!|\Z)", re.S)


def parse_vec(text: str, key: str, default: tuple[float, float, float] = (0.0, 0.0, 0.0)) -> tuple[float, float, float]:
    m = re.search(rf"{re.escape(key)}:\s*\{{x:\s*([^,]+),\s*y:\s*([^,]+),\s*z:\s*([^,\}}]+)", text)
    if not m:
        return default
    return (float(m.group(1)), float(m.group(2)), float(m.group(3)))


def parse_vec2(text: str, key: str, default: tuple[float, float] = (1.0, 1.0)) -> tuple[float, float]:
    m = re.search(rf"{re.escape(key)}:\s*\{{x:\s*([^,]+),\s*y:\s*([^,\}}]+)", text)
    if not m:
        return default
    return (float(m.group(1)), float(m.group(2)))


def parse_quat(text: str, key: str) -> tuple[float, float, float, float]:
    m = re.search(
        rf"{re.escape(key)}:\s*\{{x:\s*([^,]+),\s*y:\s*([^,]+),\s*z:\s*([^,]+),\s*w:\s*([^,\}}]+)",
        text,
    )
    if not m:
        return (0.0, 0.0, 0.0, 1.0)
    return (float(m.group(1)), float(m.group(2)), float(m.group(3)), float(m.group(4)))


def quat_to_z_angle_rad(x: float, y: float, z: float, w: float) -> float:
    siny_cosp = 2.0 * (w * z + x * y)
    cosy_cosp = 1.0 - 2.0 * (y * y + z * z)
    return math.atan2(siny_cosp, cosy_cosp)


def parse_color(text: str, default: tuple[float, float, float, float] = (1.0, 1.0, 1.0, 1.0)) -> tuple[float, float, float, float]:
    m = re.search(
        r"m_Color:\s*\{r:\s*([^,]+),\s*g:\s*([^,]+),\s*b:\s*([^,]+),\s*a:\s*([^,\}]+)",
        text,
    )
    if not m:
        return default
    return (float(m.group(1)), float(m.group(2)), float(m.group(3)), float(m.group(4)))


def parse_float(text: str, key: str, default: float = 0.0) -> float:
    m = re.search(rf"(?m)^\s*{re.escape(key)}:\s*([^\s]+)", text)
    return float(m.group(1)) if m else default


def parse_int(text: str, key: str, default: int = 0) -> int:
    m = re.search(rf"(?m)^\s*{re.escape(key)}:\s*(-?\d+)", text)
    return int(m.group(1)) if m else default


def rgba_to_hex(r: float, g: float, b: float) -> str:
    ri = max(0, min(255, int(round(r * 255))))
    gi = max(0, min(255, int(round(g * 255))))
    bi = max(0, min(255, int(round(b * 255))))
    return f"#{ri:02x}{gi:02x}{bi:02x}"


def load_env_prefabs() -> dict[str, dict[str, Any]]:
    env_dir = PROS_ROOT / "Assets" / "02.Prefabs" / "Environment"
    prefabs: dict[str, dict[str, Any]] = {}

    for meta_path in sorted(env_dir.rglob("*.prefab.meta")):
        meta_txt = meta_path.read_text(encoding="utf-8", errors="replace")
        m_guid = re.search(r"guid:\s*([a-f0-9]+)", meta_txt)
        if not m_guid:
            continue
        guid = m_guid.group(1)
        prefab_path = Path(str(meta_path)[:-5])
        if not prefab_path.exists():
            continue

        txt = prefab_path.read_text(encoding="utf-8", errors="replace")
        name = prefab_path.stem

        # Identify root Transform (m_Father == 0)
        root_scale = (1.0, 1.0, 1.0)
        box_size = (1.0, 1.0)
        circle_radius = 0.5
        color = (1.0, 1.0, 1.0, 1.0)
        distance = 0.0
        speed = 0.0
        move_axis = -1
        rotate_speed = 0.0
        has_box = False
        has_circle = False

        for m in UNITY_BLOCK_RE.finditer(txt):
            cid, _, body = m.group(1), m.group(2), m.group(3)
            if cid == "4" and "m_Father: {fileID: 0}" in body:
                root_scale = parse_vec(body, "m_LocalScale", (1.0, 1.0, 1.0))
            elif cid == "61":
                has_box = True
                box_size = parse_vec2(body, "m_Size", (1.0, 1.0))
            elif cid == "58":
                has_circle = True
                circle_radius = parse_float(body, "m_Radius", 0.5)
            elif cid == "212" and color == (1.0, 1.0, 1.0, 1.0):
                color = parse_color(body)
            elif cid == "114":
                if "_distance:" in body:
                    distance = parse_float(body, "_distance", 0.0)
                if "_speed:" in body:
                    speed = parse_float(body, "_speed", 0.0)
                if "_moveAxis:" in body:
                    move_axis = parse_int(body, "_moveAxis", 0)
                if "_rotateSpeed:" in body:
                    rotate_speed = parse_float(body, "_rotateSpeed", 0.0)

        kind = "normal"
        if "Obstacle" in name:
            kind = "obstacle"
        elif "Passable Wall" in name:
            kind = "passable_wall"
        elif "Normal Wall" in name:
            kind = "wall"
        elif "Circle Movement" in name:
            kind = "moving_circle"
        elif "Circle Normal" in name:
            kind = "circle"
        elif "Movement Platform" in name:
            kind = "moving_box"
        elif "JointBridge" in name:
            kind = "bridge"

        prefabs[guid] = {
            "name": name,
            "kind": kind,
            "scale": [root_scale[0], root_scale[1]],
            "boxSize": [box_size[0], box_size[1]],
            "circleRadius": circle_radius,
            "hasBox": has_box,
            "hasCircle": has_circle,
            "color": color,
            "distance": distance,
            "speed": speed,
            "moveAxis": move_axis,
            "rotateSpeed": rotate_speed,
        }

    return prefabs


def parse_modifications(body: str) -> dict[str, str]:
    mods: dict[str, str] = {}
    # Match each modification block (- target: ... propertyPath: ... value: ...)
    lines = body.splitlines()
    cur_prop: str | None = None
    for line in lines:
        m_prop = re.match(r"^\s*propertyPath:\s*(.+?)\s*$", line)
        if m_prop:
            cur_prop = m_prop.group(1)
            continue
        m_val = re.match(r"^\s*value:\s*(.*?)\s*$", line)
        if m_val and cur_prop is not None:
            mods[cur_prop] = m_val.group(1)
            cur_prop = None
    return mods


def extract_map(map_id: int, prefab_path: Path, env_prefabs: dict[str, dict[str, Any]]) -> dict[str, Any]:
    txt = prefab_path.read_text(encoding="utf-8", errors="replace")

    game_objects: dict[str, dict[str, Any]] = {}
    transforms: dict[str, dict[str, Any]] = {}
    prefab_instances: list[dict[str, Any]] = []

    for m in UNITY_BLOCK_RE.finditer(txt):
        cid, fid, body = m.group(1), m.group(2), m.group(3)
        if cid == "1":
            nm = re.search(r"m_Name:\s*(.*)", body)
            active = parse_int(body, "m_IsActive", 1)
            game_objects[fid] = {
                "name": nm.group(1).strip() if nm else "",
                "active": active == 1,
            }
        elif cid == "4":
            go_m = re.search(r"m_GameObject:\s*\{fileID:\s*(-?\d+)\}", body)
            fat_m = re.search(r"m_Father:\s*\{fileID:\s*(-?\d+)\}", body)
            pos = parse_vec(body, "m_LocalPosition", (0.0, 0.0, 0.0))
            scl = parse_vec(body, "m_LocalScale", (1.0, 1.0, 1.0))
            rot = parse_quat(body, "m_LocalRotation")
            transforms[fid] = {
                "goId": go_m.group(1) if go_m else "0",
                "father": fat_m.group(1) if fat_m else "0",
                "pos": pos,
                "scale": scl,
                "rot": rot,
            }
        elif cid == "1001":
            src_m = re.search(r"m_SourcePrefab:.*guid:\s*([a-f0-9]+)", body)
            parent_m = re.search(r"m_TransformParent:\s*\{fileID:\s*(-?\d+)\}", body)
            mods = parse_modifications(body)
            prefab_instances.append(
                {
                    "fid": fid,
                    "guid": src_m.group(1) if src_m else "",
                    "parent": parent_m.group(1) if parent_m else "0",
                    "mods": mods,
                }
            )

    def resolve_world_offset(tr_id: str) -> tuple[float, float]:
        wx, wy = 0.0, 0.0
        cur = tr_id
        visited: set[str] = set()
        while cur != "0" and cur in transforms and cur not in visited:
            visited.add(cur)
            t = transforms[cur]
            wx += t["pos"][0]
            wy += t["pos"][1]
            cur = t["father"]
        return (wx, wy)

    # Identify Points container(s)
    points_tr_ids: set[str] = set()
    for tr_id, tr in transforms.items():
        go = game_objects.get(tr["goId"])
        if go and go["name"] == "Points":
            points_tr_ids.add(tr_id)

    spawn_points: list[dict[str, float]] = []
    for tr_id, tr in transforms.items():
        if tr["father"] in points_tr_ids:
            go = game_objects.get(tr["goId"])
            if go and not go["active"]:
                continue
            px, py = resolve_world_offset(tr_id)
            spawn_points.append({"x": round(px, 3), "y": round(py, 3)})

    platforms: list[dict[str, Any]] = []
    plat_id = 0

    for pi in prefab_instances:
        guid = pi["guid"]
        base = env_prefabs.get(guid)
        if not base:
            continue
        mods = pi["mods"]
        if mods.get("m_IsActive", "1") == "0":
            continue

        px_off, py_off = resolve_world_offset(pi["parent"])
        lx = float(mods.get("m_LocalPosition.x", "0"))
        ly = float(mods.get("m_LocalPosition.y", "0"))
        sx = float(mods.get("m_LocalScale.x", str(base["scale"][0])))
        sy = float(mods.get("m_LocalScale.y", str(base["scale"][1])))

        rx = float(mods.get("m_LocalRotation.x", "0"))
        ry = float(mods.get("m_LocalRotation.y", "0"))
        rz = float(mods.get("m_LocalRotation.z", "0"))
        rw = float(mods.get("m_LocalRotation.w", "1"))
        angle_rad = quat_to_z_angle_rad(rx, ry, rz, rw)

        cr = float(mods.get("m_Color.r", str(base["color"][0])))
        cg = float(mods.get("m_Color.g", str(base["color"][1])))
        cb = float(mods.get("m_Color.b", str(base["color"][2])))
        ca = float(mods.get("m_Color.a", str(base["color"][3])))

        distance = float(mods.get("_distance", str(base["distance"])))
        speed = float(mods.get("_speed", str(base["speed"])))
        move_axis_int = int(float(mods.get("_moveAxis", str(base["moveAxis"]))))
        rotate_speed = float(mods.get("_rotateSpeed", str(base["rotateSpeed"])))

        kind = base["kind"]
        world_x = px_off + lx
        world_y = py_off + ly

        if kind in ("circle", "moving_circle", "obstacle"):
            radius = base["circleRadius"] * abs(sx)
            width = radius * 2.0
            height = radius * 2.0
        else:
            radius = 0.0
            width = base["boxSize"][0] * abs(sx)
            height = base["boxSize"][1] * abs(sy)

        move_axis = "none"
        if kind in ("moving_box", "moving_circle"):
            move_axis = "x" if move_axis_int == 0 else "y"

        # Normalize rotation near 0/90/-90 for crispness
        if abs(angle_rad) < 1e-4:
            angle_rad = 0.0

        # Ensure minimum sensible alpha if invisible platform had alpha=1 or was decorative
        alpha = max(0.35, min(1.0, ca)) if kind != "passable_wall" else max(0.45, min(0.85, ca))

        platforms.append(
            {
                "id": plat_id,
                "kind": kind,
                "x": round(world_x, 3),
                "y": round(world_y, 3),
                "width": round(width, 3),
                "height": round(height, 3),
                "radius": round(radius, 3),
                "rotation": round(angle_rad, 5),
                "color": rgba_to_hex(cr, cg, cb),
                "alpha": round(alpha, 3),
                "moveAxis": move_axis,
                "moveDistance": round(abs(distance), 3),
                "moveSpeed": round(abs(speed) * 2.4 if kind in ("moving_box", "moving_circle") else 0.0, 3),
                "moveSign": -1 if speed < 0 else 1,
                "rotateSpeed": round(math.radians(rotate_speed), 4) if kind == "obstacle" else 0.0,
            }
        )
        plat_id += 1

    # Fallback/supplement spawn points so every map always has >= 4 valid spawn positions
    solid_plats = [
        p
        for p in platforms
        if p["kind"] in ("normal", "circle", "moving_box", "moving_circle", "bridge")
        and p["width"] >= 2.0
    ]
    solid_plats.sort(key=lambda p: p["width"], reverse=True)
    if len(spawn_points) < 4 and solid_plats:
        added = 0
        for p in solid_plats:
            if len(spawn_points) >= 4:
                break
            half_y = p["radius"] if p["radius"] > 0 else p["height"] * 0.5
            cand = {"x": round(p["x"], 3), "y": round(p["y"] + half_y + 2.2, 3)}
            if not any(abs(s["x"] - cand["x"]) < 1.5 and abs(s["y"] - cand["y"]) < 1.5 for s in spawn_points):
                spawn_points.append(cand)
                added += 1
        # If still < 4 (e.g., single giant platform), spread across top of widest platform
        idx = 0
        while len(spawn_points) < 4:
            p = solid_plats[0]
            half_y = p["radius"] if p["radius"] > 0 else p["height"] * 0.5
            offset = ((idx % 4) - 1.5) * max(2.5, p["width"] * 0.2)
            spawn_points.append({"x": round(p["x"] + offset, 3), "y": round(p["y"] + half_y + 2.2, 3)})
            idx += 1
            added += 1
        print(f"  [Map{map_id}] Synthesized {added} extra spawn points (total={len(spawn_points)})")

    # Compute arena bounds from rotated platform AABBs + spawn points
    xs: list[float] = []
    ys: list[float] = []
    for p in platforms:
        hw = p["width"] * 0.5
        hh = p["height"] * 0.5
        c = abs(math.cos(p["rotation"]))
        s = abs(math.sin(p["rotation"]))
        ext_x = hw * c + hh * s
        ext_y = hw * s + hh * c
        xs.extend([p["x"] - ext_x, p["x"] + ext_x])
        ys.extend([p["y"] - ext_y, p["y"] + ext_y])
    for sp in spawn_points:
        xs.append(sp["x"])
        ys.append(sp["y"])

    min_x = math.floor(min(xs) - 3.0) if xs else -26
    max_x = math.ceil(max(xs) + 3.0) if xs else 26
    min_y = math.floor(min(ys) - 3.0) if ys else -15
    max_y = math.ceil(max(ys) + 3.0) if ys else 15

    bounds_min_x = max(-36.0, min(-26.0, float(min_x)))
    bounds_max_x = min(36.0, max(26.0, float(max_x)))
    bounds_min_y = max(-24.0, min(-15.0, float(min_y)))
    bounds_max_y = min(24.0, max(15.0, float(max_y)))
    death_distance = round(max(44.0, math.hypot(bounds_max_x, bounds_max_y) + 10.0), 1)

    return {
        "id": map_id,
        "name": f"Map{map_id}",
        "bounds": {
            "minX": bounds_min_x,
            "maxX": bounds_max_x,
            "minY": bounds_min_y,
            "maxY": bounds_max_y,
        },
        "deathDistance": death_distance,
        "spawnPoints": spawn_points,
        "platforms": platforms,
    }


def copy_assets() -> None:
    assets_dst = OUT_ROOT / "client" / "public" / "assets"
    icons_dst = assets_dst / "icons"
    sounds_dst = assets_dst / "sounds"
    music_dst = assets_dst / "music"
    icons_dst.mkdir(parents=True, exist_ok=True)
    sounds_dst.mkdir(parents=True, exist_ok=True)
    music_dst.mkdir(parents=True, exist_ok=True)

    icon_copies = {
        PROS_ROOT / "Assets/04.Assets/Item/Dashing.png": icons_dst / "Dashing.png",
        PROS_ROOT / "Assets/04.Assets/Item/DoubleItem.png": icons_dst / "DoubleItem.png",
        PROS_ROOT / "Assets/04.Assets/Item/HeavyItem.png": icons_dst / "HeavyItem.png",
        PROS_ROOT / "Assets/04.Assets/Item/InvincibleItem.png": icons_dst / "InvincibleItem.png",
        PROS_ROOT / "Assets/04.Assets/Item/RangeUpItem.png": icons_dst / "RangeUpItem.png",
        PROS_ROOT / "Assets/10.Textures/ObstacleEdge.png": icons_dst / "ObstacleEdge.png",
    }
    for src, dst in icon_copies.items():
        if not src.exists():
            raise FileNotFoundError(f"Missing icon asset: {src}")
        shutil.copy2(src, dst)

    sfx_names = [
        "jump.wav",
        "die.wav",
        "victory.wav",
        "lose.wav",
        "click.wav",
        "select.wav",
        "cancel.wav",
        "join.wav",
        "match.wav",
        "success.wav",
        "wind.wav",
        "error.wav",
        "tick.wav",
    ]
    for name in sfx_names:
        src = PROS_ROOT / "Assets/13.Sounds/Effect" / name
        if not src.exists():
            raise FileNotFoundError(f"Missing sound asset: {src}")
        shutil.copy2(src, sounds_dst / name)

    music_copies = {
        PROS_ROOT / "Assets/HyperCasual Music Pack (Demo)/Hypercasual Music Pack 2/1. Day Out.wav": music_dst / "bgm_lobby.wav",
        PROS_ROOT / "Assets/HyperCasual Music Pack (Demo)/Hypercasual Music Pack 1/Party On!! Var_1.wav": music_dst / "bgm_game.wav",
    }
    for src, dst in music_copies.items():
        if not src.exists():
            raise FileNotFoundError(f"Missing music asset: {src}")
        shutil.copy2(src, dst)

    print(f"Copied {len(icon_copies)} icons, {len(sfx_names)} SFX files, and {len(music_copies)} BGM tracks.")


def main() -> None:
    env_prefabs = load_env_prefabs()
    print(f"Loaded {len(env_prefabs)} environment prefab templates.")

    maps: list[dict[str, Any]] = []
    for map_id in range(1, 16):
        prefab_path = PROS_ROOT / "Assets/02.Prefabs/Map" / f"Map{map_id}.prefab"
        if not prefab_path.exists():
            raise FileNotFoundError(f"Missing map prefab: {prefab_path}")
        map_data = extract_map(map_id, prefab_path, env_prefabs)
        assert len(map_data["platforms"]) >= 1, f"Map{map_id} has no platforms"
        assert len(map_data["spawnPoints"]) >= 4, f"Map{map_id} has fewer than 4 spawn points"
        maps.append(map_data)

    maps_out = OUT_ROOT / "data" / "maps" / "maps.json"
    maps_out.parent.mkdir(parents=True, exist_ok=True)
    maps_out.write_text(json.dumps({"maps": maps}, indent=2) + "\n", encoding="utf-8")

    print("\n=== EXTRACTED MAP SUMMARY ===")
    print(f"{'Map':<8} {'Plats':>5} {'Moving':>6} {'Obst':>5} {'Walls':>5} {'Spawns':>6} {'Bounds X':>16} {'Bounds Y':>16}")
    for m in maps:
        plats = m["platforms"]
        moving = sum(1 for p in plats if p["kind"] in ("moving_box", "moving_circle"))
        obst = sum(1 for p in plats if p["kind"] == "obstacle")
        walls = sum(1 for p in plats if p["kind"] in ("wall", "passable_wall"))
        b = m["bounds"]
        bx = f"[{b['minX']:.0f}, {b['maxX']:.0f}]"
        by = f"[{b['minY']:.0f}, {b['maxY']:.0f}]"
        print(f"{m['name']:<8} {len(plats):>5} {moving:>6} {obst:>5} {walls:>5} {len(m['spawnPoints']):>6} {bx:>16} {by:>16}")

    copy_assets()
    print(f"\nWrote {maps_out} ({len(maps)} maps).")


if __name__ == "__main__":
    main()
