"""Build the native s&box impact sprites from the archived Unreal textures."""

from pathlib import Path

import numpy as np
from PIL import Image


SOURCE = Path(__file__).resolve().parent / "textures"
OUTPUT = SOURCE.parents[4] / "Assets" / "vfx" / "fire" / "sprites"
FLAME_SIZE = 192
FRAME_COUNT = 16


def channel(name, size):
    with Image.open(SOURCE / f"{name}.PNG") as image:
        red = image.getchannel("R").resize(size, Image.Resampling.LANCZOS)
        # Unreal samples these color textures as sRGB. Alpha stays linear.
        srgb = np.asarray(red, dtype=np.float32) / 255
        return np.where(srgb <= 0.04045, srgb / 12.92, ((srgb + 0.055) / 1.055) ** 2.4)


def sample(image, u, v, wrap=False):
    height, width = image.shape
    x, y = u * width - 0.5, v * height - 0.5
    left, top = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = x - left, y - top

    def at(column, row):
        if wrap:
            return image[row % height, column % width]
        return image[np.clip(row, 0, height - 1), np.clip(column, 0, width - 1)]

    a = at(left, top) * (1 - fx) + at(left + 1, top) * fx
    b = at(left, top + 1) * (1 - fx) + at(left + 1, top + 1) * fx
    return a * (1 - fy) + b * fy


def save_sprite(name, intensity, alpha):
    rgb = np.clip(intensity, 0, 1)
    srgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * rgb ** (1 / 2.4) - 0.055)
    pixels = np.stack((srgb, srgb, srgb, np.clip(alpha, 0, 1)), axis=-1)
    Image.fromarray(np.rint(pixels * 255).astype(np.uint8), "RGBA").save(OUTPUT / f"{name}.png")


def main():
    OUTPUT.mkdir(parents=True, exist_ok=True)
    flame = channel("T_Fire_M_BW", (FLAME_SIZE, FLAME_SIZE))
    noise = channel("T_FractalNoise_M_05", (FLAME_SIZE, FLAME_SIZE))
    u, v = np.meshgrid(*[(np.arange(FLAME_SIZE) + 0.5) / FLAME_SIZE] * 2)
    for frame in range(FRAME_COUNT):
        # M_Fire_01 pans the noise vertically, then uses it to warp the flame mask.
        moving_noise = sample(noise, u, v + 0.920214 * frame / FRAME_COUNT, wrap=True)
        flame_mask = sample(flame, u + moving_noise * 0.055, v + moving_noise * 0.055)
        intensity = flame_mask * moving_noise
        alpha = np.clip(intensity ** 0.62 * 2.8, 0, 1)
        save_sprite(f"flame_{frame:02d}", intensity ** 0.28, alpha)

    flare = channel("T_Flare_M", (64, 256))
    spark = channel("T_Spark_M", (64, 64))
    save_sprite("flare", np.ones_like(flare), flare)
    spark_u, spark_v = np.meshgrid(*[(np.arange(64) + 0.5) / 32 - 1] * 2)
    taper = np.clip((1 - spark_u ** 2 - spark_v ** 2) * 2, 0, 1)
    save_sprite("spark", np.ones_like(spark), np.clip((spark - 0.25) / 0.25, 0, 1) * taper)


if __name__ == "__main__":
    main()
