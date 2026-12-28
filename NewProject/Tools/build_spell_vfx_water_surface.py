"""Reconstruct a tileable height mask from Shura's tangent-space Water normals."""

from pathlib import Path

import numpy as np
from PIL import Image


ROOT = Path(__file__).resolve().parents[2] / "Assets"
SOURCE = ROOT / "vfx/water/textures/T_Water_N.png"
OUTPUT = ROOT / "spell_vfx/textures/t_spell_water_wave_height.png"


def main() -> None:
    with Image.open(SOURCE) as image:
        normal = np.asarray(image.convert("RGB"), dtype=np.float64) / 127.5 - 1

    z = np.maximum(0.2, normal[:, :, 2])
    dx = -normal[:, :, 0] / z
    dy = normal[:, :, 1] / z  # Image rows run opposite to the tangent Y axis.
    h, w = z.shape
    kx = np.sin(2 * np.pi * np.fft.fftfreq(w))[None, :]
    ky = np.sin(2 * np.pi * np.fft.fftfreq(h))[:, None]
    denominator = kx**2 + ky**2
    numerator = -1j * (kx * np.fft.fft2(dx) + ky * np.fft.fft2(dy))
    # Keep the integrable component of the two slopes and discard the constant.
    spectrum = np.divide(numerator, denominator, out=np.zeros_like(numerator), where=denominator > 1e-10)
    height = np.fft.ifft2(spectrum).real
    low, high = np.percentile(height, (2, 98))
    values = np.uint8(np.round(255 * (0.25 + 0.53 * np.clip((height - low) / (high - low), 0, 1))))
    Image.fromarray(values).save(OUTPUT)


if __name__ == "__main__":
    main()
