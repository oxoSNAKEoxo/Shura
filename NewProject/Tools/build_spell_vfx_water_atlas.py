"""Pack local Shura water flow and droplet masks for the Water pilot."""

from pathlib import Path

from PIL import Image, ImageChops, ImageOps


ROOT = Path(__file__).resolve().parents[2] / "Assets"
SOURCE = ROOT / "vfx/water/textures"
OUTPUT = ROOT / "spell_vfx/textures/t_spell_water_flow_atlas.png"
CELL = 128


def gray(source: str) -> Image.Image:
    with Image.open(SOURCE / source) as image:
        return ImageOps.autocontrast(image.convert("L"), cutoff=1)


def rgba(signal: Image.Image, alpha: Image.Image) -> Image.Image:
    value = ImageChops.screen(signal, Image.new("L", signal.size, 88))
    return Image.merge("RGBA", (value, value, value, alpha))


def main() -> None:
    flow = gray("T_Water.PNG").resize((CELL, CELL), Image.Resampling.LANCZOS)
    stripe_alpha = Image.new("L", (CELL, CELL))
    stripe_alpha.putdata([
        0 if x == 0 or x == CELL - 1 or y == 0 or y == CELL - 1
        else round((1 - abs((x + 0.5) / (CELL * 0.5) - 1)) ** 0.78 * (165 + 90 * flow.getpixel((x, y)) / 255))
        for y in range(CELL) for x in range(CELL)
    ])
    atlas = Image.new("RGBA", (CELL * 4, CELL * 4), (88, 88, 88, 0))
    atlas.paste(rgba(flow, stripe_alpha), (0, 0))

    droplet = gray("T_raindrop.PNG").resize((CELL - 8, CELL - 8), Image.Resampling.LANCZOS)
    alpha = Image.new("L", (CELL, CELL))
    alpha.paste(droplet, (4, 4))
    atlas.paste(rgba(alpha, alpha), (0, CELL * 3))

    atlas.save(OUTPUT)


if __name__ == "__main__":
    main()
