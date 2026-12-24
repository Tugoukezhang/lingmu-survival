"""Writes unity/Assets/Scripts/World/ActingHolds.cs from the tuned table."""
import sys; sys.path.insert(0,'D:/ClaudeTools/r33/arms')
from table import *
ORDER=['Rest','Offer','Give','Show','Welcome','Heart','Clasp','Cheek','Think','Scratch','Hush','Finger','Point','Wave','Fist','Big','Shrug','Giggle','Hips','Peace','Cheer','Behind','Startle','Straps']
def n(x):
    s=f'{round(float(x),3):g}'; return s.replace('-0.','-.').replace('0.','.',1) if s.startswith(('0.','-0.')) else s
def h(o): 
    v=[*o.w,*o.f,*o.p,*o.e,*o.c,*o.s,o.spread,o.face]
    return 'H('+', '.join(n(x)+('f' if '.' in n(x) else '') for x in v)+')'
def v3(t): return 'V('+', '.join(f'{x:g}' for x in t)+')'
out=["""// Written by tools/acting/emit.py from tools/acting/table.py. Change the table there, look at the picture it draws, then write this file again.
// Every gesture was solved on the person's own skin: hands lie on the cheek, the heart or the belt they really have, and do not sink in.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    internal static class ActingHolds
    {
        // wrist, fingers, palm, elbow: each (outwards, up, ahead). Then five folds, the collar bone (up, ahead), the fan, and whether the place is on the head.
        static Hold H(float x, float y, float z, float fx, float fy, float fz, float px, float py, float pz, float ex, float ey, float ez,
            float thumb, float index, float middle, float ring, float little, float up, float ahead, float fan, float face) => new Hold
        {
            wrist = new Vector3(x, y, z), fingers = new Vector3(fx, fy, fz), palm = new Vector3(px, py, pz), pole = new Vector3(ex, ey, ez),
            thumb = thumb, index = index, middle = middle, ring = ring, little = little, shrug = up, ahead = ahead, spread = fan, face = face
        };
        static Vector3 V(float nod, float turn, float tip) => new Vector3(nod, turn, tip);

        public static Dictionary<HandAct, Gesture> For(string who) => who switch { "granny" => Granny(), "ali" => Ali(), "lumi" => Lumi(), "hero" => Hero(), _ => null };
        // Lumi's own hands are smaller than everybody else's and half hidden by the frills.
        public static float HandSize(string who) => who == "lumi" ? 1.22f : 1;
"""]
for who,name in (('granny','Granny'),('ali','Ali'),('lumi','Lumi'),('hero','Hero')):
    b,T=build(who); rest={'granny':'Fold'}.get(who,'Hang'); T['Rest']=T[rest]; out.append(f"\n        static Dictionary<HandAct, Gesture> {name}() => new()\n        {{")
    for a in ORDER:
        l,r=T[a]; body,head=BODY.get(a,((0,0,0),(0,0,0))); L='null' if a!='Rest' and l is T[rest][0] else h(l); R_='null' if a!='Rest' and r is T[rest][1] else h(r)
        out.append(f"            [HandAct.{a}] = new({L}, {R_}, {v3(body)}, {v3(head)}),")
    out.append("        };")
out.append("    }\n}\n"); s='\n'.join(out)
open(sys.argv[1] if len(sys.argv)>1 else 'D:/ClaudeTools/r33/next/files/ActingHolds.cs','w',encoding='utf-8',newline='\n').write(s); print(len(s))
