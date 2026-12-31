"""Extract strict-grayscale RGBA flipbooks for SpellVfx Fire Flames & Smoke from Shura assets.

Outputs (each 16 frames x 128x128 = 512x512 total texture sheet budget per Charter §6):
  1) Assets/spell_vfx/textures/flames/t_spell_flame_00..15.png
     Source: Assets/vfx/fire/textures/grdbasefire2.png (2048x2048, 8x8 atlas, impact-flame & ky-hit-shura-fire-dust)
  2) Assets/spell_vfx/textures/smoke/t_spell_smoke_00..15.png
     Source: Assets/vfx/fire/textures/smoke-rise-1b.exr (2048x2048, 8x8 atlas, fireball-smoke & ky-hit-shura-smoke)

Strict Charter §6 compliance:
  - Pure grayscale RGB (R == G == B) — color injected in HDR by Particle/Material.
  - Organic silhouette carried in Alpha channel.
  - RGB flooding on all alpha==0 pixels to prevent bilinear dark/grey fringes.
"""

import os
os.environ.setdefault("OPENCV_IO_ENABLE_OPENEXR", "1")

from pathlib import Path
import cv2
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
FLAME_SRC = ROOT / "Assets" / "vfx" / "fire" / "textures" / "grdbasefire2.png"
SMOKE_SRC = ROOT / "Assets" / "vfx" / "fire" / "textures" / "smoke-rise-1b.exr"

FLAME_OUT = ROOT / "Assets" / "spell_vfx" / "textures" / "flames"
SMOKE_OUT = ROOT / "Assets" / "spell_vfx" / "textures" / "smoke"

GRID = 8
TOTAL_CELLS = GRID * GRID
OUT_FRAMES = 16
FRAME_SIZE = 128


def _flood_rgb_gray(gray: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    """Fast RGB flooding for single-channel grayscale stored in RGB."""
    out = gray.copy()
    zero = alpha == 0
    if not np.any(zero):
        return out
    valid = ~zero
    if not np.any(valid):
        out[:] = 255
        return out
    h, w = alpha.shape
    for _ in range(max(h, w)):
        if np.all(valid):
            break
        acc = np.zeros((h, w), dtype=np.float32)
        cnt = np.zeros((h, w), dtype=np.float32)
        new_valid = np.zeros_like(valid)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dx == 0 and dy == 0:
                    continue
                nv = np.roll(np.roll(valid, dy, axis=0), dx, axis=1)
                ng = np.roll(np.roll(out, dy, axis=0), dx, axis=1).astype(np.float32)
                take = (~valid) & nv
                acc[take] += ng[take]
                cnt[take] += 1.0
                new_valid |= take
        fill = new_valid & (cnt > 0)
        out[fill] = np.round(acc[fill] / cnt[fill]).astype(np.uint8)
        valid |= fill
    return out


def _build_flame_frames() -> None:
    FLAME_OUT.mkdir(parents=True, exist_ok=True)
    atlas = np.asarray(Image.open(FLAME_SRC).convert("RGBA"), dtype=np.float32)
    h, w, _ = atlas.shape
    cw, ch = w // GRID, h // GRID

    indices = np.linspace(0, TOTAL_CELLS - 1, OUT_FRAMES).round().astype(int)
    a_means = []
    for out_i, cell_i in enumerate(indices):
        gx, gy = cell_i % GRID, cell_i // GRID
        tile = atlas[gy * ch:(gy + 1) * ch, gx * cw:(gx + 1) * cw]
        tile_u8 = np.clip(tile, 0, 255).astype(np.uint8)
        tile_rs = np.asarray(
            Image.fromarray(tile_u8, mode="RGBA").resize((FRAME_SIZE, FRAME_SIZE), Image.Resampling.LANCZOS),
            dtype=np.float32,
        )

        # Perceived luminance normalized cleanly for HDR tinting (core=1.0 -> rim=0.25)
        lum = 0.2126 * tile_rs[:, :, 0] + 0.7152 * tile_rs[:, :, 1] + 0.7152 * 0.0 + 0.0722 * tile_rs[:, :, 2]
        alpha_f = np.clip(tile_rs[:, :, 3] / 255.0, 0.0, 1.0)

        # Soft border fade to guarantee border_max_alpha == 0
        yy, xx = np.mgrid[0:FRAME_SIZE, 0:FRAME_SIZE]
        edge = np.minimum.reduce([xx, yy, (FRAME_SIZE - 1) - xx, (FRAME_SIZE - 1) - yy]).astype(np.float32)
        border_mask = np.clip(edge / 6.0, 0.0, 1.0)
        alpha_f *= border_mask

        # Brighten core luminance slightly while keeping pure grayscale (R == G == B)
        lum_norm = np.clip(lum / 220.0, 0.0, 1.0)
        gray_f = np.clip(0.28 + 0.72 * (lum_norm ** 0.75), 0.0, 1.0)

        alpha_u8 = np.round(alpha_f * 255.0).astype(np.uint8)
        gray_u8 = np.round(gray_f * 255.0).astype(np.uint8)
        gray_u8 = _flood_rgb_gray(gray_u8, alpha_u8)

        rgba = np.stack([gray_u8, gray_u8, gray_u8, alpha_u8], axis=-1)
        Image.fromarray(rgba, mode="RGBA").save(FLAME_OUT / f"t_spell_flame_{out_i:02d}.png", format="PNG")
        a_means.append(float(alpha_u8.mean()))

    print(f"Flames saved: {OUT_FRAMES} frames ({FRAME_SIZE}x{FRAME_SIZE} RGBA) -> {FLAME_OUT}")
    print(f"  alpha mean range: {min(a_means):.2f} .. {max(a_means):.2f}, R==G==B enforced, RGB-flooded")


def _build_smoke_frames() -> None:
    SMOKE_OUT.mkdir(parents=True, exist_ok=True)
    exr = cv2.imread(str(SMOKE_SRC), cv2.IMREAD_UNCHANGED)
    if exr is None:
        raise RuntimeError(f"Failed to read {SMOKE_SRC}")
    # OpenCV loads BGR float32
    lum_full = 0.0722 * exr[:, :, 0] + 0.7152 * exr[:, :, 1] + 0.2126 * exr[:, :, 2]
    lum_full = np.clip(lum_full, 0.0, None)
    h, w = lum_full.shape
    cw, ch = w // GRID, h // GRID

    indices = np.linspace(0, TOTAL_CELLS - 1, OUT_FRAMES).round().astype(int)
    a_means = []
    # Matches cascade_fireball_sprite.shader exponential optical density (g_flSmokeDensity = 4.0)
    # boosted slightly for 8-bit linear storage since max source value is ~0.137.
    peak = float(np.percentile(lum_full[lum_full > 1e-4], 99.5)) if np.any(lum_full > 1e-4) else 0.12
    for out_i, cell_i in enumerate(indices):
        gx, gy = cell_i % GRID, cell_i // GRID
        tile = lum_full[gy * ch:(gy + 1) * ch, gx * cw:(gx + 1) * cw]
        tile_rs = cv2.resize(tile, (FRAME_SIZE, FRAME_SIZE), interpolation=cv2.INTER_AREA)

        # Normalized optical density into alpha channel (smooth billowy smoke)
        norm_d = np.clip(tile_rs / max(peak, 1e-4), 0.0, 2.0)
        alpha_f = 1.0 - np.exp(-norm_d * 1.9)

        yy, xx = np.mgrid[0:FRAME_SIZE, 0:FRAME_SIZE]
        edge = np.minimum.reduce([xx, yy, (FRAME_SIZE - 1) - xx, (FRAME_SIZE - 1) - yy]).astype(np.float32)
        border_mask = np.clip(edge / 8.0, 0.0, 1.0)
        alpha_f *= border_mask

        # Neutral grayscale smoke albedo (brighter crests -> darker dense pockets)
        gray_f = np.clip(0.32 + 0.58 * np.clip(norm_d, 0.0, 1.0), 0.0, 1.0)

        alpha_u8 = np.round(np.clip(alpha_f, 0.0, 1.0) * 255.0).astype(np.uint8)
        gray_u8 = np.round(gray_f * 255.0).astype(np.uint8)
        gray_u8 = _flood_rgb_gray(gray_u8, alpha_u8)

        rgba = np.stack([gray_u8, gray_u8, gray_u8, alpha_u8], axis=-1)
        Image.fromarray(rgba, mode="RGBA").save(SMOKE_OUT / f"t_spell_smoke_{out_i:02d}.png", format="PNG")
        a_means.append(float(alpha_u8.mean()))

    print(f"Smoke saved: {OUT_FRAMES} frames ({FRAME_SIZE}x{FRAME_SIZE} RGBA) -> {SMOKE_OUT}")
    print(f"  source peak (p99.5)={peak:.4f}, alpha mean range: {min(a_means):.2f} .. {max(a_means):.2f}, R==G==B enforced")


if __name__ == "__main__":
    _build_flame_frames()
    _build_smoke_frames()
