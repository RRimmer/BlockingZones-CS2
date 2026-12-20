"""Build ModelDoc sources and the matching server catalogue. Hammer units, Z up."""
from dataclasses import dataclass
from pathlib import Path
import struct
import zlib


SOURCE = Path(__file__).resolve().parents[1]
ROOT = SOURCE / "BlockingZones"
MODELS = "models/blockingzones/court"
MATERIALS = "materials/blockingzones/court"
NAME = "bz_court"
TALL_COVER_HEIGHT = 128


@dataclass(frozen=True)
class Arena:
    key: int
    slug: str
    width: int
    depth: int
    pad: int
    # One half only. Each entry is (name, x, y, width, depth, height).
    blocks: tuple


ARENAS = (
    Arena(1, "court", 1792, 1152, 706, (
        ("short", 480, 90, 96, 224, TALL_COVER_HEIGHT),
        ("tower", 338, -256, 132, 116, TALL_COVER_HEIGHT),
        ("wing", 126, 328, 124, 208, 84),
        ("step", 126, 184, 124, 80, 40),
    )),
    # A broken row of terraces on each side of an open central strip.
    Arena(2, "cascade", 1984, 1408, 804, (
        ("gate", 536, 28, 144, 272, 144),
        ("pillar", 624, -408, 144, 144, 160),
        ("plinth", 476, -408, 152, 144, 88),
        ("foot", 352, -408, 96, 144, 44),
        ("post", 396, 372, 168, 152, 128),
        ("ledge", 396, 504, 168, 112, 52),
        ("fin", 188, 594, 80, 172, 112),
        ("island", 224, -108, 112, 152, 80),
    )),
    # Compact, staggered L shapes. Their returning ends point outwards.
    Arena(3, "offset", 1280, 1024, 480, (
        ("screen", 268, 64, 80, 352, 144),
        ("return", 396, 200, 176, 80, 144),
        ("bench", 192, -344, 264, 72, 56),
        ("cap", 376, -344, 104, 72, 112),
    )),
    # Two short rows of posts, with the entire midfield free.
    Arena(4, "pulse", 1536, 1152, 610, (
        ("screen", 400, 0, 72, 248, 128),
        *((f"pin{i}", 328, y * 260, 80, 80, 96) for i, y in enumerate((-1, 1))),
        *((f"edge{i}", 476, y * 484, 216, 136, 128) for i, y in enumerate((-1, 1))),
    )),
    # Two walkable stairways per side, 16 units per rise. The deck stays level.
    Arena(5, "gallery", 2048, 1280, 832, (
        ("shield", 608, 0, 96, 224, 144),
        *((f"lane{i}", 400, y * 248, 288, 112, 96) for i, y in enumerate((-1, 1))),
        *((f"stair{i}_{j}", 856 - 48*j, y * 528, 48, 176, 16*(j+1))
          for i, y in enumerate((-1, 1)) for j in range(4)),
        *((f"balcony{i}", 548, y * 528, 280, 176, 80) for i, y in enumerate((-1, 1))),
        *((f"pier{i}", 188, y * 528, 120, 176, 144) for i, y in enumerate((-1, 1))),
    )),
    # Two parallel long lanes, separated by a split spine with a central crossing.
    Arena(6, "rift", 2304, 1536, 950, (
        ("spine", 416, 0, 576, 112, 152),
        ("head", 752, 0, 96, 288, 152),
        ("long", 632, -456, 336, 128, 128),
        ("elbow", 528, -328, 128, 128, 128),
        ("crate", 736, 400, 144, 144, 136),
        ("half", 572, 400, 184, 144, 56),
        ("cross", 188, 520, 160, 208, 128),
        ("low", 188, -276, 128, 144, 48),
    )),
)

# Unlit colour atlas keeps the court readable outside the host map's baked lighting.
PALETTE = [
    "293646", "36465a", "45586c", "536a7e",
    "657c90", "8094a6", "a6b8bf", "dae7e8",
    "104c63", "127e98", "20b8cb", "63eced",
    "8d3926", "cd582e", "fa813c", "ffc076",
]


def atlas():
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    pixels = bytearray()
    for y in range(128):
        pixels.append(0)
        for x in range(128):
            pixels.extend(bytes.fromhex(PALETTE[(y // 32) * 4 + x // 32]))
    header = struct.pack(">IIBBBBB", 128, 128, 8, 2, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(pixels)) + chunk(b"IEND", b"")


def box(x, y, z, width, depth, height, color):
    """Bottom centre, dimensions and top colour. Side shading is baked into the UVs."""
    dx, dy = width / 2, depth / 2
    points = [(x + a * dx, y + b * dy, z + dz) for dz in (0, height)
              for a, b in [(-1, -1), (1, -1), (1, 1), (-1, 1)]]
    for face, normal, shade in [
        ((0, 3, 2, 1), (0, 0, -1), 3), ((4, 5, 6, 7), (0, 0, 1), 0),
        ((0, 1, 5, 4), (0, -1, 0), 2), ((1, 2, 6, 5), (1, 0, 0), 1),
        ((2, 3, 7, 6), (0, 1, 0), 2), ((3, 0, 4, 7), (-1, 0, 0), 1),
    ]:
        yield [points[i] for i in face], normal, max(0, color - shade)


def court(arena=ARENAS[0]):
    # A single level floor with an unobstructed centre and two clear landing pads.
    a, b = arena.width // 2, arena.depth // 2
    end, rail = a - 24, b - 24
    height = 224 if arena.slug == "court" else 256
    solids = {"deck": (0, 0, -32, arena.width, arena.depth, 32, 3)}
    details = []
    for sign, color, side in [(-1, 11, "blue"), (1, 15, "orange")]:
        solids[side + "_end"] = (sign * (a-12), 0, 0, 24, arena.depth, height, 5)
        solids[side + "_rail"] = (0, sign * (b-12), 0, end*2, 24, height, 4)
        for key, x, y, w, d, h in arena.blocks:
            solids[f"{side}_{key}"] = (sign*x, sign*y, 0, w, d, h, 5 if key == "wing" else 6)
        # Side colours, baseboards, lane dividers and entrance markings.
        details.extend([
            (sign * (end-1), 0, height-74, 3, rail*2, 24, color),
            (sign * (end-1), 0, 8, 3, rail*2, 6, color),
            (sign * (end//2), rail-2, height-72, end-1, 5, 12, color),
            (sign * (end//2), 2-rail, height-72, end-1, 5, 12, color),
            (sign * arena.pad, 0, 0.4, 152, 152, 0.2, color - 2),
            (sign * arena.pad, 0, 0.8, 140, 140, 0.2, 3),
            (sign * arena.pad, 0, 1.2, 24, 4, 0.2, color),
            (sign * arena.pad, 0, 1.2, 4, 24, 0.2, color),
        ])
        for edge in (-1, 1):
            details.append((sign * (end//2), edge * (rail-24), 0.4, end-2, 5, 0.2, color))
            for x in range(216, end, 224):
                details.append((sign * x, edge * (rail-2), 0, 6, 5, height-74, 3))
        for key, x, y, w, d, h in arena.blocks:
            x, y = sign*x, sign*y
            details.append((x, y, h - 12, w + 1, d + 1, 8, color))
            details.append((x, y, h + 0.1, w - 8, d - 8, 0.2, 5))
            if arena.slug == "rift" and h >= 120:
                # Ribbed side panels on the long runs.
                for dx in range(24-w//2, w//2-8, 40):
                    for edge in (-1, 1):
                        details.append((x + sign*dx, y + edge*d//2, 8, 5, 2, h-28, 3))
        if arena.slug != "court":
            # Matching counts of light bars on the end walls identify each layout.
            count = arena.key - 1
            for i in range(count):
                details.append((sign*(end-2), (2*i+1-count)*20, 98, 5, 14, 58, color))
            for edge in (-1, 1):
                for i in range(3):
                    details.append((sign*arena.pad, edge*(100 + 16*i), .6, 72-20*i, 6, .2, color-1))
    limit = (rail - 32) // 64 * 64 - 32
    for y in range(-limit, limit+1, 64):
        details.append((0, y, 0.5, 5, 32, 0.2, 7))
    for x in range(-(end//128)*128, end, 128):
        details.append((x, 0, 0.1, 1, rail*2, 0.1, 2))
    for y in range(-(rail//128)*128, rail, 128):
        details.append((0, y, 0.2, end*2, 1, 0.1, 2))
    return solids, details


def dmx(meshes):
    """DMX model with separate named meshes for the ModelDoc collision filters."""
    lines = ["<!-- dmx encoding keyvalues2 4 format model 22 -->"]

    def ref(index):
        return f"{index:08x}-0000-0000-0000-000000000000"

    def element(kind, index, name, **fields):
        lines.extend([f'"{kind}"', "{", f' "id" "elementid" "{ref(index)}"', f' "name" "string" "{name}"'])
        for key, (datatype, value) in fields.items():
            if datatype.endswith("_array"):
                prefix = '"element" ' if datatype == "element_array" else ""
                value = "[ " + ", ".join(f'{prefix}"{v}"' for v in value) + " ]"
            else:
                value = f'"{value}"'
            lines.append(f' "{key}" "{datatype}" {value}')
        lines.append("}")

    def link(i):
        return "element", ref(i)

    def links(indices):
        return "element_array", [ref(i) for i in indices]

    def transform(index, name):
        element("DmeTransform", index, name, position=("vector3", "0 0 0"), orientation=("quaternion", "0 0 0 1"))

    slots = [10 + i * 5 for i in range(len(meshes))]
    element("DmElement", 1, "root", model=link(2), skeleton=link(2))
    element("DmeModel", 2, "model", transform=link(3), children=links(slots), jointList=links(slots),
            baseStates=links([4]), axisSystem=link(5))
    transform(3, "model")
    element("DmeTransformList", 4, "bind", transforms=links(i + 1 for i in slots))
    element("DmeAxisSystem", 5, "axisSystem", upAxis=("int", 3), forwardParity=("int", 1), coordSys=("int", 0))
    element("DmeMaterial", 6, NAME, mtlName=("string", f"{MATERIALS}/{NAME}.vmat"))
    for index, (name, boxes) in zip(slots, meshes.items()):
        element("DmeDag", index, name, transform=link(index + 1), shape=link(index + 2), visible=("bool", 1))
        transform(index + 1, name)
        element("DmeMesh", index + 2, name, visible=("bool", 1), bindState=link(index + 3),
                currentState=link(index + 3), baseStates=links([index + 3]), faceSets=links([index + 4]))
        positions, normals, coords, triangles = [], [], [], []
        for dimensions in boxes:
            for quad, normal, color in box(*dimensions):
                start = len(positions)
                for point, (u, v) in zip(quad, [(0.35, 0.35), (0.65, 0.35), (0.65, 0.65), (0.35, 0.65)]):
                    positions.append(" ".join(map(str, point)))
                    normals.append(" ".join(map(str, normal)))
                    coords.append(f"{(color % 4 + u) / 4} {(color // 4 + v) / 4}")
                triangles.extend([start, start+1, start+2, -1, start, start+2, start+3, -1])
        channels = {"position$0": ("vector3_array", positions), "normal$0": ("vector3_array", normals),
                    "texcoord$0": ("vector2_array", coords)}
        indices = {k + "Indices": ("int_array", range(len(positions))) for k in channels}
        element("DmeVertexData", index + 3, "bind", vertexFormat=("string_array", channels.keys()),
                jointCount=("int", 0), flipVCoordinates=("bool", 0), **channels, **indices)
        element("DmeFaceSet", index + 4, NAME, faces=("int_array", triangles), material=link(6))
    return "\n".join(lines) + "\n"


def build():
    model_dir, mat_dir = ROOT / MODELS, ROOT / MATERIALS
    for folder in (model_dir, mat_dir):
        folder.mkdir(parents=True, exist_ok=True)
    (mat_dir / "palette.png").write_bytes(atlas())
    (mat_dir / f"{NAME}.vmat").write_text(
        'Layer0\n{\n shader "csgo_unlitgeneric.vfx"\n TextureColor "' + MATERIALS + '/palette.png"\n}\n', encoding="utf-8")
    for arena in ARENAS:
        write_model(arena, model_dir)
    (SOURCE / "BlockingZones" / "ArenaCatalog.cs").write_text(catalog_source(), encoding="utf-8")


def catalog_source():
    # Keep the placement points and collision probes tied to the source meshes.
    lines = [
        "// Generated by tools/gen_arena.py. Edit ARENAS there, then rebuild the models.",
        "namespace BlockingZones;", "", "public partial class BlockingZonesPlugin", "{",
        "    private static readonly CourtSpec[] Courts =", "    [",
    ]
    for a in ARENAS:
        lines.append(f'        new({a.key}, "{a.slug}", {a.width}, {a.depth}, {a.pad},')
        lines.append("        [")
        for key, x, y, w, d, h in a.blocks:
            lines.append(f"            new({x}, {y}, {h}), // {key}")
        lines.append("        ]),")
    lines += ["    ];", "}", ""]
    return "\n".join(lines)


def write_model(arena, model_dir):
    solids, details = court(arena)
    basename = f"bz_{arena.slug}"
    meshes = {name: [bounds] for name, bounds in solids.items()}
    meshes["trim"] = details
    (model_dir / f"{basename}.dmx").write_text(dmx(meshes), encoding="utf-8")
    filename = f"{MODELS}/{basename}.dmx"
    hulls = []
    # Keep the regular surfaces for picking. CS2's clip profile also publishes
    # each convex volume to the player movement layer, including the floor.
    for profile in ("default", "clip"):
        for name in solids:
            hulls.append(f'''    {{
     _class = "PhysicsHullFile"
     name = "{name}_{profile}"
     filename = "{filename}"
     surface_prop = "concrete"
     collision_prop = "{profile}"
     import_mode = "SingleHull"
     import_filter = {{ exclude_by_default = true exception_list = [ "{name}" ] }}
    }},''')
    model = '''<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:modeldoc36:version{972dada4-b828-45a4-bb93-7795cf0585da} -->
{
 rootNode = {
  _class = "RootNode"
  children = [
   { _class = "MaterialGroupList" children = [
    { _class = "DefaultMaterialGroup" remaps = [] use_global_default = false }
   ] },
   { _class = "RenderMeshList" children = [
    { _class = "RenderMeshFile" name = "court" filename = "''' + filename + '''" }
   ] },
   { _class = "PhysicsShapeList" children = [
''' + "\n".join(hulls) + '''
   ] },
  ]
  primary_associated_entity = "prop_dynamic_override"
 }
}
'''
    (model_dir / f"{basename}.vmdl").write_text(model, encoding="utf-8")


if __name__ == "__main__":
    build()
