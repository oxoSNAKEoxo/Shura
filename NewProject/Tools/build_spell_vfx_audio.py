"""Build SpellVfx looping and extended-tail WAV assets from real CC0 field recordings.

Sources (all CC0 / Public Domain, verified on OpenGameArt.org):
- Fire flame loop & dash tail: "Fireplace Sound Loop" by PagDev (fire.wav, 29.26 s, CC0)
  https://opengameart.org/content/fireplace-sound-loop
- Fire crackle loop: "Fire Crackling" by AntumDeluge (fire-1.wav, 2.87 s, CC0)
  https://opengameart.org/content/fire-crackling
- Lightning zone/aura loops: "Electricity Game Sound Pack" by faxcorp
  (shieldloop.wav, crackleelectricityloop.wav, CC0)
  https://opengameart.org/content/electricity-game-sound-pack
- Water zone loop: "40 CC0 Water / Splash / Slime SFX"
  (loop_water_02.ogg, CC0)
  https://opengameart.org/content/40-cc0-water-splash-slime-sfx
- Water aura & tether loops: "Underwater or Space Engine Rumble" by gmason
  (underwater_or_space_engine_0.ogg, CC0 — real ocean recording low-passed at 200 Hz / 100 Hz)
  https://opengameart.org/content/underwater-or-space-engine-rumble
  blended with CC0 wave_02.flac for subtle flowing motion on tether.
- Lightning one-shot tails: existing local Assets/audio/techniques/lightning/*.wav
  (extended to preserve natural decay tails so overlapping pulses never chop).
"""

from __future__ import annotations

import io
import os
import struct
import subprocess
import wave
from pathlib import Path

import numpy as np
from scipy import signal

SR = 44100
ROOT = Path(__file__).resolve().parents[2]
AUDIO_ROOT = ROOT / "Assets" / "spell_vfx" / "audio"
SHURA_AUDIO = ROOT / "Assets" / "audio" / "techniques"
CC0_DIR = Path(
    os.environ.get(
        "SPELL_VFX_CC0_DIR",
        r"C:\Users\Clement\.gemini\antigravity\brain\ed4c9bfc-4da9-430d-8500-b76fdbb309f3\scratch\cc0_audio",
    )
)


def decode_audio_mono(path: Path, sr: int = SR) -> np.ndarray:
    """Decode any audio file (.wav/.ogg/.flac/.mp3) to 44.1 kHz mono float64 via ffmpeg."""
    cmd = [
        "ffmpeg",
        "-v",
        "error",
        "-i",
        str(path),
        "-f",
        "f32le",
        "-acodec",
        "pcm_f32le",
        "-ac",
        "1",
        "-ar",
        str(sr),
        "-",
    ]
    proc = subprocess.run(cmd, capture_output=True, check=True)
    return np.frombuffer(proc.stdout, dtype=np.float32).astype(np.float64)


def butter_high(x: np.ndarray, cutoff: float, order: int = 2) -> np.ndarray:
    sos = signal.butter(order, max(1e-4, cutoff / (0.5 * SR)), btype="highpass", output="sos")
    return signal.sosfilt(sos, x)


def butter_low(x: np.ndarray, cutoff: float, order: int = 2) -> np.ndarray:
    sos = signal.butter(order, min(0.999, cutoff / (0.5 * SR)), btype="lowpass", output="sos")
    return signal.sosfilt(sos, x)


def normalize(x: np.ndarray, peak: float = 0.85) -> np.ndarray:
    x = x - np.mean(x)
    m = float(np.max(np.abs(x)))
    if m < 1e-12:
        return x
    return x * (peak / m)


def make_seamless_loop(x: np.ndarray, fade_seconds: float = 0.35) -> np.ndarray:
    """Equal-power wrap crossfade so the loop end flows cleanly into the start."""
    fade = int(round(fade_seconds * SR))
    if fade <= 0 or fade * 2 >= len(x):
        return x
    body = x[:-fade].copy()
    tail = x[-fade:]
    t = np.linspace(0.0, 1.0, fade, endpoint=False)
    fade_in = np.sin(0.5 * np.pi * t)
    fade_out = np.cos(0.5 * np.pi * t)
    body[:fade] = body[:fade] * fade_in + tail * fade_out
    return body


def tile_seamless(x: np.ndarray, target_seconds: float, fade_seconds: float = 0.12) -> np.ndarray:
    """Extend a short real recording cleanly with equal-power overlap-add until target_seconds."""
    target_n = int(round(target_seconds * SR))
    if len(x) >= target_n:
        return x[:target_n]
    fade = min(int(round(fade_seconds * SR)), len(x) // 4)
    step = len(x) - fade
    out = np.zeros(target_n + len(x), dtype=np.float64)
    t = np.linspace(0.0, 1.0, fade, endpoint=False)
    fi = np.sin(0.5 * np.pi * t)
    fo = np.cos(0.5 * np.pi * t)
    pos = 0
    first = True
    while pos < target_n:
        seg = x.copy()
        if not first and fade > 0:
            seg[:fade] *= fi
            out[pos : pos + fade] *= fo
        out[pos : pos + len(seg)] += seg
        pos += step
        first = False
    return make_seamless_loop(out[: target_n + fade], fade_seconds=fade_seconds)


def write_wav(path: Path, samples: np.ndarray, sample_rate: int = SR, loop: bool = False) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    clipped = np.clip(samples, -1.0, 1.0)
    pcm = (clipped * 32767.0).astype("<i2")
    raw_data = pcm.tobytes()

    buf = io.BytesIO()
    with wave.open(buf, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sample_rate)
        wf.writeframes(raw_data)

    wav_bytes = bytearray(buf.getvalue())
    if loop:
        n_samples = len(pcm)
        sample_period_ns = int(round(1_000_000_000 / sample_rate))
        smpl_payload = struct.pack(
            "<9I6I",
            0, 0, sample_period_ns, 60, 0, 0, 0,
            1, 0, 0, 0, 0, n_samples - 1, 0, 0,
        )
        chunk = b"smpl" + struct.pack("<I", len(smpl_payload)) + smpl_payload
        wav_bytes.extend(chunk)
        wav_bytes[4:8] = struct.pack("<I", len(wav_bytes) - 8)

    path.write_bytes(wav_bytes)

    dur = len(pcm) / sample_rate
    peak = float(np.max(np.abs(clipped)))
    seam = float(abs(clipped[0] - clipped[-1])) if loop else 0.0
    print(f"OK  {path.relative_to(ROOT)}  dur={dur:.2f}s  peak={peak:.3f}  loop={loop}  seam={seam:.4f}")


def build_lightning_one_shot(
    src_name: str,
    target_dur: float,
    highpass_hz: float | None = None,
    fade_out_s: float = 0.18,
    start_s: float = 0.0,
) -> np.ndarray:
    x = decode_audio_mono(SHURA_AUDIO / "lightning" / src_name)
    i0 = int(round(start_s * SR))
    n = int(round(target_dur * SR))
    seg = x[i0 : i0 + n].copy()
    if len(seg) < n:
        seg = np.pad(seg, (0, n - len(seg)))
    if highpass_hz is not None:
        seg = butter_high(seg, highpass_hz, order=2)
    fi = min(int(0.004 * SR), len(seg))
    seg[:fi] *= np.linspace(0.0, 1.0, fi)
    fo = min(int(fade_out_s * SR), len(seg))
    seg[-fo:] *= np.linspace(1.0, 0.0, fo) ** 1.6
    return normalize(seg, peak=0.86)


def main() -> None:
    if not CC0_DIR.exists():
        raise FileNotFoundError(f"CC0 source directory not found: {CC0_DIR}")

    # --- FIRE (real CC0 recordings) ---
    fire_long = decode_audio_mono(CC0_DIR / "fire.wav")
    # Pick a clean 10.5s burning section (skipping initial second), gently low-passed so it serves as warm flame bed.
    fire_bed_raw = fire_long[int(2.0 * SR) : int(12.5 * SR)]
    fire_flame = normalize(make_seamless_loop(butter_low(fire_bed_raw, 2800.0, order=2), fade_seconds=0.5), peak=0.82)
    write_wav(AUDIO_ROOT / "fire" / "flame-loop.wav", fire_flame, loop=True)

    # Real fire crackling (high-passed slightly so it layers cleanly on top of flame-loop without muddying lows).
    crackle_raw = decode_audio_mono(CC0_DIR / "fire-1.wav")
    crackle_hp = butter_high(crackle_raw, 380.0, order=2)
    fire_crackle = normalize(make_seamless_loop(crackle_hp, fade_seconds=0.25), peak=0.82)
    write_wav(AUDIO_ROOT / "fire" / "crackle-loop.wav", fire_crackle, loop=True)

    # Fire dash: punchy 0.78s excerpt from real burning fire with swell + smooth decaying tail.
    dash_n = int(round(0.78 * SR))
    dash_src = fire_long[int(13.0 * SR) : int(13.0 * SR) + dash_n].copy()
    t_d = np.linspace(0.0, 1.0, dash_n)
    dash_env = np.clip(t_d / 0.08, 0.0, 1.0) * (np.exp(-3.2 * np.maximum(0.0, t_d - 0.14)))
    dash_env[-int(0.10 * SR) :] *= np.linspace(1.0, 0.0, int(0.10 * SR)) ** 1.4
    write_wav(AUDIO_ROOT / "fire" / "dash.wav", normalize(dash_src * dash_env, peak=0.85), loop=False)

    # --- LIGHTNING (real CC0 loops + real Shura tails) ---
    shield = normalize(decode_audio_mono(CC0_DIR / "shieldloop.wav"), peak=0.80)
    crackle_e = normalize(decode_audio_mono(CC0_DIR / "crackleelectricityloop.wav"), peak=0.80)

    zone_shield = tile_seamless(shield, target_seconds=4.0, fade_seconds=0.08)
    zone_crackle = tile_seamless(butter_high(crackle_e, 450.0, order=2), target_seconds=4.0, fade_seconds=0.05)
    # Mix carefully so the storm hum carries the bed with subtle electric texture.
    n_z = min(len(zone_shield), len(zone_crackle))
    lightning_zone = normalize(zone_shield[:n_z] * 0.78 + zone_crackle[:n_z] * 0.30, peak=0.80)
    write_wav(AUDIO_ROOT / "lightning" / "zone-loop.wav", lightning_zone, loop=True)

    # Aura / tether bed: crisp real crackle loop + light underlying hum.
    aura_crackle = tile_seamless(crackle_e, target_seconds=3.0, fade_seconds=0.04)
    aura_hum = tile_seamless(shield, target_seconds=3.0, fade_seconds=0.08)
    n_a = min(len(aura_crackle), len(aura_hum))
    lightning_aura = normalize(aura_crackle[:n_a] * 0.65 + aura_hum[:n_a] * 0.45, peak=0.80)
    write_wav(AUDIO_ROOT / "lightning" / "aura-loop.wav", lightning_aura, loop=True)

    write_wav(
        AUDIO_ROOT / "lightning" / "zone-pulse.wav",
        build_lightning_one_shot("impact.wav", target_dur=0.95, fade_out_s=0.18),
        loop=False,
    )
    write_wav(
        AUDIO_ROOT / "lightning" / "tether-pulse.wav",
        build_lightning_one_shot("impact.wav", target_dur=0.80, highpass_hz=320.0, fade_out_s=0.18),
        loop=False,
    )
    write_wav(
        AUDIO_ROOT / "lightning" / "dash.wav",
        build_lightning_one_shot("cast.wav", target_dur=0.65, fade_out_s=0.25, start_s=0.04),
        loop=False,
    )

    # --- WATER (real CC0 loops) ---
    water_pack = CC0_DIR / "water_pack"
    w_zone = normalize(make_seamless_loop(decode_audio_mono(water_pack / "loop_water_02.ogg"), fade_seconds=0.40), peak=0.80)
    write_wav(AUDIO_ROOT / "water" / "zone-loop.wav", w_zone, loop=True)

    underwater_full = decode_audio_mono(CC0_DIR / "underwater_or_space_engine_0.ogg")
    underwater_raw = underwater_full[int(0.5 * SR) : int(8.5 * SR)] if len(underwater_full) > int(8.5 * SR) else underwater_full
    underwater_filt = butter_low(butter_high(underwater_raw, 45.0, order=2), 550.0, order=2)
    w_aura = normalize(make_seamless_loop(underwater_filt, fade_seconds=0.50), peak=0.75)
    write_wav(AUDIO_ROOT / "water" / "aura-loop.wav", w_aura, loop=True)

    tether_base_raw = underwater_full[int(10.0 * SR) : int(18.0 * SR)]
    tether_base = normalize(butter_low(butter_high(tether_base_raw, 55.0, order=2), 1100.0, order=2), peak=0.80)
    wave_raw = decode_audio_mono(CC0_DIR / "wave_02.flac")
    wave_filt = butter_low(butter_high(wave_raw, 120.0, order=2), 1600.0, order=2)
    wave_bed = normalize(tile_seamless(wave_filt, target_seconds=8.0, fade_seconds=0.45), peak=0.80)
    n_t = min(len(tether_base), len(wave_bed))
    w_tether = normalize(make_seamless_loop(tether_base[:n_t] * 0.72 + wave_bed[:n_t] * 0.28, fade_seconds=0.50), peak=0.78)
    write_wav(AUDIO_ROOT / "water" / "tether-loop.wav", w_tether, loop=True)

    print("ALL REAL CC0 AUDIO ASSETS BUILT SUCCESSFULLY.")


if __name__ == "__main__":
    main()
