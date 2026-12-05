"""Shared FBX round-trip and staged delivery for P13b round two."""
import json
import sys
from pathlib import Path

from io_scene_fbx import encode_bin

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from perf2_assets import BUDGET, CHAR, CHESTS, ROOT, child, digest, document, named, output, source, texture
from perf2_build import layers_unchanged
from perf_decimate import geometry
from rig_v4_fbx import encode_element


def staging(asset):
    folder=output(asset)/'.round2'
    folder.mkdir(exist_ok=True)
    return folder


def old_count(asset):
    previous=json.loads((output(asset)/'numbers.json').read_text(encoding='utf8'))
    assert digest(source(asset))==previous['source_sha256']
    return previous.get('round1',previous['after'])


def put_report(path,data):
    path.write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf8')


def write_fbx(asset, tree, version, objects, atlas, old_count_faces, new_count_faces, **fields):
    folder=staging(asset)
    relative=Path('Textures')/atlas.name
    for obj in objects:
        if obj.id in (b'Video',b'Texture'):
            for field in obj.elems:
                if field.id in (b'FileName',b'Filename',b'RelativeFilename'):
                    field.props[0]=str(relative if field.id==b'RelativeFilename' else atlas).encode()
    path=folder/(asset+'.fbx')
    with encode_bin.FBXElem.enable_multithreading_cm():
        encoded=encode_element(tree)
    encode_bin.write(str(path),encoded,version)
    again,ver,objs,mesh=document(path)
    original_tree=document(source(asset))[0]
    contract=layers_unchanged((original_tree,again))
    assert ver==version and len(geometry(mesh)[1])==new_count_faces
    data=dict(asset=asset,round=2,source=source(asset).relative_to(ROOT).as_posix(),
              source_sha256=digest(source(asset)),candidate_sha256=digest(path),
              before=old_count_faces,round1=old_count(asset),after=new_count_faces,
              target=BUDGET[asset],over=max(0,new_count_faces-BUDGET[asset]),
              fbx_version=ver,unchanged_fbx_contract_sha256=contract,
              takes=[named(o) for o in objs if o.id==b'AnimationStack'],
              clusters=sum(o.id==b'Deformer' and o.props[2]==b'Cluster' for o in objs),
              source_texture_sha256=digest(texture(asset)),**fields)
    put_report(folder/'numbers.json',data)
    return data
