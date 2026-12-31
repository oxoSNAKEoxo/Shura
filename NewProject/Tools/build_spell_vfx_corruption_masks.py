"""Pack Water's flowing height mask and Corruption's surface marbling."""

from pathlib import Path

import numpy as np
from PIL import Image


DESTINATION = Path(__file__).resolve().parents[2] / "Assets/spell_vfx/textures"
RNG = np.random.default_rng(4137)


def quantize(values: np.ndarray) -> np.ndarray:
    return np.rint(255 * np.clip(values, 0, 1)).astype(np.uint8)


def tiled_noise(size: int, cells: int) -> np.ndarray:
    lattice = RNG.random((cells, cells))
    coords = np.arange(size) * (cells / size)
    index = coords.astype(int)
    frac = coords - index
    frac = frac * frac * (3 - 2 * frac)
    following = (index + 1) % cells
    top = lattice[index[:, None], index] * (1 - frac) + lattice[index[:, None], following] * frac
    bottom = lattice[following[:, None], index] * (1 - frac) + lattice[following[:, None], following] * frac
    return top * (1 - frac[:, None]) + bottom * frac[:, None]


def main() -> None:
    size = 256
    with Image.open(DESTINATION / "t_spell_water_wave_height.png") as original:
        water = np.asarray(original.convert("L").resize((size, size)), dtype=float) / 255
    y, x = np.indices((size, size), dtype=float) / size
    drift = tiled_noise(size, 5)
    saturation = np.clip((water - 0.25) / 0.53, 0, 1)
    phase = (x * 3 + y * 2 + drift * 1.16 + 0.70 * saturation) * np.pi * 2
    strand = (np.cos(phase) * 0.5 + 0.5) ** 3
    violet = strand * np.clip((drift - 0.22) * 1.55, 0, 1)
    # Soft stains travel with the second wave while the narrow strands follow the first.
    secondary = 0.82 * np.roll(water, (49, 91), axis=(0, 1)) + 0.18 * drift
    rgba = quantize(np.stack((water, violet, secondary, np.ones_like(water)), axis=-1))
    Image.fromarray(rgba).save(DESTINATION / "t_spell_corruption_flow.png", optimize=True)


if __name__ == "__main__":
    main()
