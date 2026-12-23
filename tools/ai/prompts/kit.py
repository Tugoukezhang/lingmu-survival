"""python tools/ai/prompts/kit.py [name ...]: ask the image model for the painted swatches of the prop kit (tools/kit). Raw pictures go to
art/raw/kit; tools/kit/atlas.py makes them seamless and packs them. Three requests at a time. One picture is about a third of a cent to four cents."""
import subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HOME = Path(__file__).resolve().parents[3]; OUT = HOME / 'art/raw/kit'
STYLE = (' Hand-painted game texture in opaque gouache, the look of a painted background from a warm animated film: confident visible brush '
         'strokes, matte, soft clear colour, cool shadows and warm lights, crisp at full size. Evenly lit from the front, straight-on view, no perspective, '
         'no cast shadows, no vignette, no border, no text, no logo.')
TILE = ' It fills the whole picture edge to edge and repeats seamlessly; the overall brightness is the same everywhere.'
CUT = ' Fully transparent background around every piece, clean cut-out edges, nothing touches the border of its cell, no ground, no shadow under the pieces.'
JOBS = {
    'planks': ('1024x1024', 'Eight long wooden boards lying horizontally one above the other, each exactly one eighth of the picture high, each running from the left edge to the right edge. '
               'From top to bottom their colours go from pale honey oak through warm chestnut to deep walnut. Long flowing grain strokes, two or three small knots per board, a few short splits, worn paler upper edge and '
               'darker lower edge on every board, thin dark gap between boards.' + STYLE + ' It repeats seamlessly from left to right.'),
    'rockface': ('1024x1024', 'The surface of weathered rock seen close: broad angular planes laid in with a flat brush, slate grey and soft lavender grey with cream-grey lights, a few thin branching cracks with a light lower lip, '
                 'dry-brushed grain, tiny pale lichen flecks. Quiet, no deep black, no separate stones, no mortar.' + TILE + STYLE),
    'moss': ('1024x1024', 'A thick carpet of moss from straight above: rounded soft cushions of different size, olive green in the hollows, fresh spring green and pale yellow-green on the crowns, tiny pointed leaf strokes, '
             'here and there a very small white star flower.' + TILE + STYLE),
    'soil': ('1024x1024', 'Freshly tilled garden earth from straight above: five straight furrows running from left to right, rounded ridges of crumbly dark cocoa-brown soil with warm lighter crumbs on their crests, cool umber hollows between them, '
             'small clods, a few tiny pebbles, two or three bits of straw. Evenly spaced ridges.' + TILE + STYLE),
    'cloth': ('1024x1024', 'Heavy woven canvas laid flat: warm terracotta red, soft uneven dye, visible coarse weave in small brush strokes, gentle horizontal wrinkles, two rows of cream hand stitching running from left to right at one third and two thirds of the height.' + TILE + STYLE),
    'bramble': ('1024x1024 transparent', 'A sheet of eight separate cut-out pieces in an even grid, four columns and two rows. Top row: four different sprays of bramble (blackberry) leaves, each a short stem with three to five toothed leaflets, deep green with lighter painted veins, '
                'one spray turning crimson at the tips. Bottom row: one single large bramble leaf seen from above; a hanging cluster of ripe blackberries in deep plum with small highlights and two red unripe berries; '
                'a pale pink five-petalled bramble blossom from the front; a curled young shoot with two tiny leaves.' + CUT + STYLE),
    'blooms': ('1024x1024 transparent', 'A sheet of sixteen separate cut-out pieces in an even grid, four columns and four rows, each piece one flower head or small flower cluster seen from the front and slightly above. Row one: pink cosmos, white daisy, golden marigold, lilac bellflower cluster. '
               'Row two: coral tulip from the side, blue forget-me-not cluster, cream rose, red poppy. Row three: lavender spike, pale pink hydrangea ball, yellow buttercup, violet pansy. Row four: a round rosette of broad green leaves, a fan of long grass blades, a trailing ivy spray, a fern frond.' + CUT + STYLE),
    'fringe': ('1536x1024 transparent', 'Two long horizontal strips of meadow grass, one in the upper half and one in the lower half of the picture, each running from the left edge to the right edge without a break. '
               'Upper strip: a thick lip of turf seen from the side, dense soft grass on top, and long rounded grass blades and small leaves hanging down over the edge in uneven tufts, light yellow-green at the top, deep blue-green at the hanging tips. '
               'Lower strip: upright meadow grass blades of uneven height growing from the bottom edge of the strip, clumps with gaps, pale tips and deep green roots, two or three clover leaves and tiny white flowers.' + CUT.replace(', nothing touches the border of its cell', '') + STYLE + ' Both strips repeat seamlessly from left to right.'),
}


def ask(name):
    size, text = JOBS[name]; note = OUT / (name + '.txt'); note.write_text(text, encoding='utf-8')
    r = subprocess.run([sys.executable, str(HOME / 'tools/ai/gpt.py'), 'make', str(note), str(OUT / (name + '.png')), *size.split()], capture_output=True, text=True, encoding='utf-8', errors='replace')
    print(name, 'ok' if r.returncode == 0 else 'FAILED', (r.stdout + r.stderr).strip()[-200:], flush=True)


if __name__ == '__main__':
    OUT.mkdir(parents=True, exist_ok=True)
    with ThreadPoolExecutor(4) as pool: list(pool.map(ask, sys.argv[1:] or JOBS))
