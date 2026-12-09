"""Convert the inline RGBA16F payload of Unreal's 32³ vector field to RGB16F."""

import argparse
import struct
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("asset", type=Path, help="Path to TilingCurl32.uasset")
    args = parser.parse_args()

    package = args.asset.read_bytes()
    payload_size = 32 ** 3 * 8
    payload_start = len(package) - 4 - payload_size
    if (
        payload_start < 20
        or package[-4:] != bytes.fromhex("c1832a9e")
        or struct.unpack_from("<iiiq", package, payload_start - 20)
        != (1, payload_size, payload_size, 0)
    ):
        parser.error("Expected the inline 32³ RGBA16F bulk data of TilingCurl32.")

    payload = memoryview(package)[payload_start:-4]
    vectors = bytearray()
    for offset in range(0, len(payload), 8):
        vectors.extend(payload[offset:offset + 6])

    root = Path(__file__).resolve().parents[4]
    output = root / "Assets/Resources/vfx/fire/tiling-curl32.bin"
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_bytes(vectors)
    print(output)


if __name__ == "__main__":
    main()
