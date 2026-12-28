"""Draws doors out of boards, tubes and gears, and writes them as .timbermesh with the names of stock materials.
No game file is used or copied. 1 is one tile; x right, y up, and a door looks to -z (the game's own directions)."""
import math
import struct
import zlib

import numpy as np

TAU = 2 * math.pi


def v(*p): return np.array(p, float)
def unit(a): return a / max(np.linalg.norm(a), 1e-12)


class Part:
    """One node of the model. `at` is the point it turns around or shrinks to; faces are given in door space."""

    def __init__(self, name, at=(0, 0, 0)):
        self.name, self.at, self.faces, self.group = name, v(*at), [], 0

    def face(self, pts, uv, material, out, shade=1.):
        """The game draws only the front of a face: seen from there the corners run clockwise."""
        pts, uv = np.array(pts, float), np.array(uv, float)
        n = sum((np.cross(pts[k] - pts[0], pts[k + 1] - pts[0]) for k in range(1, len(pts) - 1)), v(0, 0, 0))
        if np.linalg.norm(n) < 1e-10: return
        shade = np.broadcast_to(shade, len(pts)).copy()
        if n @ np.array(out, float) < 0: pts, uv, shade = pts[::-1], uv[::-1], shade[::-1]
        self.faces.append((pts, uv, material, shade, self.group))

    def board(self, outline, z, thick, material, lane=0, along='y', bevel=.006, shade=1., scale=.62, skin='wood', start=.02):
        """A plank with a convex outline in the plane of the door, from z (its back) to z - thick. The painted plank covers its whole width."""
        p = np.array(outline, float)
        mid = p.mean(0)
        size = p.max(0) - p.min(0)
        inner = mid + (p - mid) * (1 - 2 * bevel / np.maximum(size, 1e-6))
        a = 1 if along == 'y' else 0
        lo = p.min(0)

        def uv(q):
            if skin == 'wood':      # eight painted planks stand side by side in the lower left quarter of the picture
                return [(lane % 8 + .06 + .88 * (q[1 - a] - lo[1 - a]) / size[1 - a]) / 16, start + (q[a] - lo[a]) * scale]
            return [skin[0] + (q[0] - lo[0]) * scale, skin[1] + (q[1] - lo[1]) * scale]

        def low(q): return shade * (.82 + .18 * min(1, max(0, q[1]) / .25))      # a little darker near the ground, as stock walls are
        self.group += 1
        front, back = z - thick, z
        self.face([(*q, front) for q in inner], [uv(q) for q in inner], material, (0, 0, -1), [low(q) for q in inner])
        self.face([(*q, back) for q in inner], [uv(q) for q in inner], material, (0, 0, 1), [low(q) * .8 for q in inner])
        for k in range(len(p)):
            j = (k + 1) % len(p)
            out2 = np.append((p[k] + p[j]) / 2 - mid, 0)
            edge = p[j] - p[k]
            side = unit(np.array([edge[1], -edge[0], 0])); side = side if side @ out2 > 0 else -side
            for (q0, z0), (q1, z1), n, s in (((inner, front), (p, front + bevel), side + v(0, 0, -1), 1.08), ((p, front + bevel), (p, back - bevel), side, .85), ((p, back - bevel), (inner, back), side + v(0, 0, 1), .8)):
                self.face([(*q0[k], z0), (*q0[j], z0), (*q1[j], z1), (*q1[k], z1)], [uv(q0[k]), uv(q0[j]), uv(q1[j]), uv(q1[k])], material, n, [low(q) * s for q in (q0[k], q0[j], q1[j], q1[k])])

    def turned(self, axis_at, profile, material, sides=10, skin=(.03, .54), scale=.62, shade=1., flat=False):
        """A round thing along x: profile is (x, radius) from left to right."""
        c = v(*axis_at)
        ring = lambda x, r: [c + v(x, r * math.cos(k / sides * TAU), r * math.sin(k / sides * TAU)) for k in range(sides)]
        if not flat: self.group += 1
        for (x0, r0), (x1, r1) in zip(profile, profile[1:]):
            if flat: self.group += 1
            a, b = ring(x0, r0), ring(x1, r1)
            for k in range(sides):
                j = (k + 1) % sides
                t0, t1 = k / sides * TAU * max(r0, r1), (k + 1) / sides * TAU * max(r0, r1)
                pts = [a[k], b[k], b[j], a[j]]
                out = np.mean(pts, 0) - c - v((x0 + x1) / 2, 0, 0) + v(r0 - r1, 0, 0) * 3 if abs(r1 - r0) > 1e-9 else np.mean(pts, 0) - c - v((x0 + x1) / 2, 0, 0)
                if abs(x1 - x0) < 1e-9: out = v(1 if r1 < r0 else -1, 0, 0)
                s = skin
                if r0 < 1e-9 or r1 < 1e-9:
                    q = [[s[0] + .1 + (w - c)[1] * scale, s[1] + .1 + (w - c)[2] * scale] for w in pts]
                else:
                    q = [[s[0] + t0 * scale, s[1] + (x0 - profile[0][0]) * scale], [s[0] + t0 * scale, s[1] + (x1 - profile[0][0]) * scale + abs(r1 - r0) * scale],
                         [s[0] + t1 * scale, s[1] + (x1 - profile[0][0]) * scale + abs(r1 - r0) * scale], [s[0] + t1 * scale, s[1] + (x0 - profile[0][0]) * scale]]
                self.face(pts, q, material, out, shade)

    def gear(self, at, r, thick, teeth, material, skin=(.03, .54), scale=.62):
        """A toothed wheel on an axis along x."""
        c = v(*at); ring = []
        for k in range(teeth):
            for d, f in ((-.32, .76), (-.17, 1.), (.17, 1.), (.32, .76)):
                t = (k + d) / teeth * TAU
                ring.append(v(0, math.cos(t), math.sin(t)) * r * f)
        for side in (-1, 1):
            self.group += 1
            for k in range(len(ring)):
                j = (k + 1) % len(ring); o = v(side * thick / 2, 0, 0)
                pts = [c + o, c + o + ring[k], c + o + ring[j]]
                self.face(pts, [[skin[0] + .1 + (p - c)[1] * scale, skin[1] + .1 + (p - c)[2] * scale] for p in pts], material, (side, 0, 0), [.7, 1.1, 1.1])
        for k in range(len(ring)):
            self.group += 1
            j = (k + 1) % len(ring); o = v(thick / 2, 0, 0)
            pts = [c - o + ring[k], c + o + ring[k], c + o + ring[j], c - o + ring[j]]
            w = np.linalg.norm(ring[k] - ring[j]) * scale
            self.face(pts, [[*skin], [skin[0] + thick * scale, skin[1]], [skin[0] + thick * scale, skin[1] + w], [skin[0], skin[1] + w]], material, (ring[k] + ring[j]) - v(0, 0, 0), .9)

    def stud(self, x, y, z, r, material, skin=(.03, .54), shade=1.1):
        """A rivet or a knob on the front."""
        self.group += 1
        n = 6
        ring = [(x + r * math.cos(k / n * TAU), y + r * math.sin(k / n * TAU), z) for k in range(n)]
        top = [(x + r * .6 * math.cos(k / n * TAU), y + r * .6 * math.sin(k / n * TAU), z - r * .6) for k in range(n)]
        uv = lambda q: [skin[0] + .02 + (q[0] - x) * .6, skin[1] + .02 + (q[1] - y) * .6]
        self.face(top, [uv(q) for q in top], material, (0, 0, -1), shade)
        for k in range(n):
            j = (k + 1) % n
            q = [ring[k], ring[j], top[j], top[k]]
            self.face(q, [uv(w) for w in q], material, np.mean(q, 0) - v(x, y, z), shade * .9)

    def pane(self, outline, z, material, box, shade=1.):
        """Flat glass that shows a piece of a picture, on both sides."""
        p = np.array(outline, float); lo, size = p.min(0), np.ptp(p, 0)
        uv = [[box[0] + (q[0] - lo[0]) / size[0] * (box[2] - box[0]), box[1] + (q[1] - lo[1]) / size[1] * (box[3] - box[1])] for q in p]
        self.group += 1
        self.face([(*q, z) for q in p], uv, material, (0, 0, -1), shade)

    def triangles(self): return sum(len(f[0]) - 2 for f in self.faces)

    def bytes(self):
        flat = [unit(sum(np.cross(p[k] - p[0], p[k + 1] - p[0]) for k in range(1, len(p) - 1))) for p, *_ in self.faces]
        near = {}
        for f, (p, _, _, _, g) in enumerate(self.faces):
            for q in p: near.setdefault((g, *np.round(q, 4)), []).append(f)
        P, N, T, U, C, meshes = [], [], [], [], [], {}
        for f, (p, uv, material, shade, g) in enumerate(self.faces):
            e1, e2, d1, d2 = p[1] - p[0], p[2] - p[0], uv[1] - uv[0], uv[2] - uv[0]
            det = d1[0] * d2[1] - d2[0] * d1[1]; det = det if abs(det) > 1e-12 else 1e-12
            t0, b0 = (e1 * d2[1] - e2 * d1[1]) / det, (e2 * d1[0] - e1 * d2[0]) / det
            base = len(P)
            for q, w, s in zip(p, uv, shade):
                n = unit(sum(flat[o] for o in near[(g, *np.round(q, 4))] if flat[o] @ flat[f] > .45))
                t = unit(t0 - n * (t0 @ n))
                P.append(q - self.at); N.append(n); U.append(w); T.append((*t, 1. if np.cross(n, t) @ b0 > 0 else -1.)); C.append((*[min(1, s)] * 3, 1.))
            ix = meshes.setdefault(material, [])
            for k in range(1, len(p) - 1): ix += (base, base + k, base + k + 1)
        node = num(1, -1) + data(2, self.name.encode()) + data(3, b''.join(real(i + 1, x) for i, x in enumerate(self.at))) + data(4, real(4, 1)) + data(5, real(1, 1) + real(2, 1) + real(3, 1)) + num(6, len(P))
        for prop, dim, vals in (('position', 3, P), ('normal', 3, N), ('tangent', 4, T), ('uv0', 2, U), ('color', 4, C)):
            node += data(7, data(1, prop.encode()) + num(2, 4) + num(3, dim) + data(4, np.array(vals, '<f4').tobytes()))
        for material, ix in meshes.items(): node += data(8, data(1, b''.join(map(varint, ix))) + data(2, material.encode()))
        return data(3, node)


def varint(n):
    n &= (1 << 64) - 1; out = bytearray()
    while n > 127: out.append(n & 127 | 128); n >>= 7
    out.append(n); return bytes(out)
def num(f, n): return varint(f << 3) + varint(n)
def data(f, b): return varint(f << 3 | 2) + varint(len(b)) + b
def real(f, x): return varint(f << 3 | 5) + struct.pack('<f', x)


def write(path, parts):
    with open(path, 'wb') as out: out.write(zlib.compress(b''.join(part.bytes() for part in parts), 6))
