# // 12-13 (QX-G, ground/stone): Recheck density from the shipped C# payload, independently of Unity. 建议
"""Run with python -B tools/art/qxg_measure.py. No game files are written."""
import math
from pathlib import Path
import re
import numpy as np

assets = Path(__file__).resolve().parents[2] / "unity/Assets"
source = (assets / "Scripts/World/StoneKit.cs").read_text(encoding="utf-8")


# // 12-13 (QX-G, ground/stone): Include undersides like the audit. Drop only appended plants. 建议
def mesh(index):
    def raw(kind):
        match = re.search(rf"\b{index} => new {kind}\[\] \{{([^}}]+)\}}", source)
        return np.fromstring(match[1].rstrip(' \r\n\t,'), dtype=int, sep=',')
    data = raw("byte").astype(np.uint8)
    count = int(data[0])
    profile = raw("short") / 20000
    pos = data[1:1+8*count].reshape(-1, 8)[:, :6].copy().view("<i2") / 20000
    idx = data[1+8*count:].reshape(-1, 3)
    assert idx.max() < count and len(idx) == 2*count-4
    return pos, idx, profile[1]


# // 12-13 (QX-G, ground/stone): The small unsculpted stones use four rings and two poles. Match the seeded turn after the old bump draws. 建议
def pebble(index):
    profile = re.search(rf"\b{index} => new short\[\] \{{([^}}]+)\}}", source)
    base, peak, *rim = np.fromstring(profile[1].rstrip(' \r\n\t,'), sep=',') / 20000
    seq = [0]*56
    seq[55] = 161803398 - 7919*(index+1)
    a, b = seq[55], 1
    for j in range(1, 55):
        seq[(21*j) % 55] = b
        a, b = b, (a-b) % 2147483647
    for _ in range(4):
        for j in range(1, 56):
            seq[j] = (seq[j]-seq[1+(j+30) % 55]) % 2147483647
    for j in range(1, 50):
        seq[j] = (seq[j]-seq[1+(j+20) % 55]) % 2147483647
    turn = seq[49]*2*math.pi/2147483647
    pos = [(0, peak, 0), (0, base, 0)]
    paint, faces = [.50, .13], []
    for i, (x, z) in enumerate(np.reshape(rim, (-1, 2))):
        angle = 2*math.pi*i/24 + turn
        cut, back = max(0, math.cos(angle)), max(0, math.cos(angle+2.15))
        high = peak*(.96-.19*cut-.09*back)
        width = .96-.11*cut-.06*back
        a, b = len(pos), 2+4*((i+1) % 24)
        for scale, h in [(width-.20, high), (width-.027, high-.10*math.hypot(x, z)), (1, peak*.32), (.83, base)]:
            pos.append((x*scale, h, z*scale))
        paint.extend([.49, .46, .36, .19])
        faces.extend([(0, b, a), (1, a+3, b+3)])
        for k in range(3):
            faces.extend([(a+k, b+k, a+k+1), (b+k, b+k+1, a+k+1)])
    return np.asarray(pos), np.asarray(faces), np.asarray(paint)


# // 12-13 (QX-G, ground/stone): Use the world area, never a count of triangles, to weight the tails. 建议
def measure(index, small=False):
    pos, idx, peak = pebble(index) if small else mesh(index)
    v = pos[idx]
    edges = v[:, 1:] - v[:, :1]
    normal = np.cross(*edges.transpose(1, 0, 2))
    area = np.linalg.norm(normal, axis=1)
    assert np.all(area > 0)
    x, y, z = v.transpose(2, 0, 1)
    # // 12-13 (QX-G, ground/stone): Satellite paint was indexed by ring. Neither dry path uses a water-line transform. 建议
    if small:
        old = np.stack((.11*x, peak[idx]+.14*z), axis=2)
    else:
        old = np.stack((.42*x-.31*z+.10*y, np.clip(.19+.26*y/peak+.135*z+.08*x, .12, .54)), axis=2)
    # // 12-13 (QX-G, ground/stone): Match the continuous side wrap and split at its integer seam, with a planar cap. 建议
    mid = (pos.max(0)+pos.min(0))*.5
    turned = np.arctan2(z-mid[2], x-mid[0])/(2*np.pi)+.5
    turned += (np.ptp(turned, axis=1)[:, None] > .5) & (turned < .5)
    # // 12-13 (QX-G, ground/stone): Include sloping pole crossings in the cap. 建议
    cap = (np.abs(normal[:, 1:2]) >= .78 * area[:, None]) | (np.ptp(turned, axis=1)[:, None] > .5)
    yr = (y-pos[:, 1].min()) / np.ptp(pos[:, 1])
    zr = (z-mid[2]) / np.ptp(pos[:, 2])
    uv = np.stack((np.where(cap, .30*x, turned), np.where(cap, .35+.36*zr, .12+.42*yr)), axis=2)
    assert uv[:, :, 1].min() >= .11999 and uv[:, :, 1].max() <= .54001
    assert np.ptp(uv[:, :, 0], axis=1).max() <= .50

    def stats(coords):
        tex = (coords[:, 1:] - coords[:, :1])*[1024, 512]
        density = np.sqrt(np.abs(np.linalg.det(tex))/area)
        order = density.argsort()
        quantiles = density[order][np.searchsorted(np.cumsum(area[order]), area.sum()*np.array([.1, .5, .9]))]
        rms = np.sqrt(np.average(density*density, weights=area))
        return (rms, *quantiles)
    a, b = stats(old), stats(uv)
    assert b[1] >= 150, (index, b)
    print(f"{index:2} {len(pos)}v {len(idx)}t", *[tuple(round(q) for q in vals) for vals in (a, b)])


# // 12-13 (QX-G, ground/stone): Independent projected footprint at the foot and frame centre, without camera collisions. 建议
def footprint(height):
    pitch, distance, lift = .34, 6.875, 52/48
    focal = height*.5/math.tan(math.radians(25))
    depth = distance + lift*math.sin(pitch)
    across = focal/depth
    along = focal*(distance*math.sin(pitch)+lift)/depth**2
    centre = focal/(distance+lift/math.sin(pitch))
    print("foot, centre", height, *(round(p, 2) for p in (across, along, centre, centre*math.sin(pitch))))
    for density in (16, 32, 205, 228, 238, 256, 267, 287, 314, 379, 410, 461, 512, 759):
        print(density, *(round(max(0, math.log2(density/d)), 2) for d in (across, along)))


if __name__ == "__main__":
    # // 12-13 (QX-G, ground/stone): The unit dry proxy is reported before object scaling. 建议
    for small in (False, True):
        print("pebbles" if small else "boulders", "old / new RMS P10 P50 P90")
        for i in range(12):
            measure(i, small)
    for h in (900, 1080):
        footprint(h)
