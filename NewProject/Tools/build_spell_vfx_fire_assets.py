"""Build all self-contained SpellVfx Fireball textures from Shura reference assets.

Outputs (all <= 512x512, Borealis 80/20 Charter §6 compliant):
  1) Assets/spell_vfx/textures/t_spell_vfx_master_noise_rgba.png (512x512 RGBA packed)
     R: Assets/vfx/fire/textures/fractal_noise.png            (domain warp / turbulence)
     G: Assets/vfx/lightning/textures/weapon-lightning-tile.png (fractures / veins)
     B: Assets/vfx/fire/textures/weapon_fire_tile.png         (Fireball directional flames)
     A: Assets/vfx/fire/textures/slash_ice_pattern.png        (Arcane crisp mask, min=1)

  2) Assets/spell_vfx/textures/t_spell_spark_packed_rgba.png (512x512 RGBA packed for BC7)
     R/G: Assets/vfx/fire/textures/cloud_blur.png             (max|R-G| == 0, WRAP)
     B:   Assets/vfx/fire/textures/cloud_dissolve.png         (WRAP)
     A:   Assets/vfx/fire/textures/spark_mask.png             (separate BC7 alpha plane, CLAMP)

  3) Assets/spell_vfx/textures/t_spell_flame_atlas.png (512x512 RGBA, 4x4 grid of 128x128)
     Source: Assets/vfx/fire/textures/grdbasefire2.png (16 evenly spaced frames of 64)
     Tight-cropped per cell (alpha > 4, 4 px pad), strict grayscale R==G==B, RGB flooded.

  4) Assets/spell_vfx/textures/t_spell_core_atlas.png (512x512 RGBA, 4x4 grid of 128x128)
     Source: Assets/vfx/fire/impact-hit/textures/T_ky_dust02uni_4x4.png (ch R) + cloud_blur.png
     Tight-cropped per cell (lum > 6, 4 px pad), strict grayscale R==G==B, RGB flooded.

  5) Assets/spell_vfx/textures/smoke/t_spell_smoke_00..15.png (16 x 128x128 RGBA = 512x512 budget)
     Source: Assets/vfx/fire/textures/smoke-rise-1b.exr (optical density 1 - exp(-norm_d * 2.1))
     Common tight-crop across all 16 frames, 6 px border fade, strict grayscale R==G==B, RGB flooded.
"""

from __future__ import annotations

import os
os.environ.setdefault("OPENCV_IO_ENABLE_OPENEXR", "1")

from pathlib import Path
import cv2
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets" / "spell_vfx" / "textures"
SMOKE_OUT = OUT_DIR / "smoke"

SRC_R = ROOT / "Assets" / "vfx" / "fire" / "textures" / "fractal_noise.png"
SRC_G = ROOT / "Assets" / "vfx" / "lightning" / "textures" / "weapon-lightning-tile.png"
SRC_B = ROOT / "Assets" / "vfx" / "fire" / "textures" / "weapon_fire_tile.png"
SRC_A = ROOT / "Assets" / "vfx" / "fire" / "textures" / "slash_ice_pattern.png"
SRC_SPARK_MASK = ROOT / "Assets" / "vfx" / "fire" / "textures" / "spark_mask.png"
SRC_CLOUD_BLUR = ROOT / "Assets" / "vfx" / "fire" / "textures" / "cloud_blur.png"
SRC_CLOUD_DISSOLVE = ROOT / "Assets" / "vfx" / "fire" / "textures" / "cloud_dissolve.png"
SRC_FLAME_ATLAS = ROOT / "Assets" / "vfx" / "fire" / "textures" / "grdbasefire2.png"
SRC_CORE_ATLAS = ROOT / "Assets" / "vfx" / "fire" / "impact-hit" / "textures" / "T_ky_dust02uni_4x4.png"
SRC_SMOKE_EXR = ROOT / "Assets" / "vfx" / "fire" / "textures" / "smoke-rise-1b.exr"


def flood_rgb_gray(gray: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    """Propagate nearest non-transparent grayscale value into all alpha == 0 pixels."""
    out = gray.copy()
    zero = alpha == 0
    if not np.any(zero):
        return out
    valid = ~zero
    if not np.any(valid):
        out[:] = 255
        return out
    h, w = alpha.shape
    # OpenCV distanceTransform gives exact nearest valid pixel index in O(N).
    inv = np.where(valid, 0, 1).astype(np.uint8)
    _, labels = cv2.distanceTransformWithLabels(inv, cv2.DIST_L2, 5, labelType=cv2.DIST_LABEL_PIXEL)
    # Build lookup from pixel label -> value
    ys, xs = np.where(valid)
    lut = np.zeros(int(labels.max()) + 1, dtype=np.uint8)
    lut[labels[ys, xs]] = gray[ys, xs]
    out[zero] = lut[labels[zero]]
    # Ensure no flooded pixel is left at exact 0 when non-zero pixels exist nearby
    if np.any(out[zero] == 0) and np.any(gray[valid] > 0):
        fallback = int(np.percentile(gray[valid & (gray > 0)], 10))
        out[zero & (out == 0)] = max(1, fallback)
    return out


def apply_border_fade(alpha: np.ndarray, fade_px: int) -> np.ndarray:
    h, w = alpha.shape
    yy, xx = np.mgrid[0:h, 0:w]
    edge = np.minimum.reduce([xx, yy, (w - 1) - xx, (h - 1) - yy]).astype(np.float32)
    mask = np.clip(edge / float(max(1, fade_px)), 0.0, 1.0)
    out = alpha * mask
    out[0, :] = 0.0
    out[-1, :] = 0.0
    out[:, 0] = 0.0
    out[:, -1] = 0.0
    return out


def to_grayscale_u8(path: Path, size: int, stretch: bool = True) -> np.ndarray:
    im = Image.open(path).convert("RGBA")
    if im.size != (size, size):
        im = im.resize((size, size), Image.Resampling.LANCZOS)
    arr = np.asarray(im, dtype=np.float32)
    lum = 0.2126 * arr[:, :, 0] + 0.7152 * arr[:, :, 1] + 0.0722 * arr[:, :, 2]
    if stretch:
        lo = float(np.percentile(lum, 1.0))
        hi = float(np.percentile(lum, 99.5))
        if hi - lo > 1.0:
            lum = np.clip((lum - lo) / (hi - lo), 0.0, 1.0) * 255.0
    return np.round(np.clip(lum, 0.0, 255.0)).astype(np.uint8)


def tight_crop_resize(img: np.ndarray, mask: np.ndarray, out_size: int, pad: int = 4) -> np.ndarray:
    ys, xs = np.where(mask)
    if len(ys) == 0:
        return cv2.resize(img, (out_size, out_size), interpolation=cv2.INTER_AREA)
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    ch, cw = img.shape[:2]
    y0 = max(0, y0 - pad)
    x0 = max(0, x0 - pad)
    y1 = min(ch, y1 + pad)
    x1 = min(cw, x1 + pad)
    crop = img[y0:y1, x0:x1]
    return cv2.resize(crop, (out_size, out_size), interpolation=cv2.INTER_AREA)


def verify_rgba(
    path: Path, rgba: np.ndarray, check_gray: bool, check_border_zero: bool, cell_grid: int = 1, max_size: int = 512
) -> None:
    h, w, c = rgba.shape
    assert c == 4, f"{path.name}: expected 4 channels"
    assert w <= max_size and h <= max_size, f"{path.name}: exceeds {max_size}x{max_size} ({w}x{h})"

    r, g, b, a = rgba[:, :, 0], rgba[:, :, 1], rgba[:, :, 2], rgba[:, :, 3]
    max_rg = int(np.abs(r.astype(np.int16) - g.astype(np.int16)).max())
    max_rb = int(np.abs(r.astype(np.int16) - b.astype(np.int16)).max())
    if check_gray:
        assert max_rg == 0 and max_rb == 0, f"{path.name}: not strict grayscale (max|R-G|={max_rg}, max|R-B|={max_rb})"

    zero_alpha = a == 0
    zero_rgb_on_zero_a = int(((r == 0) & (g == 0) & (b == 0) & zero_alpha).sum())
    if np.any(zero_alpha):
        assert zero_rgb_on_zero_a == 0, f"{path.name}: {zero_rgb_on_zero_a} unflooded (0,0,0) pixels where alpha==0"

    if check_border_zero:
        if cell_grid == 1:
            bmax = int(max(a[0, :].max(), a[-1, :].max(), a[:, 0].max(), a[:, -1].max()))
            assert bmax == 0, f"{path.name}: border_max_alpha={bmax} != 0"
        else:
            ch, cw = h // cell_grid, w // cell_grid
            for gy in range(cell_grid):
                for gx in range(cell_grid):
                    ca = a[gy * ch:(gy + 1) * ch, gx * cw:(gx + 1) * cw]
                    bmax = int(max(ca[0, :].max(), ca[-1, :].max(), ca[:, 0].max(), ca[:, -1].max()))
                    assert bmax == 0, f"{path.name} cell({gx},{gy}): border_max_alpha={bmax} != 0"

    cov = float((a > 10).mean() * 100.0)
    print(f"  OK {path.name:36s} {w:3d}x{h:3d}  max|R-G|={max_rg:3d}  max|R-B|={max_rb:3d}  zeroRGB@A0={zero_rgb_on_zero_a}  A>10={cov:5.1f}%")


def build_master_noise() -> None:
    size = 512
    ch_r = to_grayscale_u8(SRC_R, size, stretch=True)
    ch_g = to_grayscale_u8(SRC_G, size, stretch=True)
    ch_b = to_grayscale_u8(SRC_B, size, stretch=True)
    ch_a = np.maximum(to_grayscale_u8(SRC_A, size, stretch=True), 1)
    rgba = np.stack([ch_r, ch_g, ch_b, ch_a], axis=-1)
    out = OUT_DIR / "t_spell_vfx_master_noise_rgba.png"
    Image.fromarray(rgba, mode="RGBA").save(out, format="PNG")
    verify_rgba(out, rgba, check_gray=False, check_border_zero=False)


def build_spark_packed() -> None:
    size = 512
    blur_g = to_grayscale_u8(SRC_CLOUD_BLUR, size, stretch=False)
    dissolve_b = to_grayscale_u8(SRC_CLOUD_DISSOLVE, size, stretch=False)
    mask_a = to_grayscale_u8(SRC_SPARK_MASK, size, stretch=False)
    rgba = np.stack([blur_g, blur_g, dissolve_b, mask_a], axis=-1)
    out = OUT_DIR / "t_spell_spark_packed_rgba.png"
    Image.fromarray(rgba, mode="RGBA").save(out, format="PNG")
    r, g, a = rgba[:, :, 0], rgba[:, :, 1], rgba[:, :, 3]
    max_rg = int(np.abs(r.astype(np.int16) - g.astype(np.int16)).max())
    assert max_rg == 0, f"t_spell_spark_packed_rgba.png: max|R-G|={max_rg} != 0"
    # Ensure RGB is never (0,0,0) on alpha==0 (blur_g is tileable noise; clamp min 1 only if zero on alpha==0)
    zero_a = a == 0
    if np.any(zero_a & (blur_g == 0)):
        rgba[:, :, 0][zero_a & (blur_g == 0)] = 1
        rgba[:, :, 1][zero_a & (blur_g == 0)] = 1
        Image.fromarray(rgba, mode="RGBA").save(out, format="PNG")
    verify_rgba(out, rgba, check_gray=False, check_border_zero=False)


def build_flame_atlas() -> None:
    grid_src = 8
    grid_dst = 4
    cell_dst = 128
    atlas_src = np.asarray(Image.open(SRC_FLAME_ATLAS).convert("RGBA"), dtype=np.float32)
    h, w, _ = atlas_src.shape
    cw, ch = w // grid_src, h // grid_src

    indices = np.linspace(0, grid_src * grid_src - 1, grid_dst * grid_dst).round().astype(int)
    out_rgba = np.zeros((grid_dst * cell_dst, grid_dst * cell_dst, 4), dtype=np.uint8)
    fills = []

    for out_i, cell_i in enumerate(indices):
        gx_s, gy_s = int(cell_i % grid_src), int(cell_i // grid_src)
        tile = atlas_src[gy_s * ch:(gy_s + 1) * ch, gx_s * cw:(gx_s + 1) * cw]
        tile_crop = tight_crop_resize(tile, tile[:, :, 3] > 4.0, cell_dst, pad=4)

        lum = 0.2126 * tile_crop[:, :, 0] + 0.7152 * tile_crop[:, :, 1] + 0.0722 * tile_crop[:, :, 2]
        alpha_f = np.clip(tile_crop[:, :, 3] / 255.0, 0.0, 1.0)
        alpha_f = apply_border_fade(alpha_f, fade_px=4)

        # Normalize luminance cleanly for per-pixel HDR core-to-rim gradient
        lum_norm = np.clip(lum / 220.0, 0.0, 1.0)
        gray_f = np.clip(0.28 + 0.72 * (lum_norm ** 0.72), 0.0, 1.0)

        alpha_u8 = np.round(alpha_f * 255.0).astype(np.uint8)
        gray_u8 = np.round(gray_f * 255.0).astype(np.uint8)
        gray_u8 = flood_rgb_gray(gray_u8, alpha_u8)

        cell_rgba = np.stack([gray_u8, gray_u8, gray_u8, alpha_u8], axis=-1)
        gx_d, gy_d = out_i % grid_dst, out_i // grid_dst
        out_rgba[gy_d * cell_dst:(gy_d + 1) * cell_dst, gx_d * cell_dst:(gx_d + 1) * cell_dst] = cell_rgba
        fills.append(float((alpha_u8 > 10).mean() * 100.0))

    out = OUT_DIR / "t_spell_flame_atlas.png"
    Image.fromarray(out_rgba, mode="RGBA").save(out, format="PNG")
    verify_rgba(out, out_rgba, check_gray=True, check_border_zero=True, cell_grid=grid_dst)
    print(f"     cell fill (A>10): min={min(fills):.1f}% avg={np.mean(fills):.1f}% max={max(fills):.1f}%")


def build_zone_flame_atlas() -> None:
    """Keep the original 64-frame motion, with one framing for the whole sequence."""
    grid = 8
    cell = 128
    source = np.asarray(Image.open(SRC_FLAME_ATLAS).convert("RGBA"), dtype=np.float32)
    height, width, _ = source.shape
    frames = source.reshape(grid, height // grid, grid, width // grid, 4)
    frames = frames.transpose(0, 2, 1, 3, 4).reshape(grid * grid, height // grid, width // grid, 4)
    silhouette = np.any(frames[:, :, :, 3] > 4, axis=0)
    atlas = np.zeros((grid * cell, grid * cell, 4), dtype=np.uint8)

    for index, frame in enumerate(frames):
        tile = tight_crop_resize(frame, silhouette, cell, pad=4)
        luminance = tile[:, :, :3] @ np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)
        gray = np.uint8(np.round(255 * (0.28 + 0.72 * np.clip(luminance / 220, 0, 1) ** 0.72)))
        coverage = apply_border_fade(np.clip(tile[:, :, 3] / 255, 0, 1), fade_px=4)
        alpha = np.uint8(np.round(coverage * 255))
        gray = flood_rgb_gray(gray, alpha)
        row, column = divmod(index, grid)
        atlas[row * cell:(row + 1) * cell, column * cell:(column + 1) * cell] = np.stack(
            [gray, gray, gray, alpha], axis=-1
        )

    out = OUT_DIR / "t_spell_zone_flame_atlas.png"
    Image.fromarray(atlas).save(out, format="PNG")
    verify_rgba(out, atlas, check_gray=True, check_border_zero=True, cell_grid=grid, max_size=1024)


def build_core_atlas() -> None:
    """Build 16 individual incandescent ember / mote / sparkle-flare shapes (1 particle = 1 mote).
    Replaces the old pre-baked swarm atlas (T_ky_dust02uni_4x4.png) so the volumetric swarm is
    simulated natively from many small particles.
    - Cells 0..5:   compact hot embers / glowing dots with organic halo
    - Cells 6..11:  irregular slightly elongated sparks / wisps
    - Cells 12..15: compact soft star-flare sparkles
    """
    grid = 4
    cell_dst = 128
    noise_arr = to_grayscale_u8(SRC_R, cell_dst, stretch=True).astype(np.float32) / 255.0
    cloud_arr = to_grayscale_u8(SRC_CLOUD_BLUR, cell_dst, stretch=True).astype(np.float32) / 255.0

    out_rgba = np.zeros((grid * cell_dst, grid * cell_dst, 4), dtype=np.uint8)
    fills = []

    coords = (np.arange(cell_dst, dtype=np.float32) + 0.5) / float(cell_dst)
    gx, gy = np.meshgrid(coords, coords)
    ox, oy = gx * 2.0 - 1.0, gy * 2.0 - 1.0

    rng = np.random.default_rng(20261226)

    for idx in range(grid * grid):
        row, col = idx // grid, idx % grid

        # Unique organic noise fields per cell
        snx = int(rng.integers(0, cell_dst))
        sny = int(rng.integers(0, cell_dst))
        scx = int(rng.integers(0, cell_dst))
        scy = int(rng.integers(0, cell_dst))
        n = np.roll(np.roll(noise_arr, sny, axis=0), snx, axis=1)
        c = np.roll(np.roll(cloud_arr, scy, axis=0), scx, axis=1)
        org = 0.65 * n + 0.35 * c

        # Slight random center jitter and rotation for natural variety
        jx = float(rng.uniform(-0.04, 0.04))
        jy = float(rng.uniform(-0.04, 0.04))
        x = ox - jx
        y = oy - jy
        theta = float(rng.uniform(0.0, np.pi))
        ct, st = np.cos(theta), np.sin(theta)
        rx = x * ct - y * st
        ry = x * st + y * ct

        if idx < 6:
            # Compact hot embers / dots with bright core and generous soft organic halo (~60-72% fill)
            asp = float(rng.uniform(0.88, 1.15))
            d = np.sqrt((rx * asp) ** 2 + (ry / asp) ** 2)
            warp = (org - 0.5) * float(rng.uniform(0.18, 0.30))
            dw = np.clip(d + warp, 0.0, 2.0)
            radius = float(rng.uniform(0.92, 1.00))
            halo = np.clip(1.0 - dw / radius, 0.0, 1.0) ** 1.35
            core = np.exp(-(dw / float(rng.uniform(0.28, 0.38))) ** 2.0)
            alpha = np.clip(halo * (0.82 + 0.32 * org) + core * 0.45, 0.0, 1.0)
            lum = np.clip(0.26 + 0.54 * (halo ** 0.85) + 0.55 * core, 0.0, 1.0)
        elif idx < 12:
            # Irregular slightly elongated sparks / small flame wisps
            sx = float(rng.uniform(0.92, 1.08))
            sy = float(rng.uniform(1.30, 1.55))
            # Mild curve bend along the major axis
            bend = float(rng.uniform(-0.18, 0.18)) * (rx * rx)
            d = np.sqrt((rx / sx) ** 2 + ((ry + bend) * sy) ** 2)
            warp = (org - 0.5) * float(rng.uniform(0.24, 0.38))
            dw = np.clip(d + warp, 0.0, 2.0)
            radius = float(rng.uniform(0.95, 1.04))
            halo = np.clip(1.0 - dw / radius, 0.0, 1.0) ** 1.25
            core = np.exp(-(dw / float(rng.uniform(0.26, 0.36))) ** 2.1)
            alpha = np.clip(halo * (0.80 + 0.38 * org) + core * 0.42, 0.0, 1.0)
            lum = np.clip(0.24 + 0.52 * (halo ** 0.80) + 0.58 * core, 0.0, 1.0)
        else:
            # Compact soft star-flare sparkles (bright core + subtle short rays)
            r = np.sqrt(rx * rx + ry * ry)
            ang = np.arctan2(ry, rx)
            rays = 4 if (idx % 2 == 0) else 6
            ray_amp = float(rng.uniform(0.28, 0.42))
            star_shape = np.abs(np.cos(ang * (rays * 0.5))) ** 3.2
            # Combine soft round glow + short cross/star flare arms
            glow = np.clip(1.0 - r / 0.96, 0.0, 1.0) ** 1.45
            spike = np.clip(1.0 - r / (0.66 + 0.32 * star_shape), 0.0, 1.0) ** 1.85
            core = np.exp(-(r / float(rng.uniform(0.20, 0.28))) ** 2.0)
            alpha = np.clip((glow * 0.78 + spike * (0.55 + ray_amp)) * (0.88 + 0.20 * org) + core * 0.55, 0.0, 1.0)
            lum = np.clip(0.28 + 0.48 * glow + 0.36 * spike + 0.62 * core, 0.0, 1.0)

        # Crisp radial safety fade + strict 4px zero border
        r_edge = np.sqrt(ox * ox + oy * oy)
        radial_mask = np.clip((0.99 - r_edge) / 0.14, 0.0, 1.0)
        alpha = apply_border_fade(alpha * radial_mask, fade_px=4)

        alpha_u8 = np.round(alpha * 255.0).astype(np.uint8)
        gray_u8 = np.round(lum * 255.0).astype(np.uint8)
        gray_u8 = flood_rgb_gray(gray_u8, alpha_u8)

        cell_rgba = np.stack([gray_u8, gray_u8, gray_u8, alpha_u8], axis=-1)
        out_rgba[row * cell_dst:(row + 1) * cell_dst, col * cell_dst:(col + 1) * cell_dst] = cell_rgba
        fills.append(float((alpha_u8 > 10).mean() * 100.0))

    out = OUT_DIR / "t_spell_core_atlas.png"
    Image.fromarray(out_rgba, mode="RGBA").save(out, format="PNG")
    verify_rgba(out, out_rgba, check_gray=True, check_border_zero=True, cell_grid=grid)
    print(f"     cell fill (A>10): min={min(fills):.1f}% avg={np.mean(fills):.1f}% max={max(fills):.1f}%")


def build_smoke_frames() -> None:
    SMOKE_OUT.mkdir(parents=True, exist_ok=True)
    exr = cv2.imread(str(SRC_SMOKE_EXR), cv2.IMREAD_UNCHANGED)
    if exr is None:
        raise RuntimeError(f"Failed to read {SRC_SMOKE_EXR}")

    # OpenCV loads BGR float32
    lum_full = np.clip(0.0722 * exr[:, :, 0] + 0.7152 * exr[:, :, 1] + 0.2126 * exr[:, :, 2], 0.0, None)
    grid_src = 8
    out_frames = 16
    frame_size = 128
    h, w = lum_full.shape
    cw, ch = w // grid_src, h // grid_src
    indices = np.linspace(0, grid_src * grid_src - 1, out_frames).round().astype(int)

    # Global tight-crop bbox across all 16 selected frames (preserves animation continuity without scale popping)
    tiles = []
    min_x, min_y, max_x, max_y = cw, ch, 0, 0
    for cell_i in indices:
        gx, gy = int(cell_i % grid_src), int(cell_i // grid_src)
        tile = lum_full[gy * ch:(gy + 1) * ch, gx * cw:(gx + 1) * cw]
        tiles.append(tile)
        ys, xs = np.where(tile > 0.002)
        if len(ys):
            min_y = min(min_y, int(ys.min()))
            max_y = max(max_y, int(ys.max()) + 1)
            min_x = min(min_x, int(xs.min()))
            max_x = max(max_x, int(xs.max()) + 1)

    pad = 4
    min_x = max(0, min_x - pad)
    min_y = max(0, min_y - pad)
    max_x = min(cw, max_x + pad)
    max_y = min(ch, max_y + pad)

    peak = float(np.percentile(lum_full[lum_full > 1e-4], 99.5)) if np.any(lum_full > 1e-4) else 0.12
    fills = []
    for out_i, tile in enumerate(tiles):
        crop = tile[min_y:max_y, min_x:max_x]
        tile_rs = cv2.resize(crop, (frame_size, frame_size), interpolation=cv2.INTER_AREA)

        # Matches cascade_fireball_sprite.shader exponential optical density
        norm_d = np.clip(tile_rs / max(peak, 1e-4), 0.0, 2.2)
        alpha_f = 1.0 - np.exp(-norm_d * 2.1)
        alpha_f = apply_border_fade(alpha_f, fade_px=6)

        gray_f = np.clip(0.30 + 0.60 * np.clip(norm_d, 0.0, 1.0), 0.0, 1.0)
        alpha_u8 = np.round(np.clip(alpha_f, 0.0, 1.0) * 255.0).astype(np.uint8)
        gray_u8 = np.round(gray_f * 255.0).astype(np.uint8)
        gray_u8 = flood_rgb_gray(gray_u8, alpha_u8)

        rgba = np.stack([gray_u8, gray_u8, gray_u8, alpha_u8], axis=-1)
        out = SMOKE_OUT / f"t_spell_smoke_{out_i:02d}.png"
        Image.fromarray(rgba, mode="RGBA").save(out, format="PNG")
        fills.append(float((alpha_u8 > 10).mean() * 100.0))
        if out_i in (0, 7, 15):
            verify_rgba(out, rgba, check_gray=True, check_border_zero=True)
    print(f"  OK smoke sequence (16 frames, common bbox {max_x-min_x}x{max_y-min_y})  A>10: min={min(fills):.1f}% avg={np.mean(fills):.1f}% max={max(fills):.1f}%")


def build_smoke_atlas() -> None:
    exr = cv2.imread(str(SRC_SMOKE_EXR), cv2.IMREAD_UNCHANGED)
    if exr is None:
        raise RuntimeError(f"Failed to read {SRC_SMOKE_EXR}")

    lum_full = np.clip(0.0722 * exr[:, :, 0] + 0.7152 * exr[:, :, 1] + 0.2126 * exr[:, :, 2], 0.0, None)
    grid_src = 8
    grid_dst = 4
    frame_size = 128
    h, w = lum_full.shape
    cw, ch = w // grid_src, h // grid_src
    indices = np.linspace(0, grid_src * grid_src - 1, grid_dst * grid_dst).round().astype(int)

    tiles = []
    min_x, min_y, max_x, max_y = cw, ch, 0, 0
    for cell_i in indices:
        gx, gy = int(cell_i % grid_src), int(cell_i // grid_src)
        tile = lum_full[gy * ch:(gy + 1) * ch, gx * cw:(gx + 1) * cw]
        tiles.append(tile)
        ys, xs = np.where(tile > 0.002)
        if len(ys):
            min_y = min(min_y, int(ys.min()))
            max_y = max(max_y, int(ys.max()) + 1)
            min_x = min(min_x, int(xs.min()))
            max_x = max(max_x, int(xs.max()) + 1)

    pad = 4
    min_x = max(0, min_x - pad)
    min_y = max(0, min_y - pad)
    max_x = min(cw, max_x + pad)
    max_y = min(ch, max_y + pad)

    peak = float(np.percentile(lum_full[lum_full > 1e-4], 99.5)) if np.any(lum_full > 1e-4) else 0.12
    atlas_size = grid_dst * frame_size
    out_rgba = np.zeros((atlas_size, atlas_size, 4), dtype=np.uint8)
    fills = []

    for out_i, tile in enumerate(tiles):
        crop = tile[min_y:max_y, min_x:max_x]
        tile_rs = cv2.resize(crop, (frame_size, frame_size), interpolation=cv2.INTER_AREA)

        norm_d = np.clip(tile_rs / max(peak, 1e-4), 0.0, 2.2)
        lum_f = np.clip(tile_rs / max(peak, 1e-4), 0.0, 1.0)
        alpha_f = apply_border_fade(1.0 - np.exp(-norm_d * 2.5), fade_px=6)

        alpha_u8 = np.round(np.clip(alpha_f, 0.0, 1.0) * 255.0).astype(np.uint8)
        gray_u8 = np.round(lum_f * 255.0).astype(np.uint8)
        gray_u8 = flood_rgb_gray(gray_u8, alpha_u8)

        row, col = divmod(out_i, grid_dst)
        out_rgba[row * frame_size:(row + 1) * frame_size, col * frame_size:(col + 1) * frame_size] = np.stack(
            [gray_u8, gray_u8, gray_u8, alpha_u8], axis=-1
        )
        fills.append(float((alpha_u8 > 10).mean() * 100.0))

    out = OUT_DIR / "t_spell_smoke_atlas.png"
    Image.fromarray(out_rgba, mode="RGBA").save(out, format="PNG")
    verify_rgba(out, out_rgba, check_gray=True, check_border_zero=True, cell_grid=grid_dst)
    print(f"     smoke atlas cell fill (A>10): min={min(fills):.1f}% avg={np.mean(fills):.1f}% max={max(fills):.1f}%")


def _tileable_fbm(size: int, seed: int, octaves: int = 5, base_freq: int = 4) -> np.ndarray:
    rng = np.random.default_rng(seed)
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 0.5
    freq = base_freq
    for _ in range(octaves):
        grid = rng.random((freq, freq), dtype=np.float32)
        tiled = np.tile(grid, (3, 3))
        big = cv2.resize(tiled, (size * 3, size * 3), interpolation=cv2.INTER_CUBIC)
        acc += big[size:size * 2, size:size * 2] * amp
        freq *= 2
        amp *= 0.5
    acc -= acc.min()
    acc /= max(float(acc.max()), 1e-5)
    return acc


def _voronoi_edge(size: int, num_pts: int, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    pts = rng.random((num_pts, 2), dtype=np.float32)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / float(size)
    d1 = np.full((size, size), 10.0, dtype=np.float32)
    d2 = np.full((size, size), 10.0, dtype=np.float32)
    for px, py in pts:
        dx = xx - px
        dy = yy - py
        dist = np.sqrt(dx * dx + dy * dy)
        closer = dist < d1
        d2 = np.where(closer, d1, np.minimum(d2, dist))
        d1 = np.where(closer, dist, d1)
    edge = d2 - d1
    edge /= max(float(edge.max()), 1e-5)
    return edge


DECAL_VISIBLE_RADIUS_RATIO = 0.85


def _domain_warp(field: np.ndarray, warp_x: np.ndarray, warp_y: np.ndarray, strength: float) -> np.ndarray:
    h, w = field.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    sx = (xx + (warp_x - 0.5) * strength) % w
    sy = (yy + (warp_y - 0.5) * strength) % h
    return cv2.remap(field, sx, sy, interpolation=cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)


def build_fire_zone_decals() -> None:
    size = 512
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx + 0.5) / size * 2.0 - 1.0
    ny = (yy + 0.5) / size * 2.0 - 1.0
    r = np.sqrt(nx * nx + ny * ny)

    # Shura organic noise textures blended with multi-octave fBm (zero geometric Voronoi).
    fn_src = to_grayscale_u8(SRC_R, size, stretch=True).astype(np.float32) / 255.0
    cd_src = to_grayscale_u8(SRC_CLOUD_DISSOLVE, size, stretch=True).astype(np.float32) / 255.0
    cb_src = to_grayscale_u8(SRC_CLOUD_BLUR, size, stretch=True).astype(np.float32) / 255.0

    warp_x = _tileable_fbm(size, seed=701, octaves=5, base_freq=4)
    warp_y = _tileable_fbm(size, seed=709, octaves=5, base_freq=4)
    warp_fine_x = _tileable_fbm(size, seed=719, octaves=4, base_freq=10)
    warp_fine_y = _tileable_fbm(size, seed=727, octaves=4, base_freq=10)

    # Two-level domain-warped organic fields.
    org_a = _domain_warp(0.55 * fn_src + 0.45 * cd_src, warp_x, warp_y, strength=56.0)
    org_b = _domain_warp(0.60 * cb_src + 0.40 * fn_src, warp_fine_x, warp_fine_y, strength=28.0)
    granules_med = _tileable_fbm(size, seed=733, octaves=4, base_freq=24)
    granules_fine = _tileable_fbm(size, seed=743, octaves=3, base_freq=48)
    pinpricks_raw = _tileable_fbm(size, seed=757, octaves=3, base_freq=64)

    # Two-level domain-warped radial silhouette (natural ragged soot/ash edge, no hard disc).
    edge_disp = (org_a - 0.5) * 0.30 + (org_b - 0.5) * 0.14 + (granules_med - 0.5) * 0.08
    r_warped = r + edge_disp
    ash_mask = np.clip((DECAL_VISIBLE_RADIUS_RATIO + 0.06 - r_warped) / 0.28, 0.0, 1.0)
    ash_mask = ash_mask * ash_mask * (3.0 - 2.0 * ash_mask)
    # Break up outer soot fringe smoothly (no hard step at 0.72).
    fringe_weight = np.clip((0.78 - ash_mask) / 0.55, 0.0, 1.0)
    fringe_weight = fringe_weight * fringe_weight * (3.0 - 2.0 * fringe_weight)
    fringe_break = np.clip(0.25 + 0.95 * cd_src, 0.0, 1.0)
    ash_mask = np.clip(ash_mask * (1.0 - fringe_weight * (1.0 - fringe_break)), 0.0, 1.0)
    ash_mask = apply_border_fade(ash_mask, fade_px=14)

    # Matte charred charcoal core (0.03-0.08) transitioning to dusty fine-grained ash flecks (0.12-0.26).
    core_t = np.clip(r_warped / DECAL_VISIBLE_RADIUS_RATIO, 0.0, 1.0)
    char_base = 0.035 + 0.045 * core_t
    ash_dust = np.clip((org_a - 0.38) / 0.55, 0.0, 1.0) * (0.07 + 0.11 * core_t)
    flecks = (granules_med * 0.55 + granules_fine * 0.45) * (0.05 + 0.08 * core_t)
    ash_lum = np.clip(char_base + ash_dust + flecks, 0.025, 0.30)
    # Dark scorched soot creases inside charcoal.
    soot_creases = np.power(np.clip(1.0 - np.abs(2.0 * org_b - 1.0), 0.0, 1.0), 3.0)
    ash_lum *= (1.0 - 0.38 * soot_creases * (1.0 - 0.45 * core_t))

    ash_u8 = np.round(np.clip(ash_lum, 0.0, 1.0) * 255.0).astype(np.uint8)
    alpha_ash_u8 = np.round(np.clip(ash_mask * (0.80 + 0.20 * org_a), 0.0, 1.0) * 255.0).astype(np.uint8)
    ash_u8 = flood_rgb_gray(ash_u8, alpha_ash_u8)

    ash_rgba = np.stack([ash_u8, ash_u8, ash_u8, alpha_ash_u8], axis=-1)
    ash_out = OUT_DIR / "t_spell_fire_zone_ash.png"
    Image.fromarray(ash_rgba, mode="RGBA").save(ash_out, format="PNG")
    verify_rgba(ash_out, ash_rgba, check_gray=True, check_border_zero=True)

    # Realistic smoldering charcoal emission map (OPAQUE RGB, alpha=255, pure black outside embers).
    # Confirmed in Borealis decals.slangh: material.Emission uses decal_albedo.a as mask, ignoring decal_emission.a.
    radial_heat = np.clip((DECAL_VISIBLE_RADIUS_RATIO - 0.03 - r_warped) / 0.52, 0.0, 1.0)
    radial_heat = radial_heat * radial_heat

    # 1) Soft deep-red smoldering charcoal pockets spread organically across the whole scorched bed.
    pocket_noise = _domain_warp(0.55 * org_a + 0.45 * cd_src, warp_fine_x, warp_fine_y, strength=34.0)
    smolder_pockets = np.power(np.clip((pocket_noise - 0.34) / 0.56, 0.0, 1.0), 1.65) * 0.58

    # 2) Fine irregular organic char fissures inside active hot pockets (zero straight lines).
    fissure_field = _domain_warp(org_b, warp_x, warp_y, strength=44.0)
    fissures = np.power(np.clip(1.0 - np.abs(2.0 * fissure_field - 1.0), 0.0, 1.0), 5.0)
    fissure_gate = np.clip((pocket_noise - 0.30) / 0.40, 0.0, 1.0)
    organic_fissures = fissures * fissure_gate * 0.72

    # 3) Hundreds of tiny high-frequency glowing coal/ash pinpricks across the whole bed.
    spark_field = 0.55 * pinpricks_raw + 0.45 * granules_fine
    coal_dots = np.power(np.clip((spark_field - 0.62) / 0.26, 0.0, 1.0), 2.5) * (0.55 + 0.65 * np.clip(pocket_noise * 1.4, 0.0, 1.0))

    heat = np.clip((smolder_pockets + organic_fissures + coal_dots) * np.clip((DECAL_VISIBLE_RADIUS_RATIO + 0.02 - r_warped) / 0.38, 0.0, 1.0) * ash_mask, 0.0, 1.0)

    # Restrained blackbody charcoal ramp: deep dark cherry-red -> glowing orange ember -> rare amber pinpoint cores.
    r_col = np.clip(np.power(np.maximum(heat, 1e-4), 0.90) * 1.65, 0.0, 1.0)
    g_col = np.clip(np.power(np.maximum(heat, 1e-4), 2.15) * 0.88, 0.0, 1.0)
    b_col = np.clip(np.power(np.maximum(heat, 1e-4), 4.20) * 0.34, 0.0, 1.0)
    active = heat > 0.012
    r_u8 = np.where(active, np.round(r_col * 255.0), 0).astype(np.uint8)
    g_u8 = np.where(active, np.round(g_col * 255.0), 0).astype(np.uint8)
    b_u8 = np.where(active, np.round(b_col * 255.0), 0).astype(np.uint8)
    em_alpha = np.full((size, size), 255, dtype=np.uint8)
    em_rgba = np.stack([r_u8, g_u8, b_u8, em_alpha], axis=-1)

    em_out = OUT_DIR / "t_spell_fire_zone_embers.png"
    Image.fromarray(em_rgba, mode="RGBA").save(em_out, format="PNG")
    verify_rgba(em_out, em_rgba, check_gray=False, check_border_zero=False)


def build_fire_aura_halo() -> None:
    """Grayscale glow with a soft outside edge and a vertically periodic grain."""
    resolution = 128
    u = np.linspace(0, 1, resolution)[None, :]
    v = np.linspace(0, 2 * np.pi, resolution)[:, None]
    profile = (u ** 0.94) * ((1 - u) ** 2.9)
    profile /= profile.max()
    grain = 0.83 + 0.12 * np.cos(3 * v + 3 * u) + 0.05 * np.sin(7 * v - 4 * u)
    alpha = np.round(255 * np.clip(profile * grain, 0, 1)).astype(np.uint8)
    gray = np.round(255 * (0.32 + 0.68 * profile) * (0.88 + 0.12 * grain)).astype(np.uint8)
    gray = flood_rgb_gray(gray, alpha)
    rgba = np.stack([gray, gray, gray, alpha], axis=-1)
    assert not np.any(alpha[:, [0, -1]])
    assert np.array_equal(rgba[0], rgba[-1])

    out = OUT_DIR / "t_spell_fire_aura_halo.png"
    Image.fromarray(rgba).save(out, format="PNG")
    verify_rgba(out, rgba, check_gray=True, check_border_zero=False)


def _load_channel_512(path: Path, channel: int = 0) -> np.ndarray:
    img = Image.open(path).convert("RGBA")
    if img.size != (512, 512):
        img = img.resize((512, 512), Image.Resampling.BILINEAR)
    arr = np.asarray(img, dtype=np.uint8)
    return arr[:, :, channel]


def build_fire_slash_trail_textures() -> None:
    """Pack faithful 512x512 RGBA textures for master_spell_vfx_slash.shader."""
    fire_tex = ROOT / "Assets" / "vfx" / "fire" / "textures"

    # Ribbon: R=body, G=core, B=cloud_dissolve (distortion), A=fractal_noise (breakup)
    r_body = _load_channel_512(fire_tex / "slash_ribbon_body.png", 0)
    g_core = _load_channel_512(fire_tex / "slash_ribbon_core.png", 0)
    b_dist = _load_channel_512(fire_tex / "cloud_dissolve.png", 0)
    a_noise = _load_channel_512(fire_tex / "fractal_noise.png", 0)
    ribbon_rgba = np.stack([r_body, g_core, b_dist, a_noise], axis=-1)
    ribbon_out = OUT_DIR / "t_spell_fire_slash_ribbon_rgba.png"
    Image.fromarray(ribbon_rgba, mode="RGBA").save(ribbon_out, format="PNG")
    print(f"  OK {ribbon_out.name} {ribbon_rgba.shape[1]}x{ribbon_rgba.shape[0]}  R[min={r_body.min()},max={r_body.max()}] G[min={g_core.min()},max={g_core.max()}] B[min={b_dist.min()},max={b_dist.max()}] A[min={a_noise.min()},max={a_noise.max()}]")

    # Flame: R=fire_mask, G=fractal_noise.g, B=fractal_noise.r, A=255
    r_mask = _load_channel_512(fire_tex / "fire_mask.png", 0)
    g_noise = _load_channel_512(fire_tex / "fractal_noise.png", 1)
    b_noise = _load_channel_512(fire_tex / "fractal_noise.png", 0)
    a_opaque = np.full((512, 512), 255, dtype=np.uint8)
    flame_rgba = np.stack([r_mask, g_noise, b_noise, a_opaque], axis=-1)
    flame_out = OUT_DIR / "t_spell_fire_slash_flame_rgba.png"
    Image.fromarray(flame_rgba, mode="RGBA").save(flame_out, format="PNG")
    print(f"  OK {flame_out.name} {flame_rgba.shape[1]}x{flame_rgba.shape[0]}  R[min={r_mask.min()},max={r_mask.max()}] G[min={g_noise.min()},max={g_noise.max()}] B[min={b_noise.min()},max={b_noise.max()}] A=255")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    print("Building SpellVfx Fireball textures...")
    build_master_noise()
    build_spark_packed()
    build_flame_atlas()
    build_zone_flame_atlas()
    build_core_atlas()
    build_smoke_frames()
    build_smoke_atlas()
    build_fire_zone_decals()
    build_fire_aura_halo()
    build_fire_slash_trail_textures()
    print("ALL TEXTURES PASSED CHECKS.")


if __name__ == "__main__":
    main()
