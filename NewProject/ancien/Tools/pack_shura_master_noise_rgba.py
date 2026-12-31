"""Repack Shura's real authored VFX textures into self-contained SpellVfx assets.

Outputs:
  1) Assets/spell_vfx/textures/t_spell_vfx_master_noise_rgba.png (512x512 RGBA, grayscale packed)
     R: Assets/vfx/fire/textures/fractal_noise.png            (real fractal turbulence)
     G: Assets/vfx/lightning/textures/weapon-lightning-tile.png (real jagged fractures/veins)
     B: Assets/vfx/fire/textures/weapon_fire_tile.png         (real licking directional flame/flow)
     A: Assets/vfx/fire/textures/slash_ice_pattern.png        (crisp angular cutout mask)

  2) Assets/spell_vfx/textures/t_spell_spark_mask.png (256x256 RGBA, RGB-flooded)
     Derived from Assets/vfx/fire/textures/spark_mask.png.
"""

from pathlib import Path
import numpy as np
from PIL import Image


ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets" / "spell_vfx" / "textures"

SRC_R = ROOT / "Assets" / "vfx" / "fire" / "textures" / "fractal_noise.png"
SRC_G = ROOT / "Assets" / "vfx" / "lightning" / "textures" / "weapon-lightning-tile.png"
SRC_B = ROOT / "Assets" / "vfx" / "fire" / "textures" / "weapon_fire_tile.png"
SRC_A = ROOT / "Assets" / "vfx" / "fire" / "textures" / "slash_ice_pattern.png"
SRC_SPARK = ROOT / "Assets" / "vfx" / "fire" / "textures" / "spark_mask.png"
SRC_FIRE_MASK = ROOT / "Assets" / "vfx" / "fire" / "textures" / "fire_mask.png"
SRC_CLOUD_BLUR = ROOT / "Assets" / "vfx" / "fire" / "textures" / "cloud_blur.png"
SRC_EXPLOSION_CORE_ATLAS = ROOT / "Assets" / "vfx" / "fire" / "impact-hit" / "textures" / "T_ky_dust02uni_4x4.png"
EMBER_DIR = OUT_DIR / "embers"

MASTER_SIZE = 512
SPARK_SIZE = 256
EMBER_SIZE = 256
EMBER_FRAMES = 16


def _to_grayscale_u8(path: Path, target_size: int) -> np.ndarray:
    im = Image.open(path).convert("RGBA")
    if im.size != (target_size, target_size):
        im = im.resize((target_size, target_size), Image.Resampling.LANCZOS)
    arr = np.asarray(im, dtype=np.float32)
    # Perceived luminance from RGB
    lum = 0.2126 * arr[:, :, 0] + 0.7152 * arr[:, :, 1] + 0.0722 * arr[:, :, 2]
    # Preserve full usable contrast across [0, 255]
    lo = float(np.percentile(lum, 1.0))
    hi = float(np.percentile(lum, 99.5))
    if hi - lo > 1.0:
        lum = np.clip((lum - lo) / (hi - lo), 0.0, 1.0) * 255.0
    else:
        lum = np.clip(lum, 0.0, 255.0)
    return np.round(lum).astype(np.uint8)


def _flood_rgb(rgba: np.ndarray) -> tuple[np.ndarray, int]:
    alpha = rgba[:, :, 3]
    zero_mask = alpha == 0
    zero_count = int(zero_mask.sum())
    if zero_count == 0:
        return rgba, 0

    h, w = alpha.shape
    out = rgba.copy()
    valid = ~zero_mask
    if not np.any(valid):
        out[:, :, :3] = 255
        return out, zero_count

    for _ in range(max(h, w)):
        if np.all(valid):
            break
        newly_valid = np.zeros_like(valid)
        rgb_acc = np.zeros((h, w, 3), dtype=np.float32)
        cnt_acc = np.zeros((h, w), dtype=np.float32)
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


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    ch_r = _to_grayscale_u8(SRC_R, MASTER_SIZE)
    ch_g = _to_grayscale_u8(SRC_G, MASTER_SIZE)
    ch_b = _to_grayscale_u8(SRC_B, MASTER_SIZE)
    ch_a = _to_grayscale_u8(SRC_A, MASTER_SIZE)

    # Keep alpha channel nonzero (min 1) on the packed data texture so bilinear sampling
    # never triggers RGB flooding overwrite of R/G/B noise data while keeping full dynamic range.
    ch_a_safe = np.maximum(ch_a, 1)
    master = np.stack([ch_r, ch_g, ch_b, ch_a_safe], axis=-1)
    master_path = OUT_DIR / "t_spell_vfx_master_noise_rgba.png"
    Image.fromarray(master, mode="RGBA").save(master_path, format="PNG")

    print(f"Saved: {master_path} ({MASTER_SIZE}x{MASTER_SIZE} RGBA)")
    for idx, label in enumerate(("R (fractal_noise)", "G (lightning_tile)", "B (weapon_fire_tile)", "A (slash_ice_pattern)")):
        c = master[:, :, idx]
        print(f"  {label}: min={c.min():3d}, max={c.max():3d}, mean={c.mean():6.2f}, std={c.std():5.2f}")

    spark_im = Image.open(SRC_SPARK).convert("RGBA")
    if spark_im.size != (SPARK_SIZE, SPARK_SIZE):
        spark_im = spark_im.resize((SPARK_SIZE, SPARK_SIZE), Image.Resampling.LANCZOS)
    spark_arr = np.asarray(spark_im, dtype=np.uint8)
    spark_arr, flooded = _flood_rgb(spark_arr)
    spark_path = OUT_DIR / "t_spell_spark_mask.png"
    Image.fromarray(spark_arr, mode="RGBA").save(spark_path, format="PNG")
    print(f"Saved: {spark_path} ({SPARK_SIZE}x{SPARK_SIZE} RGBA, flooded={flooded})")

    bake_single_aura_ember_shape()
    bake_braise_distorted_flipbook()
    bake_spark_streak_grayscale()
    bake_shura_ember_frames()


def bake_spark_streak_grayscale() -> None:
    """Bake a crisp 64x256 RGBA grayscale spark streak aligned with +Y (FaceVelocity axis).
    Derived from Shura's spark_mask.png feel: razor-sharp needle core, hot leading tip,
    tapered glowing tail, strict grayscale (R == G == B), border_max == 0.
    """
    w, h = 64, 256
    xs = (np.arange(w, dtype=np.float32) + 0.5) / float(w) * 2.0 - 1.0  # [-1, 1]
    ys = (np.arange(h, dtype=np.float32) + 0.5) / float(h) * 2.0 - 1.0  # [-1, 1], -1 = top/head
    gx, gy = np.meshgrid(xs, ys)

    # Smooth longitudinal taper: bright rounded head near gy=-0.35, long needle tail toward gy=+0.95
    y_norm = (gy + 1.0) * 0.5  # 0 at head (top), 1 at tail (bottom)
    head_fade = np.clip(y_norm / 0.14, 0.0, 1.0)
    tail_fade = np.clip((1.0 - y_norm) / 0.86, 0.0, 1.0)
    length_env = np.power(head_fade, 0.65) * np.power(tail_fade, 1.35)

    # Width narrows smoothly down the tail for a razor-thin needle spark
    half_width = 0.24 + 0.34 * np.power(tail_fade, 0.8)
    dx = gx / np.maximum(half_width, 1e-4)
    radial = np.exp(-(dx * dx) * 3.4)

    # Combine sharp inner pin + tight glowing body
    inner = np.exp(-(dx * dx) * 14.0)
    alpha = np.clip((radial * 0.65 + inner * 0.60) * length_env, 0.0, 1.0)
    peak = float(alpha.max())
    if peak > 1e-5:
        alpha = alpha / peak

    # Strict border zeroing
    alpha[0, :] = 0.0
    alpha[-1, :] = 0.0
    alpha[:, 0] = 0.0
    alpha[:, -1] = 0.0

    # Strict grayscale luminance (hot white core 1.0 -> cooler rim 0.28)
    lum = np.clip(0.28 + 0.72 * np.clip(inner * length_env * 1.15, 0.0, 1.0), 0.28, 1.0)
    lum_u8 = np.round(lum * 255.0).astype(np.uint8)
    alpha_u8 = np.round(alpha * 255.0).astype(np.uint8)

    rgba = np.empty((h, w, 4), dtype=np.uint8)
    rgba[:, :, 0] = lum_u8
    rgba[:, :, 1] = lum_u8
    rgba[:, :, 2] = lum_u8
    rgba[:, :, 3] = alpha_u8

    out_path = OUT_DIR / "t_spell_spark_streak.png"
    Image.fromarray(rgba, mode="RGBA").save(out_path, format="PNG")
    bmax = int(max(alpha_u8[0, :].max(), alpha_u8[-1, :].max(), alpha_u8[:, 0].max(), alpha_u8[:, -1].max()))
    print(f"Saved: {out_path} ({w}x{h} RGBA, max={alpha_u8.max()}, mean={alpha_u8.mean():.2f}, border_max={bmax}, R==G==B)")


def bake_braise_distorted_flipbook() -> None:
    """Bake 16 individual 128x128 RGBA grayscale frames (4x4 = 512x512 total)
    sliced directly from ExplosionCore's T_ky_dust02uni_4x4.png atlas modulated by cloud_blur.png.
    - 1 particle = 1 individual diffuse ember (no 7-wisp cluster packing).
    - 100% STRICT GRAYSCALE (R == G == B): luminance carries core-to-rim heat (1.0 -> 0.24)
      so HDR orange-amber tint in ClientVfxSystem produces yellow-white core + orange-red rim.
    - border_max == 0 guaranteed on every frame.
    """
    braise_dir = OUT_DIR / "braise"
    braise_dir.mkdir(parents=True, exist_ok=True)

    atlas_im = Image.open(SRC_EXPLOSION_CORE_ATLAS).convert("RGBA")
    cloud_im = Image.open(SRC_CLOUD_BLUR).convert("RGBA").resize((128, 128), Image.Resampling.LANCZOS)
    atlas_arr = np.asarray(atlas_im, dtype=np.float32) / 255.0
    cloud_arr = np.asarray(cloud_im, dtype=np.float32) / 255.0

    ah, aw, _ = atlas_arr.shape
    cell_h, cell_w = ah // 4, aw // 4
    cloud_r = cloud_arr[:, :, 0]
    cloud_g = cloud_arr[:, :, 1]

    size = 128
    coords = (np.arange(size, dtype=np.float32) + 0.5) / float(size)
    gx, gy = np.meshgrid(coords, coords)
    ox = gx * 2.0 - 1.0
    oy = gy * 2.0 - 1.0
    core_signal = np.clip(1.0 - (ox * ox + oy * oy), 0.0, 1.0)
    edge = np.power(core_signal, 0.70)

    for idx in range(16):
        row = idx // 4
        col = idx % 4
        cell = atlas_arr[row * cell_h:(row + 1) * cell_h, col * cell_w:(col + 1) * cell_w, 0]
        cell_im = Image.fromarray(np.round(np.clip(cell, 0.0, 1.0) * 255.0).astype(np.uint8), mode="L")
        cell_im = cell_im.resize((size, size), Image.Resampling.LANCZOS)
        dust = np.asarray(cell_im, dtype=np.float32) / 255.0

        # Normalize cell softly so every frame stays crisp and readable
        peak = float(dust.max())
        if peak > 0.02:
            dust = np.clip(dust / peak, 0.0, 1.0)

        # Modulate with scrolling cloud_blur pattern (same recipe as shura-core.vmat)
        shift = int(round((idx / 16.0) * size))
        cr = np.roll(cloud_r, shift, axis=0)
        cg = np.roll(cloud_g, -shift // 2, axis=1)
        pattern = 0.55 + 0.65 * (0.6 * cr + 0.4 * cg)

        emission = np.power(np.clip(dust * pattern, 0.0, 1.0), 0.62) * edge
        e_peak = float(emission.max())
        if e_peak > 1e-4:
            emission = np.clip(emission / e_peak, 0.0, 1.0)

        emission[0, :] = 0.0
        emission[-1, :] = 0.0
        emission[:, 0] = 0.0
        emission[:, -1] = 0.0

        # Strict grayscale luminance (R == G == B): hot core 1.0 -> cooler rim 0.24
        core_blend = np.clip((core_signal * 0.72 + emission * 0.45 - 0.36) / 0.58, 0.0, 1.0)
        lum = np.clip(0.24 + 0.76 * core_blend, 0.24, 1.0)
        lum_u8 = np.round(lum * 255.0).astype(np.uint8)
        alpha_u8 = np.round(emission * 255.0).astype(np.uint8)

        rgba = np.empty((size, size, 4), dtype=np.uint8)
        rgba[:, :, 0] = lum_u8
        rgba[:, :, 1] = lum_u8
        rgba[:, :, 2] = lum_u8
        rgba[:, :, 3] = alpha_u8

        out_path = braise_dir / f"t_spell_braise_{idx:02d}.png"
        Image.fromarray(rgba, mode="RGBA").save(out_path, format="PNG")

    print(f"Saved 16 GRAYSCALE individual ExplosionCore Braise frames in {braise_dir} ({size}x{size} RGBA, 4x4=512x512, R==G==B)")


def bake_single_aura_ember_shape() -> None:
    """Bake a single crisp 256x256 RGBA sprite matching Shura's aura-ember.vmat
    and fire_particle.shader formula (fire_mask distorted by fractal_noise).
    Pure white RGB=(255,255,255) with the emission mask in Alpha [0..255], border_max == 0.
    """
    size = 256
    fire_im = Image.open(SRC_FIRE_MASK).convert("RGBA").resize((size, size), Image.Resampling.LANCZOS)
    noise_im = Image.open(SRC_R).convert("RGBA").resize((size, size), Image.Resampling.LANCZOS)

    fire_arr = np.asarray(fire_im, dtype=np.float32) / 255.0
    noise_arr = np.asarray(noise_im, dtype=np.float32) / 255.0

    # Normalize fire_mask R channel
    f_raw = fire_arr[:, :, 0]
    f_lo = float(np.percentile(f_raw, 4.0))
    f_hi = float(np.percentile(f_raw, 99.5))
    fire_mask = np.clip((f_raw - f_lo) / max(f_hi - f_lo, 1e-5), 0.0, 1.0)

    noise_g = noise_arr[:, :, 1]
    noise_r = noise_arr[:, :, 0]

    coords = (np.arange(size, dtype=np.float32) + 0.5) / float(size)
    gx, gy = np.meshgrid(coords, coords)

    # Exact aura-ember.vmat / fire_particle.shader distortion (g_flDistortion = 1.0, scaled cleanly for centered sprite)
    dist = 0.28
    mx = np.clip(gx + (noise_g - 0.5) * dist, 0.0, 0.999)
    my = np.clip(gy + (noise_r - 0.5) * dist, 0.0, 0.999)
    mix = (mx * size).astype(np.int32)
    miy = (my * size).astype(np.int32)
    warped_fire = fire_mask[miy, mix]

    # VfxSpriteCoreSignal(uv) radial falloff (1 - r^2) so edges fade cleanly to zero
    ox = gx * 2.0 - 1.0
    oy = gy * 2.0 - 1.0
    edge = np.clip(1.0 - (ox * ox + oy * oy), 0.0, 1.0)
    edge = np.power(edge, 0.65)

    # emissionMask = fire * noise.y, g_flEmissionMaskPower = 0.55
    emission = np.power(np.clip(warped_fire * (0.35 + 0.85 * noise_r), 0.0, 1.0), 0.55) * edge
    peak = float(emission.max())
    if peak > 1e-5:
        emission = np.clip(emission / peak, 0.0, 1.0)

    emission[0, :] = 0.0
    emission[-1, :] = 0.0
    emission[:, 0] = 0.0
    emission[:, -1] = 0.0
    alpha = np.round(emission * 255.0).astype(np.uint8)

    rgba = np.empty((size, size, 4), dtype=np.uint8)
    rgba[:, :, 0] = 255
    rgba[:, :, 1] = 255
    rgba[:, :, 2] = 255
    rgba[:, :, 3] = alpha

    out_path = OUT_DIR / "t_spell_aura_ember_shape.png"
    Image.fromarray(rgba, mode="RGBA").save(out_path, format="PNG")
    border_max = int(max(alpha[0, :].max(), alpha[-1, :].max(), alpha[:, 0].max(), alpha[:, -1].max()))
    pct_bright = float((alpha > 128).mean() * 100.0)
    print(f"Saved: {out_path} ({size}x{size} RGBA, max={alpha.max()}, mean={alpha.mean():.2f}, pct>128={pct_bright:.2f}%, border_max={border_max})")


def _sample_bilinear(field: np.ndarray, x: float, y: float) -> float:
    h, w = field.shape
    fx = (x % 1.0) * w
    fy = (y % 1.0) * h
    x0 = int(np.floor(fx)) % w
    y0 = int(np.floor(fy)) % h
    x1 = (x0 + 1) % w
    y1 = (y0 + 1) % h
    tx = fx - np.floor(fx)
    ty = fy - np.floor(fy)
    v00 = field[y0, x0]
    v10 = field[y0, x1]
    v01 = field[y1, x0]
    v11 = field[y1, x1]
    return float((v00 * (1.0 - tx) + v10 * tx) * (1.0 - ty) + (v01 * (1.0 - tx) + v11 * tx) * ty)


def _sample_curl_2d(noise_field: np.ndarray, x: float, y: float, freq: float, t: float) -> tuple[float, float]:
    eps = 0.012
    sx = x * freq + t * 0.27
    sy = y * freq - t * 0.19
    nx1 = _sample_bilinear(noise_field, sx + eps, sy)
    nx0 = _sample_bilinear(noise_field, sx - eps, sy)
    ny1 = _sample_bilinear(noise_field, sx, sy + eps)
    ny0 = _sample_bilinear(noise_field, sx, sy - eps)
    # 2D curl: (dN/dy, -dN/dx)
    inv = 0.5 / eps
    return (ny1 - ny0) * inv, -(nx1 - nx0) * inv


def bake_shura_ember_frames() -> None:
    """Bake 16 seamless Aura Ember filament-cluster flipbook frames (256x256 each = 1024x1024 4x4 budget)
    faithful to Shura's aura-ember.vmat + fire_particle.shader formula:
      - 16 organic ember filaments oriented along +Y (velocity axis confirmed in sprite_cs.shader:112)
      - Each filament samples fire_mask.png distorted by scrolling fractal_noise.png
        (maskUv = uv + noise * distortion, emissionMask = fire * noise.y)
      - Aspect ratio ~1:3 to 1:5 (matching FireAuraEffect EmberSize = (3.8, 15.8))
      - Slight lateral & longitudinal 2D curl drift across frames, staggered birth/life, flicker
      - Pure white RGB=(255,255,255) with HDR signal in Alpha [0..255], border_max == 0 (Charter §6)
    """
    EMBER_DIR.mkdir(parents=True, exist_ok=True)
    for old in EMBER_DIR.glob("t_spell_ember_*.png"):
        try:
            idx = int(old.stem.split("_")[-1])
            if idx >= EMBER_FRAMES:
                old.unlink()
        except ValueError:
            pass

    fire_im = Image.open(SRC_FIRE_MASK).convert("RGBA").resize((128, 128), Image.Resampling.LANCZOS)
    noise_im = Image.open(SRC_R).convert("RGBA").resize((256, 256), Image.Resampling.LANCZOS)

    fire_arr = np.asarray(fire_im, dtype=np.float32) / 255.0
    noise_arr = np.asarray(noise_im, dtype=np.float32) / 255.0

    # Normalize fire_mask red channel for crisp organic ember silhouettes
    f_raw = fire_arr[:, :, 0]
    f_lo = float(np.percentile(f_raw, 4.0))
    f_hi = float(np.percentile(f_raw, 99.5))
    fire_mask = np.clip((f_raw - f_lo) / max(f_hi - f_lo, 1e-5), 0.0, 1.0)
    noise_g = noise_arr[:, :, 1]
    noise_r = noise_arr[:, :, 0]
    noise_field = 0.55 * noise_r + 0.45 * noise_g

    rng = np.random.default_rng(20261225)
    filament_count = 16

    filaments = []
    for i in range(filament_count):
        # Spread across X/Y inside safe margin so nothing clips at borders
        is_hero = i < 6
        px = 0.5 + float(rng.uniform(-0.26, 0.26))
        py = 0.5 + float(rng.uniform(-0.22, 0.22))
        vx = float(rng.uniform(-0.10, 0.10))
        vy = float(rng.uniform(-0.22, -0.06))  # drift upward along velocity axis (-Y in image coords = +Y UV)

        # Aspect ratio ~1:3 to 1:5 (EmberSize = 3.8 x 15.8)
        half_w = float(rng.uniform(0.022, 0.036) if is_hero else rng.uniform(0.011, 0.021))
        half_h = half_w * float(rng.uniform(3.2, 4.8))

        # Staggered ignition & fade (keep 6 already lit at frame 0)
        birth = 0.0 if i < 6 else float(rng.uniform(0.0, 0.18))
        life = float(rng.uniform(0.65, 0.96) if is_hero else rng.uniform(0.50, 0.86))
        tilt = float(rng.uniform(-0.22, 0.22))  # subtle deviation from pure vertical velocity axis
        noise_scale = float(rng.uniform(0.65, 1.35))
        noise_offset_u = float(rng.uniform(0.0, 1.0))
        noise_offset_v = float(rng.uniform(0.0, 1.0))
        distortion = float(rng.uniform(0.28, 0.52))
        flicker_freq = float(rng.uniform(14.0, 28.0))
        flicker_phase = float(rng.uniform(0.0, 2.0 * np.pi))
        gain = float(rng.uniform(1.35, 1.70) if is_hero else rng.uniform(1.05, 1.45))

        filaments.append({
            "x": px, "y": py, "vx": vx, "vy": vy,
            "half_w": half_w, "half_h": half_h,
            "birth": birth, "life": life, "tilt": tilt,
            "noise_scale": noise_scale,
            "nu": noise_offset_u, "nv": noise_offset_v,
            "distortion": distortion,
            "flicker_freq": flicker_freq, "flicker_phase": flicker_phase,
            "gain": gain,
        })

    coords = (np.arange(EMBER_SIZE, dtype=np.float32) + 0.5) / float(EMBER_SIZE)
    gx, gy = np.meshgrid(coords, coords)
    center_r = np.sqrt((gx - 0.5) ** 2 + (gy - 0.5) ** 2)
    edge_guard = np.clip((0.465 - center_r) / 0.07, 0.0, 1.0)
    edge_guard = edge_guard * edge_guard * (3.0 - 2.0 * edge_guard)

    substeps_per_frame = 3
    dt = (1.0 / float(EMBER_FRAMES)) / float(substeps_per_frame)
    fh, fw = fire_mask.shape
    nh, nw = noise_r.shape

    for frame_idx in range(EMBER_FRAMES):
        t = frame_idx / float(EMBER_FRAMES - 1)
        canvas = np.zeros((EMBER_SIZE, EMBER_SIZE), dtype=np.float32)

        for fl in filaments:
            age = (t - fl["birth"]) / fl["life"]
            if 0.0 <= age <= 1.0:
                px, py = fl["x"], fl["y"]
                hw, hh = fl["half_w"], fl["half_h"]

                # Envelope: sharp birth, sustained glow, tapered fade
                fade_in = 1.0 if fl["birth"] == 0.0 else float(np.clip(age / 0.12, 0.0, 1.0))
                fade_out = float(np.clip((1.0 - age) / 0.30, 0.0, 1.0))
                fade_out = fade_out * fade_out
                flicker = 0.80 + 0.20 * float(np.sin(t * fl["flicker_freq"] + fl["flicker_phase"]))
                amp = fl["gain"] * fade_in * fade_out * flicker

                pad_x = max(hw, hh * abs(np.sin(fl["tilt"]))) * 1.45
                pad_y = hh * 1.35
                ix0 = max(0, int(np.floor((px - pad_x) * EMBER_SIZE)))
                ix1 = min(EMBER_SIZE, int(np.ceil((px + pad_x) * EMBER_SIZE)) + 1)
                iy0 = max(0, int(np.floor((py - pad_y) * EMBER_SIZE)))
                iy1 = min(EMBER_SIZE, int(np.ceil((py + pad_y) * EMBER_SIZE)) + 1)
                if ix1 <= ix0 or iy1 <= iy0:
                    continue

                lx = gx[iy0:iy1, ix0:ix1] - px
                ly = gy[iy0:iy1, ix0:ix1] - py

                # Rotate slightly around vertical velocity axis
                ct, st = float(np.cos(fl["tilt"])), float(np.sin(fl["tilt"]))
                rx = lx * ct - ly * st
                ry = lx * st + ly * ct

                # Normalized local filament UVs in [0, 1]
                lu = rx / max(hw * 2.0, 1e-5) + 0.5
                lv = ry / max(hh * 2.0, 1e-5) + 0.5
                valid = (lu >= 0.0) & (lu <= 1.0) & (lv >= 0.0) & (lv <= 1.0)
                if not np.any(valid):
                    continue

                # Exact aura-ember.vmat / fire_particle.shader formula:
                # noiseUv = uv * noiseScale + float2(0, t * scroll)
                # maskUv = uv + noise * distortion
                # emissionMask = fire * noise.y
                scroll_t = t * 0.920214
                nuv_x = (lu * fl["noise_scale"] + fl["nu"]) % 1.0
                nuv_y = (lv * fl["noise_scale"] + fl["nv"] + scroll_t) % 1.0
                nix = np.clip((nuv_x * nw).astype(np.int32), 0, nw - 1)
                niy = np.clip((nuv_y * nh).astype(np.int32), 0, nh - 1)
                ng = noise_g[niy, nix]
                nr = noise_r[niy, nix]

                # Distort fire_mask UVs using fractal_noise (G, R channels as in fire_particle.shader)
                muv_x = np.clip(lu + (ng - 0.5) * fl["distortion"], 0.0, 0.999)
                muv_y = np.clip(lv + (nr - 0.5) * fl["distortion"] * 0.85, 0.0, 0.999)
                mix = (muv_x * fw).astype(np.int32)
                miy = (muv_y * fh).astype(np.int32)
                fire = fire_mask[miy, mix]

                # Soft filament vignette so each ember dissolves cleanly at its quad border
                ox = lu * 2.0 - 1.0
                oy = lv * 2.0 - 1.0
                core_edge = np.clip(1.0 - (ox * ox * 1.15 + oy * oy * 1.05), 0.0, 1.0)
                core_edge = np.power(core_edge, 0.65)

                # fire_particle.shader: emissionMask = fire * noise.y, paletteSignal = pow(fire, 0.25)
                emission = np.power(np.clip(fire * (0.48 + 0.75 * nr), 0.0, 1.0), 0.48) * core_edge * amp
                emission = np.where(valid, emission, 0.0)
                canvas[iy0:iy1, ix0:ix1] = np.maximum(canvas[iy0:iy1, ix0:ix1], emission)

            # Advance filament 2D curl drift for next frame
            if frame_idx < EMBER_FRAMES - 1:
                for _ in range(substeps_per_frame):
                    cx, cy = _sample_curl_2d(noise_field, fl["x"], fl["y"], 2.1, t)
                    fl["vx"] += cx * 0.08 * dt
                    fl["vy"] += cy * 0.06 * dt
                    rx = fl["x"] - 0.5
                    ry = fl["y"] - 0.5
                    r = float(np.hypot(rx, ry))
                    damp = float(np.exp(-1.2 * dt))
                    fl["vx"] *= damp
                    fl["vy"] *= damp
                    fl["x"] += fl["vx"] * dt
                    fl["y"] += fl["vy"] * dt
                    if r > 0.36:
                        fl["x"] = 0.5 + rx * (0.36 / r)
                        fl["y"] = 0.5 + ry * (0.36 / r)

        # Normalize peak softly across active frames while keeping natural fade-out at end
        canvas *= edge_guard
        canvas[0, :] = 0.0
        canvas[-1, :] = 0.0
        canvas[:, 0] = 0.0
        canvas[:, -1] = 0.0
        canvas = np.clip(canvas, 0.0, 1.0)
        alpha = np.round(canvas * 255.0).astype(np.uint8)

        # Pure white RGB (Charter §6: zero painted color in VFX textures)
        rgba = np.empty((EMBER_SIZE, EMBER_SIZE, 4), dtype=np.uint8)
        rgba[:, :, 0] = 255
        rgba[:, :, 1] = 255
        rgba[:, :, 2] = 255
        rgba[:, :, 3] = alpha

        out_path = EMBER_DIR / f"t_spell_ember_{frame_idx:02d}.png"
        Image.fromarray(rgba, mode="RGBA").save(out_path, format="PNG")

        border_max = int(max(alpha[0, :].max(), alpha[-1, :].max(), alpha[:, 0].max(), alpha[:, -1].max()))
        pct_bright = float((alpha > 128).mean() * 100.0)
        print(f"  ember_{frame_idx:02d}: min={alpha.min():3d}, max={alpha.max():3d}, mean={alpha.mean():5.2f}, pct>128={pct_bright:4.2f}%, border_max={border_max}")

    print(f"Saved {EMBER_FRAMES} Aura Ember filament-cluster frames in {EMBER_DIR} ({EMBER_SIZE}x{EMBER_SIZE} RGBA, 4x4=1024x1024 budget)")


if __name__ == "__main__":
    main()
