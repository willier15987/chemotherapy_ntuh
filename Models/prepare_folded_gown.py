"""Run with: blender --background --factory-startup --python Models/prepare_folded_gown.py [-- preview_dir [out.glb]]

摺好的防水隔離衣（Phase2 PPE_Gown 的桌上外觀），依使用者 2026-11-12 提供的實物照片建模：
  Models/FoldedGownPhotos/folded_gown_01～06.jpg（05 俯視有袖口那面、06 背面、02 側面）
做法：照片當貼圖（透視拉正），幾何是扁平長方包：頂面中間較高、邊緣圓、袖口處凸起，
側面三層摺邊。實物約 24×30 cm、厚約 6 cm，橫放（長邊沿 x），袖口在學員右前方。
輸出 Chemotherapy_MR/Assets/Ace/Models/Optimized/Gown.glb，由 Tools/Ace/Install PPE Donning Items 套用。

2026-11-11 第一版用抹布摺疊模型＋程式建模的袖子，使用者認為不像，改用實物照片重做。
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
PHOTOS = ROOT / "Models/FoldedGownPhotos"
DERIVED = PHOTOS / "derived"
RAW_ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
TEXTURES_ONLY = "--textures-only" in RAW_ARGS
ARGS = [a for a in RAW_ARGS if not a.startswith("--")]
PREVIEW_DIR = Path(ARGS[0]) if ARGS else None
OUT = Path(ARGS[1]) if len(ARGS) > 1 else ROOT / "Chemotherapy_MR/Assets/Ace/Models/Optimized/Gown.glb"

# 實物尺寸（公尺）：橫放，x 為長邊、Blender +Y 朝學員（匯出後是 Unity -Z）
WIDTH, DEPTH = 0.30, 0.24
HEIGHT_CENTER, HEIGHT_EDGE = 0.058, 0.036
EDGE_ROUND = 0.035
CUFF_RELIEF = 0.007
CRINKLE_RELIEF = 0.006
TOP_TEX = (1024, 820)     # 橫向（寬, 高）
SIDE_TEX = (1024, 192)


# ── 影像工具（numpy，陣列為 [列, 行, RGB]、第 0 列是影像上緣、sRGB 0～1）──────────

def load_image(path):
    img = bpy.data.images.load(str(path))
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[::-1, :, :3].copy()
    bpy.data.images.remove(img)
    return px


def save_image(arr, path, name):
    h, w, _ = arr.shape
    img = bpy.data.images.new(name, w, h, alpha=False)
    rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=2)[::-1]
    img.pixels.foreach_set(np.clip(rgba, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = str(path)
    img.file_format = "JPEG"
    bpy.context.scene.render.image_settings.quality = 90
    img.save()
    return img


def blue_mask(px):
    r, g, b = px[..., 0], px[..., 1], px[..., 2]
    return (b > 0.45) & (b > r + 0.15) & (b > g + 0.02)


def corners(mask, inset=0.03):
    """藍色區域的四角（左上、右上、右下、左下），往中心縮一點避開背景。"""
    ys, xs = np.nonzero(mask)
    s, d = xs + ys, xs - ys
    pts = np.array([[xs[s.argmin()], ys[s.argmin()]], [xs[d.argmax()], ys[d.argmax()]],
                    [xs[s.argmax()], ys[s.argmax()]], [xs[d.argmin()], ys[d.argmin()]]], float)
    center = pts.mean(axis=0)
    return center + (pts - center) * (1 - inset)


def homography(src, dst):
    rows = []
    for (x, y), (u, v) in zip(dst, src):
        rows.append([x, y, 1, 0, 0, 0, -u * x, -u * y, -u])
        rows.append([0, 0, 0, x, y, 1, -v * x, -v * y, -v])
    _, _, vt = np.linalg.svd(np.array(rows))
    h = vt[-1].reshape(3, 3)
    return h / h[2, 2]


def sample(px, u, v):
    h, w, _ = px.shape
    u = np.clip(u, 0, w - 1.001)
    v = np.clip(v, 0, h - 1.001)
    x0, y0 = np.floor(u).astype(int), np.floor(v).astype(int)
    fx, fy = (u - x0)[..., None], (v - y0)[..., None]
    a, b = px[y0, x0], px[y0, x0 + 1]
    c, d = px[y0 + 1, x0], px[y0 + 1, x0 + 1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def warp(px, quad, size):
    w, h = size
    hm = homography(quad, [(0, 0), (w - 1, 0), (w - 1, h - 1), (0, h - 1)])
    ys, xs = np.mgrid[0:h, 0:w]
    p = hm @ np.stack([xs.ravel(), ys.ravel(), np.ones(xs.size)])
    return sample(px, (p[0] / p[2]).reshape(h, w), (p[1] / p[2]).reshape(h, w))


def box_blur(a, r):
    if r <= 0:
        return a
    k = 2 * r + 1
    pad = np.pad(a, r, mode="edge")
    c = np.cumsum(np.cumsum(pad, axis=0), axis=1)
    c = np.pad(c, ((1, 0), (1, 0)))
    return (c[k:, k:] - c[:-k, k:] - c[k:, :-k] + c[:-k, :-k]) / (k * k)


# ── 貼圖 ─────────────────────────────────────────────

def build_textures():
    DERIVED.mkdir(exist_ok=True)
    # 頂面：05 俯視（直放，袖口在左下）→ 拉正後逆時針轉 90° 成橫放，袖口到右下（學員右前方）
    p5 = load_image(PHOTOS / "folded_gown_05.jpg")
    top = warp(p5, corners(blue_mask(p5)), (TOP_TEX[1], TOP_TEX[0]))
    top = np.rot90(top, 1).copy()
    # 底面：06 背面
    p6 = load_image(PHOTOS / "folded_gown_06.jpg")
    bottom = np.rot90(warp(p6, corners(blue_mask(p6)), (TOP_TEX[1], TOP_TEX[0])), 1).copy()
    # 側面：02 側拍的下半部（看得到摺邊層次）
    p2 = load_image(PHOTOS / "folded_gown_02.jpg")
    ys, xs = np.nonzero(blue_mask(p2))
    x0, x1 = np.percentile(xs, 6), np.percentile(xs, 94)   # 兩端內縮，避開背景
    y0, y1 = np.percentile(ys, 2), np.percentile(ys, 98)
    band_top = y0 + (y1 - y0) * 0.42
    side = warp(p2, [(x0, band_top), (x1, band_top), (x1, y1), (x0, y1)], SIDE_TEX)
    save_image(top, DERIVED / "gown_top.jpg", "GownTop")
    save_image(bottom, DERIVED / "gown_bottom.jpg", "GownBottom")
    save_image(side, DERIVED / "gown_side.jpg", "GownSide")
    return top, bottom, side


# ── 幾何 ─────────────────────────────────────────────

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def height_field(top, nx, ny):
    """頂面高度：中間高、邊緣圓下；袖口（照片白色處）凸起；照片明暗的細節當成小皺摺。"""
    h, w, _ = top.shape
    lum = top.mean(axis=2)
    white = ((top.min(axis=2) > 0.72) & (top.max(axis=2) - top.min(axis=2) < 0.12)).astype(np.float32)
    # 袖口：白色區域大幅模糊成平緩的隆起；皺摺細節避開袖口邊緣（亮度落差大，會變尖刺）
    cuff = box_blur(box_blur(box_blur(white, 18), 18), 12)
    edge_zone = box_blur(white, 6)
    crinkle = np.clip(lum - box_blur(lum, 18), -0.12, 0.12) * (1 - np.clip(edge_zone * 4, 0, 1) * (1 - white))

    us = np.linspace(0, 1, nx)
    vs = np.linspace(0, 1, ny)
    uu, vv = np.meshgrid(us, vs)                      # [ny, nx]，v=0 是貼圖上緣
    px = uu * (w - 1)
    py = vv * (h - 1)
    sample_map = lambda m: sample(m[..., None], px, py)[..., 0]
    # 學員從 Blender +Y 往 -Y 看：看起來的左邊是 +X。貼圖左緣 → +X，上緣 → -Y（遠離學員），
    # 照片就會像拍照的人站在下緣看到的樣子
    x = (0.5 - uu) * WIDTH
    y = (vv - 0.5) * DEPTH
    d = np.minimum(np.minimum(x + WIDTH / 2, WIDTH / 2 - x), np.minimum(y + DEPTH / 2, DEPTH / 2 - y))
    round_ = smoothstep(0, EDGE_ROUND, d)
    profile = 1 - (1 - round_) ** 2
    z = HEIGHT_EDGE + (HEIGHT_CENTER - HEIGHT_EDGE) * profile
    z += round_ * (CUFF_RELIEF * np.clip(sample_map(cuff) * 1.3, 0, 1) + CRINKLE_RELIEF * sample_map(crinkle))
    return x, y, z, uu, vv


def add_grid(bm, uv_layer, xs, ys, zs, us, vs, material_index, outward):
    """建立一片網格；整片的面朝向依 outward（朝外方向）一起決定，不逐面判斷（陡坡會誤判）。"""
    ny, nx = xs.shape
    verts = [[bm.verts.new((float(xs[j, i]), float(ys[j, i]), float(zs[j, i]))) for i in range(nx)] for j in range(ny)]
    faces = []
    for j in range(ny - 1):
        for i in range(nx - 1):
            face = bm.faces.new([verts[j][i], verts[j][i + 1], verts[j + 1][i + 1], verts[j + 1][i]])
            uvs = [(us[j, i], vs[j, i]), (us[j, i + 1], vs[j, i + 1]),
                   (us[j + 1, i + 1], vs[j + 1, i + 1]), (us[j + 1, i], vs[j + 1, i])]
            for loop, uv in zip(face.loops, uvs):
                loop[uv_layer].uv = uv
            face.smooth = True
            face.material_index = material_index
            faces.append(face)
    bm.normal_update()
    if sum(f.normal.dot(Vector(outward)) for f in faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=faces)


def build_mesh(top):
    nx, ny = 76, 61
    x, y, z, uu, vv = height_field(top, nx, ny)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new()
    # Blender 貼圖 UV 的 v 以下緣為 0；我們的陣列 v=0 是上緣
    add_grid(bm, uv, x, y, z, uu, 1 - vv, 0, (0, 0, 1))

    # 側面：四邊各一條，從桌面到頂面邊緣，三層摺邊往外鼓
    rows = 10
    t = np.linspace(0, 1, rows)[:, None]
    bulge = 0.004 * np.abs(np.sin(3 * math.pi * t))
    edges = [  # (頂面邊緣索引, 往外方向)；貼圖 v=1（第 ny-1 列）在 +Y，第 0 行在 +X
        (np.s_[ny - 1, :], (0, 1)), (np.s_[0, ::-1], (0, -1)),
        (np.s_[::-1, 0], (1, 0)), (np.s_[:, nx - 1], (-1, 0)),
    ]
    for sl, (ox, oy) in edges:
        ex, ey, ez = x[sl][None, :], y[sl][None, :], z[sl][None, :]
        n = ex.shape[1]
        s = np.linspace(0, 1, n)[None, :]
        fade = smoothstep(0, 0.08, s) * smoothstep(0, 0.08, 1 - s)   # 角落不外鼓，四邊才接得起來
        sx = np.broadcast_to(ex + ox * bulge * fade, (rows, n))
        sy = np.broadcast_to(ey + oy * bulge * fade, (rows, n))
        sz = ez * t
        add_grid(bm, uv, sx, sy, sz, np.repeat(s, rows, axis=0), np.repeat(t, n, axis=1), 1, (ox, oy, 0))

    # 底面
    bx = np.array([[WIDTH / 2, -WIDTH / 2], [WIDTH / 2, -WIDTH / 2]])
    by = np.array([[-DEPTH / 2, -DEPTH / 2], [DEPTH / 2, DEPTH / 2]])
    add_grid(bm, uv, bx, by, np.zeros((2, 2)), np.array([[0.0, 1.0], [0.0, 1.0]]),
             np.array([[1.0, 1.0], [0.0, 0.0]]), 2, (0, 0, -1))

    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)

    mesh = bpy.data.meshes.new("Gown")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Gown", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def material(name, image, roughness):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = roughness
    # 照片已帶有塑膠光澤，引擎的高光壓低，避免亮兩次
    bsdf.inputs["Specular IOR Level"].default_value = 0.25
    return mat


def render_previews(obj, folder):
    folder.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.device = "CPU"
    scene.render.resolution_x, scene.render.resolution_y = 900, 700
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.5, 0.52, 0.55, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    scene.world = world
    bpy.ops.mesh.primitive_plane_add(size=1.2)
    desk = bpy.context.active_object
    dm = bpy.data.materials.new("Desk")
    dm.use_nodes = True
    next(n for n in dm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.03, 0.03, 0.035, 1)
    desk.data.materials.append(dm)
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 2.5
    sun.rotation_euler = (math.radians(35), math.radians(-15), math.radians(20))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    target = Vector((0, 0, 0.03))
    for name, loc, lens in (("front", (0.0, 0.62, 0.42), 55), ("top", (0.0, 0.05, 0.85), 50), ("side", (0.62, 0.15, 0.12), 55)):
        cam.location = loc
        cam.data.lens = lens
        cam.rotation_euler = (target - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / f"gown_{name}.png")
        bpy.ops.render.render(write_still=True)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    top, bottom, side = build_textures()
    images = {n: bpy.data.images.load(str(DERIVED / f"gown_{n}.jpg")) for n in ("top", "side", "bottom")}
    obj = build_mesh(top)
    for name, rough in (("top", 0.5), ("side", 0.55), ("bottom", 0.55)):
        obj.data.materials.append(material(f"Gown_{name.capitalize()}", images[name], rough))

    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    co = np.array([v.co for v in obj.data.vertices])
    print(f"[folded gown] tris={tris} size={tuple(np.round(co.max(0) - co.min(0), 4))}")

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(filepath=str(OUT), export_format="GLB", use_selection=True,
                              export_image_format="JPEG", export_yup=True)
    print(f"[folded gown] exported {OUT}")
    if PREVIEW_DIR:
        render_previews(obj, PREVIEW_DIR)
        print(f"[folded gown] previews in {PREVIEW_DIR}")


if TEXTURES_ONLY:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_textures()
    print("[folded gown] textures written to", DERIVED)
else:
    main()
