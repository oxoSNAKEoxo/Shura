"""Pack local Shura electric masks for the autonomous Lightning material."""

from pathlib import Path
from math import exp, sin, cos, tau

from PIL import Image, ImageChops, ImageOps


ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "Assets"
CELL = 128


def mask_cell(source: Image.Image) -> Image.Image:
    signal = ImageOps.autocontrast(source.convert("L"), cutoff=1)
    signal = signal.resize((CELL - 8, CELL - 8), Image.Resampling.LANCZOS)
    alpha = Image.new("L", (CELL, CELL))
    alpha.paste(signal, (4, 4))
    value = ImageChops.screen(alpha, Image.new("L", alpha.size, 90))
    return Image.merge("RGBA", (value, value, value, alpha))


def line_cell() -> Image.Image:
    alpha = Image.new("L", (CELL, CELL))
    values = []
    for y in range(CELL):
        vertical_guard = min(y, CELL - 1 - y, 4) / 4
        for x in range(CELL):
            distance = abs((x + 0.5) / (CELL * 0.5) - 1)
            strength = max(0, 1 - distance) ** 1.65 * vertical_guard
            values.append(round(255 * strength) if 0 < x < CELL - 1 else 0)
    alpha.putdata(values)
    value = ImageChops.screen(alpha, Image.new("L", alpha.size, 105))
    return Image.merge("RGBA", (value, value, value, alpha))


def cloud_cell(source: Image.Image, frame: int) -> Image.Image:
    noise = source.rotate(frame * 90).resize((CELL, CELL), Image.Resampling.LANCZOS)
    centers = [(-0.31, 0.06, 0.42), (0.25, 0.11, 0.43), (-0.08, -0.29, 0.42),
               (0.08, 0.29, 0.45), (0.31, -0.23, 0.32)]
    phase = frame * tau / 4
    alpha = Image.new("L", (CELL, CELL))
    value = Image.new("L", (CELL, CELL))
    coverage, lighting = [], []
    for y in range(CELL):
        ny = (y + 0.5) / (CELL / 2) - 1
        for x in range(CELL):
            nx = (x + 0.5) / (CELL / 2) - 1
            broad = noise.getpixel((x, y)) / 255
            fine = noise.getpixel(((x * 3 + 17) % CELL, (y * 3 + 23) % CELL)) / 255
            sample = broad * 0.74 + fine * 0.26
            density = sum(exp(-4.5 * (((nx - cx - 0.07 * sin(phase + j)) / scale) ** 2
                                      + ((ny - cy - 0.06 * cos(phase + j)) / scale) ** 2) * 0.40)
                          for j, (cx, cy, scale) in enumerate(centers))
            silhouette = max(0, 1 - (nx * nx + ny * ny)) ** 0.68
            coverage.append(round(255 * min(1, (0.16 * sample + density) * (0.90 + 0.87 * sample)) * silhouette))
            shading = 0.38 - ny * 0.30 - nx * 0.11 + sample * 0.49 + density * 0.19
            lighting.append(round(255 * min(1, max(0.20, shading))))
    alpha.putdata(coverage)
    value.putdata(lighting)
    return Image.merge("RGBA", (value, value, value, alpha))


def main() -> None:
    base = ASSETS / "spell_vfx/textures"
    atlas = Image.open(base / "t_spell_core_atlas.png").convert("RGBA")
    atlas.paste(line_cell(), (0, 0))
    with Image.open(ASSETS / "vfx/lightning/textures/electric-atlas.png") as source:
        for row in range(2):
            for col in range(2):
                bounds = (col * 256, row * 256, (col + 1) * 256, (row + 1) * 256)
                atlas.paste(mask_cell(source.crop(bounds)), ((row * 2 + col) * CELL, 2 * CELL))
    with Image.open(ASSETS / "vfx/fire/textures/flare_mask.png") as source:
        atlas.paste(mask_cell(source), (0, 3 * CELL))
    atlas.save(base / "t_spell_lightning_energy_atlas.png")

    with Image.open(ASSETS / "vfx/water/textures/T_Cloud_Blur_M.PNG") as source:
        noise = ImageOps.autocontrast(source.convert("L"), cutoff=1)
        clouds = Image.new("RGBA", (CELL * 2, CELL * 2))
        for frame in range(4):
            clouds.paste(cloud_cell(noise, frame), (frame % 2 * CELL, frame // 2 * CELL))
        clouds.save(base / "t_spell_lightning_cloud_atlas.png")


if __name__ == "__main__":
    main()
