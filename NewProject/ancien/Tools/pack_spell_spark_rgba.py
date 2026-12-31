"""Pack Shura's ImpactSpark source textures into one 512x512 RGBA grayscale texture for BC7.

Channel layout (chosen to eliminate BC1/DXT1 cross-channel bleeding and keep silhouette crisp):
  R: cloud_blur.png     (512x512 tileable noise, WRAP sampler) — duplicates G for cleaner BC7 RGB blocks
  G: cloud_blur.png     (512x512 tileable noise, WRAP sampler)
  B: cloud_dissolve.png (512x512 tileable dissolve, WRAP sampler)
  A: spark_mask.png     (256x256 -> 512x512 silhouette, CLAMP sampler) — stored in BC7/BC3 separate alpha plane
"""

from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT_PATH = ROOT / "Assets" / "spell_vfx" / "textures" / "t_spell_spark_packed_rgba.png"

SRC_MASK = ROOT / "Assets" / "vfx" / "fire" / "textures" / "spark_mask.png"
SRC_BLUR = ROOT / "Assets" / "vfx" / "fire" / "textures" / "cloud_blur.png"
SRC_DISSOLVE = ROOT / "Assets" / "vfx" / "fire" / "textures" / "cloud_dissolve.png"

SIZE = 512


def _load_gray_u8(path: Path, size: int) -> np.ndarray:
    im = Image.open(path).convert("RGBA")
    if im.size != (size, size):
        im = im.resize((size, size), Image.Resampling.LANCZOS)
    arr = np.asarray(im, dtype=np.float32)
    # Use perceived luminance for grayscale sources; all three ImpactSpark textures are neutral masks.
    lum = 0.2126 * arr[:, :, 0] + 0.7152 * arr[:, :, 1] + 0.0722 * arr[:, :, 2]
    return np.round(np.clip(lum, 0.0, 255.0)).astype(np.uint8)


def main() -> None:
    OUT_PATH.parent.mkdir(parents=True, exist_ok=True)

    mask_a = _load_gray_u8(SRC_MASK, SIZE)
    blur_g = _load_gray_u8(SRC_BLUR, SIZE)
    dissolve_b = _load_gray_u8(SRC_DISSOLVE, SIZE)

    # Duplicate blur into R so RGB carries only 2 independent tileable noise signals (optimal for BC7).
    # Alpha carries the critical spark silhouette on its own BC7/BC3 alpha plane.
    packed = np.stack([blur_g, blur_g, dissolve_b, mask_a], axis=-1)
    Image.fromarray(packed, mode="RGBA").save(OUT_PATH, format="PNG")

    print(f"Saved: {OUT_PATH} ({SIZE}x{SIZE} RGBA)")
    for idx, label in enumerate(("R (cloud_blur dup)", "G (cloud_blur)", "B (cloud_dissolve)", "A (spark_mask)")):
        c = packed[:, :, idx]
        nz = (c > 10).mean() * 100.0
        print(f"  {label}: min={c.min():3d}, max={c.max():3d}, mean={c.mean():6.2f}, std={c.std():5.2f}, >10={nz:5.1f}%")
    max_rg = int(np.abs(packed[:, :, 0].astype(np.int16) - packed[:, :, 1].astype(np.int16)).max())
    print(f"  Verify max|R-G|={max_rg} (should be 0)")


if __name__ == "__main__":
    main()
