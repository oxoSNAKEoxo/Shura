"""Pack local Shura water flow and droplet masks for the Water pilot."""

from pathlib import Path
from math import sin, tau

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


def flow_cells(flow: Image.Image, crests: Image.Image, clouds: Image.Image) -> list[Image.Image]:
    masks = [Image.new("L", (CELL, CELL)) for _ in range(3)]
    colors = [Image.new("L", (CELL, CELL)) for _ in range(3)]
    opacity = [[], [], []]
    light = [[], [], []]
    for y in range(CELL):
        v = (y + 0.5) / CELL
        bend = sin(v * tau * 1.7) * 0.095 + sin(v * tau * 3.2) * 0.052
        for x in range(CELL):
            u = (x + 0.5) / CELL
            border = min(1, min(x, CELL - 1 - x, y, CELL - 1 - y) / 5)
            texture = flow.getpixel((x, y)) / 255
            ridge = crests.getpixel((x, y)) / 255
            cloud = clouds.getpixel((x, y)) / 255
            distance = abs(u - 0.5 - bend)
            film = max(0, 1 - (distance / 0.49) ** 2) ** 0.7
            foam = max(0, 1 - abs(u - 0.5 - bend * 0.63) / 0.48)
            curl = max(0, 1 - (distance / (0.32 + 0.15 * sin(v * tau * 0.45))) ** 2)
            opacity[0].append(round(255 * border * film * (0.46 + 0.54 * texture)))
            opacity[1].append(round(255 * border * foam * min(1, max(0, (0.64 * ridge + 0.36 * cloud - 0.37) * 2.45))))
            opacity[2].append(round(255 * border * curl * (0.38 + 0.62 * max(texture, ridge)) * (1 - 0.55 * v)))
            light[0].append(round(255 * min(1, 0.11 + 0.6 * texture + 0.42 * ridge)))
            light[1].append(round(255 * (0.45 + 0.55 * max(ridge, cloud))))
            light[2].append(round(255 * min(1, 0.15 + 0.65 * texture + 0.45 * ridge)))
    cells = []
    for index in range(3):
        masks[index].putdata(opacity[index])
        colors[index].putdata(light[index])
        cells.append(rgba(colors[index], masks[index]))
    return cells


def main() -> None:
    flow = gray("T_water.PNG").resize((CELL, CELL), Image.Resampling.LANCZOS)
    with Image.open(ROOT / "vfx/fire/textures/slash_ribbon_core.png") as ribbon:
        crests = ImageOps.autocontrast(ribbon.convert("L"), cutoff=1).resize((CELL, CELL), Image.Resampling.LANCZOS)
    clouds = gray("T_CloudTiled_03_M.PNG").resize((CELL, CELL), Image.Resampling.LANCZOS)
    atlas = Image.new("RGBA", (CELL * 4, CELL * 4), (88, 88, 88, 0))
    for index, cell in enumerate(flow_cells(flow, crests, clouds)):
        atlas.paste(cell, (index * CELL, 0))

    droplet = gray("T_raindrop.PNG").resize((CELL - 8, CELL - 8), Image.Resampling.LANCZOS)
    alpha = Image.new("L", (CELL, CELL))
    alpha.paste(droplet, (4, 4))
    atlas.paste(rgba(alpha, alpha), (0, CELL * 3))

    atlas.save(OUTPUT)

    surface = gray("T_water_google.PNG").resize((CELL * 2, CELL * 2), Image.Resampling.LANCZOS)
    surface = surface.point(lambda value: round(107 + value * 0.49))
    surface.save(OUTPUT.with_name("t_spell_water_surface_mask.png"))


if __name__ == "__main__":
    main()
