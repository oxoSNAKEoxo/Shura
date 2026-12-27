"""Pack local Shura electric masks for the autonomous Lightning material."""

from pathlib import Path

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


if __name__ == "__main__":
    main()
