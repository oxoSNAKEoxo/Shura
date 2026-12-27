"""Pack local Shura water flow and droplet masks for the Water pilot."""

from pathlib import Path
from math import sin, tau, sqrt
from random import Random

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


def splash_frames(source: Image.Image) -> list[Image.Image]:
    # Water Sprite's local breakup is baked to five frames for the fixed sprite shader.
    # The source silhouette and its grayscale radiance come directly from T_water.
    source = source.resize((CELL - 8, CELL - 8), Image.Resampling.LANCZOS)
    original = Image.new("L", (CELL, CELL))
    original.paste(source, (4, 4))
    random = Random(7331)
    sites = [(random.uniform(0.08, 0.92), random.uniform(0.08, 0.92),
              random.uniform(0.65, 1.15)) for _ in range(24)]
    frames = []
    for frame in range(5):
        progress = frame / 4
        pixels = []
        for y in range(CELL):
            for x in range(CELL):
                u, v = (x + 0.5) / CELL, (y + 0.5) / CELL
                distances = sorted((((u - sx) ** 2 + (v - sy) ** 2, sx, sy, power)
                                    for sx, sy, power in sites), key=lambda point: point[0])
                nearest, sx, sy, power = distances[0]
                seam = distances[1][0] - nearest
                gap = progress * 0.0040
                if seam < gap:
                    pixels.append(0)
                    continue
                dx, dy = sx - 0.5, sy - 0.5
                norm = max(sqrt(dx * dx + dy * dy), 0.2)
                sx_pixel = round(x - progress * 9 * power * dx / norm)
                sy_pixel = round(y - progress * 9 * power * dy / norm)
                pixels.append(original.getpixel((sx_pixel, sy_pixel))
                              if 0 <= sx_pixel < CELL and 0 <= sy_pixel < CELL else 0)
        mask = Image.new("L", (CELL, CELL))
        mask.putdata(pixels)
        signal = mask.point(lambda value: max(110, value))
        frames.append(Image.merge("RGBA", (signal, signal, signal, mask)))
    return frames


def build_ribbon() -> None:
    source = ROOT / "vfx/fire/textures"
    channels = []
    for name in ("slash_ribbon_body.png", "slash_ribbon_core.png"):
        with Image.open(source / name) as image:
            channels.append(image.convert("RGB").getchannel("R").resize((512, 512), Image.Resampling.LANCZOS))
    distortion = gray("T_CloudTiled_03_M.PNG").resize((512, 512), Image.Resampling.LANCZOS)
    # Mode 0's final channel multiplies the body by a second noise field.
    Image.merge("RGBA", (*channels, distortion, Image.new("L", (512, 512), 255))).save(
        OUTPUT.with_name("t_spell_water_slash_ribbon_rgba.png"))


def main() -> None:
    flow = gray("T_water.PNG").resize((CELL, CELL), Image.Resampling.LANCZOS)
    with Image.open(ROOT / "vfx/fire/textures/slash_ribbon_core.png") as ribbon:
        crests = ImageOps.autocontrast(ribbon.convert("L"), cutoff=1).resize((CELL, CELL), Image.Resampling.LANCZOS)
    clouds = gray("T_CloudTiled_03_M.PNG").resize((CELL, CELL), Image.Resampling.LANCZOS)
    atlas = Image.new("RGBA", (CELL * 4, CELL * 4), (88, 88, 88, 0))
    for index, cell in enumerate(flow_cells(flow, crests, clouds)):
        atlas.paste(cell, (index * CELL, 0))

    for index, cell in enumerate(splash_frames(gray("T_water.PNG"))):
        atlas.paste(cell, (index % 4 * CELL, (1 + index // 4) * CELL))

    with Image.open(ROOT / "vfx/fire/textures/flare_mask.png") as flare:
        flare = ImageOps.autocontrast(flare.convert("L"), cutoff=1).resize((CELL - 8, CELL - 8), Image.Resampling.LANCZOS)
        mask = Image.new("L", (CELL, CELL))
        mask.paste(flare, (4, 4))
        atlas.paste(rgba(mask, mask), (CELL, CELL * 2))

    droplet = gray("T_raindrop.PNG").resize((CELL - 8, CELL - 8), Image.Resampling.LANCZOS)
    alpha = Image.new("L", (CELL, CELL))
    alpha.paste(droplet, (4, 4))
    atlas.paste(rgba(alpha, alpha), (0, CELL * 3))

    atlas.save(OUTPUT)

    surface = gray("T_water_google.PNG").resize((CELL * 2, CELL * 2), Image.Resampling.LANCZOS)
    surface = surface.point(lambda value: round(107 + value * 0.49))
    surface.save(OUTPUT.with_name("t_spell_water_surface_mask.png"))
    build_ribbon()


if __name__ == "__main__":
    main()
