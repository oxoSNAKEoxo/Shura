"""Generate the 512x512 seamless RGBA grayscale master noise/mask texture
for MasterSpellVfxCutout (Borealis 80/20 Spell VFX foundation).

Channels:
  R: Soft organic tileable fBm value noise (Fire, Water swirls, Corruption wisps)
  G: Tileable Voronoi F2-F1 cellular/fracture veins (Lightning, Corruption veins, cracks)
  B: Tileable directional anisotropic streaks along V (Water flow, Lightning, Dash, trails)
  A: Tileable sharp geometric/faceted angular mask (Mana brut / Arcane, dry cutouts)

RGB Flooding:
  Any pixel with A == 0 is flooded with the nearest non-zero-alpha RGB value so
  bilinear filtering never introduces dark/gray fringes.
"""

from pathlib import Path
import numpy as np
from PIL import Image


SIZE = 512
SEED = 20261224
OUTPUT_PATH = Path(__file__).resolve().parents[2] / "Assets" / "spell_vfx" / "textures" / "t_spell_vfx_master_noise_rgba.png"


def _smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _normalize01(arr: np.ndarray) -> np.ndarray:
    lo = float(arr.min())
    hi = float(arr.max())
    if hi - lo < 1e-8:
        return np.zeros_like(arr, dtype=np.float32)
    return ((arr - lo) / (hi - lo)).astype(np.float32)


def _tileable_value_noise(size: int, freq_x: int, freq_y: int, rng: np.random.Generator) -> np.ndarray:
    grid = rng.random((freq_y, freq_x), dtype=np.float32)
    y = (np.arange(size, dtype=np.float32) / size) * freq_y
    x = (np.arange(size, dtype=np.float32) / size) * freq_x

    y0 = np.floor(y).astype(np.int32) % freq_y
    x0 = np.floor(x).astype(np.int32) % freq_x
    y1 = (y0 + 1) % freq_y
    x1 = (x0 + 1) % freq_x

    fy = y - np.floor(y)
    fx = x - np.floor(x)
    # Quintic fade for C2 continuity
    sy = fy * fy * fy * (fy * (fy * 6.0 - 15.0) + 10.0)
    sx = fx * fx * fx * (fx * (fx * 6.0 - 15.0) + 10.0)

    n00 = grid[y0[:, None], x0[None, :]]
    n10 = grid[y0[:, None], x1[None, :]]
    n01 = grid[y1[:, None], x0[None, :]]
    n11 = grid[y1[:, None], x1[None, :]]

    nx0 = n00 * (1.0 - sx[None, :]) + n10 * sx[None, :]
    nx1 = n01 * (1.0 - sx[None, :]) + n11 * sx[None, :]
    return nx0 * (1.0 - sy[:, None]) + nx1 * sy[:, None]


def build_channel_r_fbm(size: int, rng: np.random.Generator) -> np.ndarray:
    """Soft organic tileable fBm noise."""
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 0.5
    total_amp = 0.0
    for freq in (4, 8, 16, 32, 64):
        acc += _tileable_value_noise(size, freq, freq, rng) * amp
        total_amp += amp
        amp *= 0.5
    acc = _normalize01(acc / total_amp)
    # Gentle S-curve so organic wisps have usable midtones and contrast
    return _smoothstep(0.08, 0.92, acc)


def build_channel_g_voronoi_fracture(size: int, rng: np.random.Generator, num_cells: int = 40) -> np.ndarray:
    """Tileable Voronoi F2-F1 inverted so fracture veins are bright and crisp."""
    px = rng.random(num_cells, dtype=np.float32)
    py = rng.random(num_cells, dtype=np.float32)

    coords = np.arange(size, dtype=np.float32) / size
    gx, gy = np.meshgrid(coords, coords)

    f1 = np.full((size, size), 1e9, dtype=np.float32)
    f2 = np.full((size, size), 1e9, dtype=np.float32)

    for i in range(num_cells):
        dx = np.abs(gx - px[i])
        dx = np.minimum(dx, 1.0 - dx)
        dy = np.abs(gy - py[i])
        dy = np.minimum(dy, 1.0 - dy)
        d = np.sqrt(dx * dx + dy * dy)

        less1 = d < f1
        f2 = np.where(less1, f1, np.minimum(f2, d))
        f1 = np.where(less1, d, f1)

    edge_dist = f2 - f1
    # Normalize and invert so veins peak at 1.0
    edge_norm = _normalize01(edge_dist)
    # Crisp main cracks + subtle secondary high-frequency Voronoi web
    main_veins = 1.0 - _smoothstep(0.0, 0.22, edge_norm)

    # Secondary smaller cells for richer fractures
    num_small = 96
    spx = rng.random(num_small, dtype=np.float32)
    spy = rng.random(num_small, dtype=np.float32)
    sf1 = np.full((size, size), 1e9, dtype=np.float32)
    sf2 = np.full((size, size), 1e9, dtype=np.float32)
    for i in range(num_small):
        dx = np.abs(gx - spx[i])
        dx = np.minimum(dx, 1.0 - dx)
        dy = np.abs(gy - spy[i])
        dy = np.minimum(dy, 1.0 - dy)
        d = np.sqrt(dx * dx + dy * dy)
        less1 = d < sf1
        sf2 = np.where(less1, sf1, np.minimum(sf2, d))
        sf1 = np.where(less1, d, sf1)

    small_veins = 1.0 - _smoothstep(0.0, 0.26, _normalize01(sf2 - sf1))
    combined = np.maximum(main_veins, small_veins * 0.55)
    return _normalize01(combined)


def build_channel_b_streaks(size: int, rng: np.random.Generator) -> np.ndarray:
    """Tileable directional anisotropic streaks stretched along V."""
    acc = np.zeros((size, size), dtype=np.float32)
    octaves = [
        (12, 2, 0.45),
        (24, 3, 0.30),
        (48, 6, 0.17),
        (96, 12, 0.08),
    ]
    for fx, fy, w in octaves:
        acc += _tileable_value_noise(size, fx, fy, rng) * w
    acc = _normalize01(acc)
    # Sharpen directional strands slightly while keeping smooth gradients
    return np.power(_smoothstep(0.12, 0.88, acc), 1.15).astype(np.float32)


def build_channel_a_geometric(size: int, rng: np.random.Generator) -> np.ndarray:
    """Tileable sharp geometric / faceted angular mask for Mana brut / Arcane."""
    coords = np.arange(size, dtype=np.float32) / size
    gx, gy = np.meshgrid(coords, coords)

    # Combine periodic angular diamond / chevron lattices for seamless sharp facets
    p = np.zeros((size, size), dtype=np.float32)
    layer_specs = [
        (3, 3, 0.0, 0.45),
        (6, 6, 0.5, 0.30),
        (12, 6, 0.25, 0.15),
        (6, 12, 0.75, 0.10),
    ]
    for fx, fy, phase, weight in layer_specs:
        # Seamless triangle waves in [0, 1]
        tx = np.abs(2.0 * ((gx * fx + phase) % 1.0) - 1.0)
        ty = np.abs(2.0 * ((gy * fy + phase) % 1.0) - 1.0)
        diamond = 1.0 - np.maximum(tx + ty - 0.5, 0.0)
        p += np.clip(diamond, 0.0, 1.0) * weight

    # Add subtle angular jitter from low-frequency tileable noise so shapes feel arcane, not pure checkerboard
    jitter = _tileable_value_noise(size, 4, 4, rng) - 0.5
    faceted = _normalize01(p + jitter * 0.22)
    # High-contrast crisp edges while keeping nonzero interior range for Erosion sweeps
    crisp = _smoothstep(0.28, 0.56, faceted)
    return np.clip(crisp * 0.85 + faceted * 0.15, 0.0, 1.0).astype(np.float32)


def flood_rgb_from_alpha(rgba: np.ndarray) -> tuple[np.ndarray, int]:
    """Flood RGB of any pixel with A == 0 using nearest non-zero-alpha pixel (toroidal BFS-free iterative dilation)."""
    alpha = rgba[:, :, 3]
    zero_mask = alpha == 0
    zero_count = int(zero_mask.sum())
    if zero_count == 0:
        return rgba, 0

    out = rgba.copy()
    valid = ~zero_mask
    # Fallback if entire alpha is zero (should never happen)
    if not np.any(valid):
        out[:, :, :3] = 128
        return out, zero_count

    # Iterative 8-neighbor wrapped dilation until all zero-alpha pixels are flooded
    for _ in range(SIZE):
        if np.all(valid):
            break
        newly_valid = np.zeros_like(valid)
        rgb_acc = np.zeros((SIZE, SIZE, 3), dtype=np.float32)
        cnt_acc = np.zeros((SIZE, SIZE), dtype=np.float32)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dx == 0 and dy == 0:
                    continue
                nv = np.roll(np.roll(valid, dy, axis=0), dx, axis=1)
                nrgb = np.roll(np.roll(out[:, :, :3], dy, axis=0), dx, axis=1).astype(np.float32)
                take = (~valid) & nv
                rgb_acc[take] += nrgb[take]
                cnt_acc[take] += 1.0
                newly_valid |= take
        fill = newly_valid & (cnt_acc > 0)
        out[:, :, :3][fill] = np.round(rgb_acc[fill] / cnt_acc[fill, None]).astype(np.uint8)
        valid |= fill

    return out, zero_count


def seam_max_diff(arr: np.ndarray) -> float:
    dx = np.abs(arr[:, 0].astype(np.float32) - arr[:, -1].astype(np.float32))
    dy = np.abs(arr[0, :].astype(np.float32) - arr[-1, :].astype(np.float32))
    return float(max(dx.max(), dy.max()))


def main() -> None:
    rng = np.random.default_rng(SEED)

    ch_r = build_channel_r_fbm(SIZE, rng)
    ch_g = build_channel_g_voronoi_fracture(SIZE, rng)
    ch_b = build_channel_b_streaks(SIZE, rng)
    ch_a = build_channel_a_geometric(SIZE, rng)

    rgba = np.stack([
        np.round(np.clip(ch_r, 0.0, 1.0) * 255.0).astype(np.uint8),
        np.round(np.clip(ch_g, 0.0, 1.0) * 255.0).astype(np.uint8),
        np.round(np.clip(ch_b, 0.0, 1.0) * 255.0).astype(np.uint8),
        np.round(np.clip(ch_a, 0.0, 1.0) * 255.0).astype(np.uint8),
    ], axis=-1)

    rgba, flooded_pixels = flood_rgb_from_alpha(rgba)

    # Assert RGB flooding guarantee: no A == 0 pixel may have all-zero unflooded RGB if valid neighbors existed
    zero_alpha = rgba[:, :, 3] == 0
    if np.any(zero_alpha):
        assert np.all(rgba[:, :, :3][zero_alpha].max(axis=1) > 0), "Unflooded dark RGB detected on A == 0 pixels!"

    OUTPUT_PATH.parent.mkdir(parents=True, exist_ok=True)
    img = Image.fromarray(rgba, mode="RGBA")
    img.save(OUTPUT_PATH, format="PNG")

    # Read back and print verification metrics
    check = Image.open(OUTPUT_PATH)
    arr = np.asarray(check)
    print(f"Saved: {OUTPUT_PATH}")
    print(f"Size: {check.size[0]}x{check.size[1]}, Mode: {check.mode}, Flooded A==0 pixels: {flooded_pixels}")
    for idx, name in enumerate(("R (fBm)", "G (Voronoi)", "B (Streaks)", "A (Geometric)")):
        c = arr[:, :, idx]
        print(
            f"  {name}: min={c.min():3d}, max={c.max():3d}, mean={c.mean():6.2f}, "
            f"std={c.std():5.2f}, seam_max_diff={seam_max_diff(c):5.1f}"
        )


if __name__ == "__main__":
    main()
