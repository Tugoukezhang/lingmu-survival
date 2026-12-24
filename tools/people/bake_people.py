"""python -B bake_people.py <Blender 4.2 io_scene_fbx folder> <out folder> [who,who]: walks, idles, habits, talk and cheers into the character files.
The hero's go into H01_hero_motion.fbx, a resident's into the resident's own file (everything else in it stays)."""
import sys, time; from pathlib import Path
sys.path.insert(0, 'D:/Codex/lingmu-survival/tools/blender'); sys.path.insert(0, str(Path(__file__).resolve().parent))
import hero_gait as G, people_clips as K
FILES = {'hero': 'H01_hero', 'ali': 'B02_npc_ali', 'lumi': 'B03_npc_lumi', 'granny': 'B01_npc_granny'}
def clips(who):
    def make(rig):
        out = {}
        for (w, clip), c in K.CLIPS.items():
            if w != who: continue
            D, root = c().solve(rig, K.STYLE[who]); out[clip] = dict(pose=(D, root), n=len(root), over=1)
        return out
    return make
if __name__ == '__main__':
    out = Path(sys.argv[2]); out.mkdir(parents=True, exist_ok=True); t0 = time.time()
    for who in (sys.argv[3].split(',') if len(sys.argv) > 3 else FILES):
        name = FILES[who]; f = out / (name + ('_motion.fbx' if who == 'hero' else '.fbx'))
        G.build(f, clips(who)) if who == 'hero' else G.build_folk(name, f, clips(who))
        fb = G.AnimationFile(f); print(who, f.name, f.stat().st_size // 1024, 'KB', sorted(s.split('|')[-1] for s in fb.stacks), round(time.time() - t0, 1), flush=True)
