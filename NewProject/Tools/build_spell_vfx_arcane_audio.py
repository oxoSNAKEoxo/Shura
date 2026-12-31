"""Build the Arcane one-shots from CC0 recordings.

Put the Freesound files listed in BILAN_VFX_MAGIE_BRUTE_AUDIO.md, with the
documented names, into SPELL_VFX_ARCANE_SOURCE. Mix windows are in seconds.
"""

from __future__ import annotations

import json
import os
import uuid
import wave
from functools import lru_cache
from pathlib import Path
from typing import NamedTuple

import numpy as np
import soundfile as sf
from scipy import signal

ROOT = Path(__file__).resolve().parents[2]
SOURCE = Path(os.environ["SPELL_VFX_ARCANE_SOURCE"])
DESTINATION = ROOT / "Assets/spell_vfx/audio/arcane"
REFERENCE = ROOT / "Assets/spell_vfx/audio/water"
SAMPLE_RATE = 44100

class Layer(NamedTuple):
    source: str
    start: float
    length: float
    offset: float
    gain: float
    speed: float = 1.0
    band: tuple[int, int] = (120, 7500)
    attack: float = 0.008
    release: float = 0.065


# Duration and RMS target, followed by the physical recordings in each mix.
CUES = {
    "projectile": (0.43, -14.4, [
        Layer("cloth", 4.03, 0.40, 0, 1, 1.1, (140, 4700)),
        Layer("scrape", 0.25, 0.29, 0.045, 0.52, 1.23, (470, 5600)),
    ]),
    "explosion": (0.92, -13.1, [
        Layer("impact", 0, 0.36, 0, 1.00, 0.72, (85, 475), 0.003, 0.15),
        Layer("impact", 0, 0.45, 0.008, 0.81, 0.94, (380, 6800), 0.003),
        Layer("shards", 4.61, 0.59, 0.16, 0.43, 1.05, (700, 7400)),
        Layer("grains", 0.31, 0.47, 0.29, 0.33, 0.86, (250, 4800)),
    ]),
    "hit": (0.32, -13.8, [
        Layer("ceramic", 0, 0.20, 0, 1.00, 0.88, (170, 6600), 0.002, 0.060),
        Layer("impact", 0, 0.18, 0.002, 0.36, 0.83, (100, 440), 0.003, 0.10),
        Layer("bowed-glass", 1.37, 0.23, 0.045, 0.31, 0.87, (460, 2600), 0.018, 0.15),
    ]),
    "zone-start": (0.74, -15.8, [
        Layer("grains", 0.28, 0.45, 0, 1.0, 0.85, (140, 4100)),
        Layer("scrape", 0.16, 0.48, 0.035, 0.44, 0.91, (460, 5800)),
    ]),
    "dash": (0.49, -16.5, [
        Layer("cloth", 0.062, 0.42, 0, 1.00, 1.12, (115, 5300), 0.004),
        Layer("grains", 0.29, 0.29, 0.092, 0.31, 1.34, (630, 6400)),
    ]),
    "trail": (0.32, -16.8, [
        Layer("bamboo", 0, 0.23, 0.014, 1.00, 0.79, (220, 7000), 0.005, 0.11),
        Layer("cloth", 5.13, 0.27, 0, 0.27, 1.32, (145, 4600), 0.004),
        Layer("bowed-glass", 5.84, 0.23, 0.054, 0.23, 1.03, (950, 3300), 0.050, 0.14),
    ]),
    "tether-start": (0.52, -17.8, [
        Layer("crunch", 0.105, 0.31, 0, 0.83, 1.02, (280, 6400), 0.004),
        Layer("rustle", 3.64, 0.47, 0.015, 0.63, 1.0, (200, 4100)),
    ]),
}


@lru_cache(maxsize=None)
def decode(path: Path) -> np.ndarray:
    samples, sample_rate = sf.read(path, dtype="float64", always_2d=True)
    samples = samples.mean(axis=1)
    if sample_rate != SAMPLE_RATE:
        divisor = np.gcd(SAMPLE_RATE, sample_rate)
        samples = signal.resample_poly(samples, SAMPLE_RATE // divisor, sample_rate // divisor)
    return samples


def mix_layers(layers: list[Layer], duration: float) -> np.ndarray:
    result = np.zeros(round(duration * SAMPLE_RATE))
    for layer in layers:
        source = decode(SOURCE / (layer.source + ".mp3"))
        start = round(layer.start * SAMPLE_RATE)
        length = round(layer.length * SAMPLE_RATE)
        positions = start + np.arange(length) * layer.speed
        if positions[-1] >= len(source):
            raise ValueError(f"{layer.source}: excerpt exceeds the recording")
        # Band-limit the source before accelerating it.
        upper = min(layer.band[1], 0.45 * SAMPLE_RATE) / max(1.0, layer.speed)
        lower = layer.band[0] / layer.speed
        filt = signal.butter(3, (lower, upper), btype="bandpass", fs=SAMPLE_RATE, output="sos")
        source = signal.sosfiltfilt(filt, source)
        clip = np.interp(positions, np.arange(len(source)), source)
        clip *= layer.gain / max(np.sqrt(np.mean(clip * clip)), 1e-8)
        attack = min(round(layer.attack * SAMPLE_RATE), len(clip) // 2)
        release = min(round(layer.release * SAMPLE_RATE), len(clip) // 2)
        clip[:attack] *= np.sin(np.linspace(0, np.pi / 2, attack)) ** 2
        clip[-release:] *= np.sin(np.linspace(np.pi / 2, 0, release)) ** 2
        offset = round(layer.offset * SAMPLE_RATE)
        indices = offset + np.arange(length)
        inside = (indices >= 0) & (indices < len(result))
        result[indices[inside]] += clip[inside]
    return result


def normalize(samples: np.ndarray, target_db: float) -> np.ndarray:
    samples = samples - np.mean(samples)
    rms = np.sqrt(np.mean(samples * samples))
    if rms > 1e-10:
        samples *= 10 ** (target_db / 20) / rms
    amplitude = np.abs(samples)
    threshold = 0.62
    peak_room = 0.27
    limited = threshold + peak_room * np.tanh((amplitude - threshold) / peak_room)
    return np.copysign(np.where(amplitude > threshold, limited, amplitude), samples)


def write_wave(path: Path, samples: np.ndarray) -> None:
    pcm = (np.clip(samples, -1.0, 1.0) * 32767).astype("<i2")
    with wave.open(str(path), "wb") as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(SAMPLE_RATE)
        file.writeframes(pcm.tobytes())


def write_metadata(path: Path) -> None:
    meta = Path(str(path) + ".meta")
    if not meta.exists():
        meta.write_text(json.dumps({"guid": str(uuid.uuid4())}, indent=2) + "\n", encoding="utf-8")


def main() -> None:
    DESTINATION.mkdir(parents=True, exist_ok=True)
    for cue, (duration, target_db, layers) in CUES.items():
        samples = normalize(mix_layers(layers, duration), target_db)
        edge = round(0.008 * SAMPLE_RATE)
        samples[:edge] *= np.linspace(0.0, 1.0, edge)
        samples[-edge:] *= np.linspace(1.0, 0.0, edge)
        wav = DESTINATION / f"{cue}.wav"
        write_wave(wav, samples)
        write_metadata(wav)

        preset = json.loads((REFERENCE / f"{cue}.sound").read_text(encoding="utf-8"))
        cue_id = uuid.uuid5(uuid.NAMESPACE_URL, f"shura-spell-vfx-arcane/{cue}")
        preset["Sounds"] = [{"Id": str(cue_id), "Path": f"spell_vfx/audio/arcane/{cue}.vsnd"}]
        # Spatial attenuation is inherited from the matching Water cue.
        sound_path = DESTINATION / f"{cue}.sound"
        sound_path.write_text(json.dumps(preset, indent=2) + "\n", encoding="utf-8")
        write_metadata(sound_path)
        rms = 20 * np.log10(max(np.sqrt(np.mean(samples * samples)), 1e-9))
        print(f"{cue:13} {len(samples)/SAMPLE_RATE:.2f}s {rms:.1f} dBFS "
              f"peak {np.max(np.abs(samples)):.3f}")


if __name__ == "__main__":
    main()
