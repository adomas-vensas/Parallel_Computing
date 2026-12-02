"""Export the selected Classroom meshes and camera for the C# CPU demo."""
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ARCHITECTURE = (
    "wall", "sol", "woodwindow", "ceiling", "beams", "doorframe", "blackboard",
    "boardframe", "woodbase", "lettersplank", "worldmap", "corkboard", "text",
    "alphabet", "drawing", "hallwindow",
)
FURNITURE = ("chair", "desk", "teacherdesk", "leatherchair", "ceilinglamp", "wallclock", "radiateur")


def color_for(name, parent, material):
    name, parent, material = (part.lower() for part in (name, parent, material))
    if name.startswith("blackboard") and "lamp" not in name:
        return (43, 82, 72)
    if name.startswith(("text", "alphabet")):
        return (215, 187, 120)
    if name.startswith(("drawing", "worldmap")):
        return (189, 199, 157)
    if name.startswith(("corkboard", "woodbase", "doorframe", "boardframe", "lettersplank")):
        return (117, 66, 34)
    if name.startswith("sol"):
        return (150, 100, 57)
    if name.startswith("wall") and not parent:
        return (156, 169, 153)
    if name.startswith(("ceiling", "beams")) and not parent:
        return (150, 167, 162)
    if name.startswith(("woodwindow", "hallwindow")):
        return (181, 184, 159)
    if any(word in material for word in ("metal", "steel", "chrome", "iron")):
        return (57, 78, 82)
    if any(word in material for word in ("wood", "walnut", "leather")):
        return (151, 92, 48)
    if parent.startswith(("chair", "leatherchair", "desk", "teacherdesk")):
        return (61, 78, 78) if name.startswith(("line", "cylinder")) else (146, 90, 43)
    return (143, 148, 135)


def export(destination):
    scene = bpy.data.scenes.get("_mainScene") or bpy.context.scene
    bpy.context.window.scene = scene
    depsgraph = bpy.context.evaluated_depsgraph_get()
    destination.mkdir(parents=True, exist_ok=True)
    colors = {}
    vertex_offset = 1
    triangle_count = 0

    with (destination / "classroom.obj").open("w", encoding="utf-8", newline="\n") as output:
        output.write("# Simplified Classroom geometry by Christophe Seux (CC0)\nmtllib classroom.mtl\n")
        for instance in depsgraph.object_instances:
            obj = instance.object
            if obj.type != "MESH" or obj.hide_render:
                continue
            name = obj.name.lower()
            parent = instance.parent.name.lower() if instance.is_instance and instance.parent else ""
            if parent:
                if not parent.startswith(FURNITURE) or name.startswith("sphere"):
                    continue
            elif not name.startswith(ARCHITECTURE):
                continue

            matrix = instance.matrix_world.copy()
            mesh = obj.original.data
            if not mesh.polygons or len(mesh.polygons) > 4000:
                continue
            mesh.calc_loop_triangles()
            if not mesh.loop_triangles:
                continue

            output.write(f"o {obj.name.replace(' ', '_')}\n")
            for vertex in mesh.vertices:
                x, y, z = matrix @ vertex.co
                output.write(f"v {x:.6f} {y:.6f} {z:.6f}\n")

            current_color = None
            for triangle in mesh.loop_triangles:
                i = triangle.material_index
                material = mesh.materials[i] if i < len(mesh.materials) else None
                color = color_for(obj.name, parent, material.name if material else "")
                if color != current_color:
                    key = f"rgb_{color[0]}_{color[1]}_{color[2]}"
                    colors[key] = color
                    output.write(f"usemtl {key}\n")
                    current_color = color
                a, b, c = (index + vertex_offset for index in triangle.vertices)
                output.write(f"f {a} {b} {c}\n")
                triangle_count += 1
            vertex_offset += len(mesh.vertices)

    with (destination / "classroom.mtl").open("w", encoding="utf-8", newline="\n") as output:
        for name, (r, g, b) in colors.items():
            output.write(f"newmtl {name}\nKd {r/255:.3f} {g/255:.3f} {b/255:.3f}\n\n")

    camera = scene.camera
    rotation = camera.matrix_world.to_quaternion()
    corners = camera.data.view_frame(scene=scene)
    horizontal_edges = [p.x / -p.z for p in corners]
    vertical_edges = [p.y / -p.z for p in corners]
    half_width = (max(horizontal_edges) - min(horizontal_edges)) / 2
    data = {
        "position": list(camera.matrix_world.translation),
        "forward": list(rotation @ Vector((0, 0, -1))),
        "up": list(rotation @ Vector((0, 1, 0))),
        "horizontalFov": 2 * math.atan(half_width),
        "centerX": (max(horizontal_edges) + min(horizontal_edges)) / 2,
        "centerY": (max(vertical_edges) + min(vertical_edges)) / 2,
    }
    (destination / "camera.json").write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    print(f"Exported {triangle_count} triangles and camera from {scene.name}.")


export(Path(sys.argv[sys.argv.index("--") + 1]))
