"""Bake just the fixed home's C15 stone faces into StoneKit. No FBX or texture writes."""
import base64
import hashlib
from pathlib import Path
import struct
import textwrap
import zlib

import numpy as np
from PIL import Image


ROOT = Path(__file__).resolve().parents[2]
PROP = ROOT / "unity/Assets/Art/Props/C15_campfire_lit"
TARGET = ROOT / "unity/Assets/Scripts/World/StoneKit.cs"


# // 12-13 (QX-G, ground/stone): Decode only the four arrays of this pinned binary FBX. Refuse a new export until its component anchors have been checked.
def bake():
    raw = (PROP / "C15_campfire_lit.fbx").read_bytes()
    if hashlib.sha256(raw).hexdigest() != "63fe6d3e06c5004bd6d3c4e6b9ae65f2a5ea93b439e73b8379e738eaa9049b32":
        raise ValueError("C15 geometry changed. Recheck stone components.")

    def array(key, kind):
        tag = bytes([len(key)]) + key.encode() + kind.encode()
        start = raw.index(tag) + len(tag)
        n, packed, length = struct.unpack_from("<3I", raw, start)
        data = raw[start + 12:start + 12 + length]
        return np.frombuffer(zlib.decompress(data) if packed else data, "<" + kind, n)

    v = array("Vertices", "d").reshape(-1, 3)
    tri = array("PolygonVertexIndex", "i").reshape(-1, 3).copy()
    assert np.all(tri[:, 2] < 0) and np.all(tri[:, :2] >= 0)
    tri[:, 2] = ~tri[:, 2]
    groups = np.arange(len(v))

    def root(i):
        while groups[i] != i:
            i = groups[i]
        return i

    for a, b, c in tri:
        groups[root(a)] = groups[root(b)] = root(c)
    # // 12-13 (QX-G, ground/stone): Each anchor is an original vertex in the C15 file. The last rock also carries a leafy cluster.
    group = np.array([root(i) for i in tri[:, 0]])
    stone = np.isin(group, [130, 36, 43, 1436, 898, 793, 1938])
    leafy = group == 2244
    uv = array("UV", "d").reshape(-1, 2)[array("UVIndex", "i")].reshape(-1, 3, 2).mean(axis=1) % 1
    # // 12-13 (QX-G, ground/stone): Sample the colour at face centres with the JPEG decoder's half-size mode. Exclude green tips on the eastern stone. 建议
    with Image.open(next((PROP / "Textures").glob("*.jpg"))) as image:
        image.draft("RGB", (2048, 2048))
        assert max(image.size) <= 2048
        x, y = (uv * image.size).astype(int).T
        r, g, b = (np.asarray(image)[-1 - y, x] / 255).T
    # // 12-13 (QX-G, ground/stone): Match OutdoorSurface.SurfacePosition's fire-only height correction before fitting the inner stones. FBX Z becomes world Y.
    size = np.ptp(v, axis=0)
    unit = (v - v.min(0)) / size
    radius = np.linalg.norm(unit[:, :2] - .5, axis=1)
    u = np.clip((radius - .32) / (.46 - .32), 0, 1)
    v = v.copy()
    v[:, 2] -= np.maximum(0, unit[:, 2] - .30) * (1 - u*u*(3 - 2*u)) * .96 * size[2]
    f = v[tri]
    n = np.cross(f[:, 1] - f[:, 0], f[:, 2] - f[:, 0])
    area = np.linalg.norm(n, axis=1)
    stone |= leafy & (r - b < .16) & (np.abs(g - b) < .076) & (area > .000025)
    # // 12-13 (QX-G, ground/stone): Blend face normals for rounded light. Keep the buried underside in the average but out of the rendered wash. 建议
    normals = np.zeros_like(v)
    for j in range(3):
        np.add.at(normals, tri[stone, j], n[stone])
    normals /= np.maximum(1e-10, np.linalg.norm(normals, axis=1, keepdims=True))
    take = stone & (n[:, 2] > -.78 * area) & (f[:, :, 2].max(1) > .012)
    ids, faces = np.unique(tri[take][:, ::-1].reshape(-1), return_inverse=True)
    pos, normal = v[ids], normals[ids]
    # // 12-13 (QX-G, ground/stone): Lift a thin colour layer along the original stone normals. Darken the inward slopes and return pale ash at the foot. 建议
    radius = np.linalg.norm(pos[:, :2], axis=1)
    inward = np.clip(-(pos[:, :2] * normal[:, :2]).sum(1) / radius, 0, 1)
    soot = np.clip(.62 * inward + (.39 - radius) * 4.1, 0, 1)
    ash = np.clip((.065 - pos[:, 2]) * 19, 0, 1) * np.clip(.5 + .46 * np.sin(36 * pos[:, 0] + 27 * pos[:, 1]), 0, 1)
    value = 137 + 22 * normal[:, 2] - 50 * soot + 25 * ash + 5 * np.sin(15 * pos[:, 1])
    # // 12-13 (QX-G, ground/stone): Local coordinates in signed 1/32768 units, one byte of warm grey and clockwise 16-bit faces for Unity's handedness. 建议
    points = np.zeros(len(ids), dtype=[("p", "<i2", 3), ("value", "u1")])
    # // 12-13 (QX-G, ground/stone): Keep the offset under one close-view pixel to preserve the little leaves and log ends. 建议
    points["p"] = np.rint((pos + .0016 * normal) * 32768)
    points["value"] = np.rint(value)
    assert len(ids) < 512 and faces.size < 600 * 3 and np.isfinite(value).all()
    print(f"C15 stone wash: {len(ids)} vertices, {faces.size // 3} triangles")
    return struct.pack("<H", len(ids)) + points.tobytes() + faces.astype("<u2").tobytes()


# // 12-13 (QX-G, ground/stone): Replace only this named stone payload. Preserve other generated regions and the file's line endings. 建议
if __name__ == "__main__":
    src = TARGET.read_bytes()
    nl = "\r\n" if b"\r\n" in src else "\n"
    start = src.index(b"        const string HearthFaces =") + len(b"        const string HearthFaces =")
    end = src.index(b";", start)
    data = textwrap.wrap(base64.b64encode(bake()).decode(), 112)
    body = nl + (" +" + nl).join('            "' + row + '"' for row in data)
    TARGET.write_bytes(src[:start] + body.encode() + src[end:])
