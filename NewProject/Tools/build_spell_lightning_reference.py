"""Pack local masks used by Shura's Lightning Slash and Sword."""

from pathlib import Path
from PIL import Image, ImageOps

root = Path(__file__).resolve().parents[2] / "Assets"
output = root / "spell_vfx/textures"
fire = root / "vfx/fire/textures"
lightning = root / "vfx/lightning/textures"


def gray(path: Path) -> Image.Image:
    with Image.open(path) as source:
        return ImageOps.grayscale(source).resize((512, 512), Image.Resampling.LANCZOS)


body = gray(fire / "slash_ribbon_body.png")
core = gray(fire / "slash_ribbon_core.png")
distortion = gray(fire / "cloud_dissolve.png")
Image.merge("RGBA", (body, core, distortion, Image.new("L", (512, 512), 255))).save(
    output / "t_spell_lightning_slash_rgba.png"
)

clouds = gray(lightning / "orb-clouds.png")
vertex = gray(lightning / "orb-vertex-noise.png")
Image.merge("RGBA", (clouds, vertex, clouds, Image.new("L", (512, 512), 255))).save(
    output / "t_spell_lightning_sword_rgba.png"
)
