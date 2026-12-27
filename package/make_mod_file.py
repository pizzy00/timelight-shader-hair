#!/usr/bin/env python3
"""Generate minimal Kenshi FCS format-16 .mod header file for KlsShaderHair."""
import os
import struct
import sys


def write_string(buf: bytearray, s: str):
    b = s.encode("utf-8")
    buf += struct.pack("<i", len(b))
    buf += b


def make_mod(out_path: str, author: str, desc: str):
    buf = bytearray()
    buf += struct.pack("<i", 16)
    buf += struct.pack("<i", 1)
    write_string(buf, author)
    write_string(buf, desc)
    write_string(buf, "")
    write_string(buf, "")
    buf += struct.pack("<ii", 0, 0)
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    with open(out_path, "wb") as f:
        f.write(buf)
    print(f"Wrote {out_path} ({len(buf)} bytes)")


if __name__ == "__main__":
    dst = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "KlsShaderHair.mod")
    make_mod(
        dst,
        "TimeLight / BeepIsTooStrong",
        "TimeLight Shader Hair [MeitouClient Only] 1.0.0 (Beta / WIP). zero-mesh Vulkan GLSL GPU strand hair, jaw-tracked beards, Marschner anisotropic shading, XPBD / experimental NeDO physics, and native depth-buffer occlusion. Requires MeitouClient 0.54.0.",
    )

