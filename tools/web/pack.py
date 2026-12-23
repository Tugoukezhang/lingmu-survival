"""Make a small copy of the web build for a plain file host (GitHub Pages refuses files over 100 MB).

  python -B tools/web/pack.py unity/Builds/WebGL <out folder>

The data and code files are cut into 32 MB pieces, each its own gzip file; the page fetches, unpacks and joins them itself
(DecompressionStream: Chrome 80+, Safari 16.4+). Nothing is published by this script.
"""
import gzip, os, pathlib, shutil, sys
from concurrent.futures import ThreadPoolExecutor

PART = 32 * 2**20
JOIN = '''
      // tools/web/pack.py: gzip pieces -> one address the Unity loader can read
      let got = 0;
      const said = document.querySelector("#unity-progress-bar-full");
      async function join(name, count, type) {
        const parts = await Promise.all(Array.from({ length: count }, async (_, i) => {
          const r = await fetch(`${buildUrl}/${name}.gz.${i}?v=VERSION`);
          if (!r.ok) throw new Error(`${name} ${i}: ${r.status}`);
          const b = await r.arrayBuffer(); got += b.byteLength;
          said.style.width = 60 * got / TOTAL + "%";
          return new Response(new Blob([b]).stream().pipeThrough(new DecompressionStream("gzip"))).blob();
        }));
        return URL.createObjectURL(new Blob(parts, { type }));
      }
'''


def main(src, out):
    src, out = pathlib.Path(src), pathlib.Path(out)
    if out.exists() and any(out.iterdir()) and not (out / '.nojekyll').exists():
        sys.exit(f'{out} is not one of my folders')
    shutil.rmtree(out / 'Build', ignore_errors=True)
    (out / 'Build').mkdir(parents=True, exist_ok=True)
    (out / '.nojekyll').write_text('')
    shutil.copytree(src / 'TemplateData', out / 'TemplateData', dirs_exist_ok=True)
    counts, total = {}, 0
    for f in sorted((src / 'Build').iterdir()):
        if f.suffix not in ('.data', '.wasm'):
            shutil.copy2(f, out / 'Build' / f.name); continue
        raw = f.read_bytes()
        with ThreadPoolExecutor(min(4, os.cpu_count() or 1)) as pool:
            cuts = list(pool.map(lambda i: gzip.compress(raw[i:i + PART], 6, mtime=0), range(0, len(raw), PART)))
        packed = sum(map(len, cuts))
        for i, c in enumerate(cuts): (out / 'Build' / f'{f.name}.gz.{i}').write_bytes(c)
        counts[f.name] = len(cuts); total += packed
        print(f'{f.name}: {f.stat().st_size / 2**20:.1f} -> {packed / 2**20:.1f} MB, {len(cuts)} parts')
    page = (src / 'index.html').read_text('utf-8')

    def swap(old, new):
        nonlocal page
        if page.count(old) != 1: sys.exit(f'Unity template changed: {old!r}')
        page = page.replace(old, new)

    version = str(int((src / 'Build' / 'WebGL.data').stat().st_mtime))
    swap('      var script = document.createElement("script");', JOIN.replace('TOTAL', str(total)).replace('VERSION', version) +
         '      var script = document.createElement("script");')
    swap('      script.onload = () => {', '      script.onload = async () => {\n        try {\n'
         f'          [config.dataUrl, config.codeUrl] = await Promise.all([join("WebGL.data", {counts["WebGL.data"]}, "application/octet-stream"), '
         f'join("WebGL.wasm", {counts["WebGL.wasm"]}, "application/wasm")]);\n'
         '        } catch (e) { unityShowBanner("下载失败，请刷新重试：" + e.message, "error"); return; }')
    swap('.style.width = 100 * progress + "%";', '.style.width = 60 + 40 * progress + "%";')
    swap('        // config.devicePixelRatio = 1;', '        config.devicePixelRatio = Math.min(2, window.devicePixelRatio);')
    swap('<title>Unity Web Player | 暖云</title>', '<title>暖云 试玩</title>\n    <meta name="robots" content="noindex">')
    (out / 'index.html').write_text(page, 'utf-8')


main(*sys.argv[1:3])
