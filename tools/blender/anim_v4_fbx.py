"""Edit animation curves in the original FBX object graph, keeping rig and take IDs."""
from array import array
from collections import Counter, defaultdict
from copy import deepcopy
import json
from pathlib import Path
import re
import shutil

import numpy as np
from io_scene_fbx import encode_bin, parse_fbx
from rig_v4_fbx import encode_element


HERE = Path(__file__).resolve().parent
SOURCE = HERE.parents[1] / "unity/Assets/Art/Characters/H01_hero/H01_hero.fbx"
OUT = HERE.parents[1] / "art/raw/anim_v4/H01_hero"
TARGET = OUT / SOURCE.name
FPS = 24
SECOND = 46186158000
KINDS = (b"Lcl Translation", b"Lcl Rotation", b"Lcl Scaling")
AXES = (b"d|X", b"d|Y", b"d|Z")


def child(node, key):
    return next(c for c in node.elems if c.id == key)


def label(node):
    return node.props[1].split(b"\x00\x01")[0].decode()


def aliases():
    text = SOURCE.with_suffix(".fbx.meta").read_text(encoding="utf-8")
    return {name: json.loads(take) if take.startswith('"') else take
            for name, take in re.findall(r"^      name: (.+)\n      takeName: (.+)$", text, re.M)}


class AnimationFile:
    def __init__(self, source):
        self.root, self.version = parse_fbx.parse(str(source))
        self.objects = child(self.root, b"Objects").elems
        self.links = child(self.root, b"Connections").elems
        self.takes = child(self.root, b"Takes").elems
        self.ids = {o.props[0]: o for o in self.objects}
        self.by_parent = defaultdict(list)
        self.by_child = defaultdict(list)
        for conn in self.links:
            self.by_parent[conn.props[2]].append(conn)
            self.by_child[conn.props[1]].append(conn)
        self.models = {label(o): o for o in self.objects if o.id == b"Model"}
        self.stacks = {label(o): o for o in self.objects if o.id == b"AnimationStack"}
        self.next_id = max(self.ids) + 1

    def channels(self, take):
        stack = self.stacks[take]
        layer, = self.by_parent[stack.props[0]]
        layer_id = layer.props[1]
        channels = {}
        for entry in self.by_parent[layer_id]:
            node_id = entry.props[1]
            model, = (c for c in self.by_child[node_id] if c.props[0] == b"OP")
            name = label(self.ids[model.props[2]])
            for c in self.by_parent[node_id]:
                channels[name, KINDS.index(model.props[3]), AXES.index(c.props[3])] = self.ids[c.props[1]]
        return channels

    def pose(self, channels, frame):
        result = {}
        for (name, kind, axis), curve in channels.items():
            values = result.setdefault(name, np.empty((3, 3)))
            values[kind, axis] = np.interp(frame * SECOND / FPS, child(curve, b"KeyTime").props[0],
                                           child(curve, b"KeyValueFloat").props[0])
        return result

    def parent_names(self):
        return {name: label(self.ids[c.props[2]]) for name, model in self.models.items()
                for c in self.by_child[model.props[0]]
                if c.props[0] == b"OO" and c.props[2] in self.ids and self.ids[c.props[2]].id == b"Model"}

    def duplicate(self, original, name):
        """Allocate new animation IDs and reconnect their outputs to the original bones."""
        stack = self.stacks[original]
        ids = [stack.props[0]]
        for key in ids:
            ids.extend(c.props[1] for c in self.by_parent[key])
        remap = {k: self.next_id + i for i, k in enumerate(ids)}
        self.next_id += len(ids)
        for old in ids:
            node = deepcopy(self.ids[old])
            node.props[0] = remap[old]
            if node.id in (b"AnimationStack", b"AnimationLayer"):
                node.props[1] = name.encode() + b"\x00\x01" + node.props[1].split(b"\x00\x01")[1]
            self.objects.append(node)
            self.ids[remap[old]] = node
            for link in self.by_child[old]:
                conn = deepcopy(link)
                conn.props[1] = remap[old]
                conn.props[2] = remap.get(link.props[2], link.props[2])
                self.links.append(conn)
                self.by_parent[conn.props[2]].append(conn)
                self.by_child[conn.props[1]].append(conn)
        self.stacks[name] = self.ids[remap[ids[0]]]
        take = deepcopy(next(t for t in self.takes if t.props == [original.encode()]))
        take.props[0] = name.encode()
        child(take, b"FileName").props[0] = (name + ".tak").encode()
        self.takes.append(take)

    def put(self, take, frames, samples):
        ticks = [round(f * SECOND / FPS) for f in frames]
        for (name, kind, axis), curve in self.channels(take).items():
            vals = np.float32([sample[name][kind][axis] for sample in samples])
            times = ticks
            if np.max(np.abs(vals - vals[0])) < 1e-7:
                times, vals = [ticks[0], ticks[-1]], [vals[0], vals[-1]]
            for field, data in ((b"KeyTime", times), (b"KeyValueFloat", vals),
                                (b"KeyAttrRefCount", [len(vals)]), (b"KeyAttrFlags", [24836])):
                prop = child(curve, field).props
                prop[0] = array(prop[0].typecode, data)
            child(curve, b"Default").props[0] = float(vals[0])
            # A single run of linear interpolation flags covers all keys.
            attr = child(curve, b"KeyAttrDataFloat").props
            attr[0] = attr[0][:4]
        for p in child(self.stacks[take], b"Properties70").elems:
            if p.props[0] in (b"LocalStop", b"ReferenceStop"):
                p.props[-1] = ticks[-1]
        entry = next(t for t in self.takes if t.props == [take.encode()])
        for name in (b"LocalTime", b"ReferenceTime"):
            child(entry, name).props[:] = [ticks[0], ticks[-1]]

    def save(self):
        counts = Counter(n.id for n in self.objects)
        defs = child(self.root, b"Definitions")
        for n in defs.elems:
            if n.id == b"ObjectType" and n.props[0] in counts:
                child(n, b"Count").props[0] = counts[n.props[0]]
        child(defs, b"Count").props[0] = sum(child(n, b"Count").props[0] for n in defs.elems if n.id == b"ObjectType")
        OUT.mkdir(parents=True, exist_ok=True)
        encode_bin.write(str(TARGET), encode_element(self.root), self.version)
        for video in (n for n in self.objects if n.id == b"Video"):
            texture = Path(child(video, b"RelativeFilename").props[0].decode())
            if texture.is_absolute() or ".." in texture.parts:
                raise ValueError(texture)
            (OUT / texture).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(SOURCE.parent / texture, OUT / texture)
