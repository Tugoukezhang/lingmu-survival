"""Preserve baked FBX takes, bind matrices, topology and UVs when replacing skin clusters."""
from array import array
from pathlib import Path
import shutil

import numpy as np
from io_scene_fbx import data_types, encode_bin, parse_fbx


def encode_element(elem):
    result = encode_bin.FBXElem(elem.id)
    for prop, kind in zip(elem.props, elem.props_type):
        # Use the bundled FBX writer's native type, including array precision.
        getattr(result, "add_" + PROPERTY_TYPES[kind])(prop)
    result.elems.extend(encode_element(child) for child in elem.elems)
    return result


PROPERTY_TYPES = {getattr(data_types, kind): kind.lower() for kind in (
    "BOOL", "CHAR", "INT8", "INT16", "INT32", "INT64", "FLOAT32", "FLOAT64", "BYTES", "STRING",
    "INT32_ARRAY", "INT64_ARRAY", "FLOAT32_ARRAY", "FLOAT64_ARRAY", "BOOL_ARRAY", "BYTE_ARRAY")}


def skinned_fbx(source, target, names, old, new):
    """Replace only cluster arrays. Re-baking a reimport would alter takes and bone axes."""
    tree, version = parse_fbx.parse(str(source))
    objects = next(e.elems for e in tree.elems if e.id == b"Objects")
    columns = {name: i for i, name in enumerate(names)}
    seen = set()
    textures = set()
    for node in objects:
        fields = {c.id: c for c in node.elems}
        if node.id in (b"Video", b"Texture") and b"RelativeFilename" in fields:
            rel = Path(fields[b"RelativeFilename"].props[0].decode())
            if rel.is_absolute() or ".." in rel.parts:
                raise ValueError(f"Expected a relative texture in the review folder: {rel}")
            textures.add(rel)
            for key in (b"Filename", b"FileName"):
                if key in fields:
                    fields[key].props[0] = str(target.parent / rel).encode()
        if node.id != b"Deformer" or node.props[2] != b"Cluster":
            continue
        name = node.props[1].split(b"\x00\x01")[0].decode()
        i = columns[name]
        seen.add(i)
        rows = np.flatnonzero(new[:, i])
        if b"Indexes" not in fields:
            if len(rows):
                raise ValueError(f"Missing source cluster arrays for {name}")
            continue
        original = np.zeros(len(old))
        original[fields[b"Indexes"].props[0]] = fields[b"Weights"].props[0]
        if not np.allclose(original, old[:, i], atol=1e-6, rtol=0):
            raise ValueError(f"FBX control-point order differs from the imported mesh at {name}")
        fields[b"Indexes"].props[0] = array(data_types.ARRAY_INT32, rows.tolist())
        fields[b"Weights"].props[0] = array("d", new[rows, i])
    if not set(np.flatnonzero(new.any(axis=0))).issubset(seen):
        raise ValueError("The source has no skin cluster for a weighted bone")
    return encode_element(tree), version, textures


def copy_textures(source, target, textures):
    target.parent.mkdir(parents=True, exist_ok=True)
    for rel in textures:
        dest = target.parent / rel
        dest.parent.mkdir(parents=True, exist_ok=True)
        if dest != source.parent / rel:
            shutil.copyfile(source.parent / rel, dest)


def write_skin(source, target, tree, version, textures):
    copy_textures(source, target, textures)
    encode_bin.write(str(target), tree, version)
