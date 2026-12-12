# Small OpenAI helper for art work (review pictures, make / enhance images). The key is read from the environment
# variable OPENAI_API_KEY (or, on Windows, the user's saved environment in the registry) and never printed or stored.
#   python tools/ai/gpt.py review <prompt.txt> <out.md> <image> [image…]        ask gpt-6.3-astra about pictures
#   python tools/ai/gpt.py edit <prompt.txt> <out.png> <image> [mask.png] [transparent]   repaint / enhance one picture
#   python tools/ai/gpt.py make <prompt.txt> <out.png> [WxH] [transparent]      a new picture (optionally with a see-through background)
#   python tools/ai/gpt.py code <brief.txt> <edits.json> <file> [file…]         GPT writes a code package as exact find/replace edits
#   python tools/ai/gpt.py apply <edits.json> <repo>                            apply them only if every "find" matches exactly once
#   python tools/ai/gpt.py spent                                                 tokens used so far, per model (from the ledger)
# 12-05: every call appends its token usage to D:/ClaudeTools/ai/ledger.csv (the balance itself is only on the OpenAI
# usage page; a normal key cannot read billing).
import sys, os, json, base64, mimetypes, urllib.request, uuid

CHAT_MODEL = 'gpt-6.3-astra'
IMAGE_MODEL = 'gpt-image-2.6-sunburst'

def key():
    k = os.environ.get('OPENAI_API_KEY')
    if not k and os.name == 'nt':
        import winreg
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, 'Environment') as h:
            k = winreg.QueryValueEx(h, 'OPENAI_API_KEY')[0]
    if not k: sys.exit('OPENAI_API_KEY is not set')
    return k

def post_json(path, body, timeout=600):
    req = urllib.request.Request('https://api.openai.com' + path, data=json.dumps(body).encode(), method='POST',
                                 headers={'Authorization': 'Bearer ' + key(), 'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r: return json.load(r)
    except urllib.error.HTTPError as e: sys.exit(f'HTTP {e.code}: {e.read().decode()[:600]}')

def post_form(path, fields, files, timeout=900):
    b = uuid.uuid4().hex; parts = []
    for k, v in fields.items(): parts.append(f'--{b}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode())
    for k, p in files:
        parts.append(f'--{b}\r\nContent-Disposition: form-data; name="{k}"; filename="{os.path.basename(p)}"\r\nContent-Type: {mimetypes.guess_type(p)[0] or "image/png"}\r\n\r\n'.encode() + open(p, 'rb').read() + b'\r\n')
    parts.append(f'--{b}--\r\n'.encode())
    req = urllib.request.Request('https://api.openai.com' + path, data=b''.join(parts), method='POST',
                                 headers={'Authorization': 'Bearer ' + key(), 'Content-Type': f'multipart/form-data; boundary={b}'})
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r: return json.load(r)
    except urllib.error.HTTPError as e: sys.exit(f'HTTP {e.code}: {e.read().decode()[:600]}')

LEDGER = 'D:/ClaudeTools/ai/ledger.csv'

def ledger(cmd, model, usage, out):
    """one line per call: when, what, which model, input/output tokens (image calls count image tokens too)"""
    import datetime
    u = usage or {}
    tin = u.get('input_tokens', u.get('prompt_tokens', 0)); tout = u.get('output_tokens', u.get('completion_tokens', 0))
    new = not os.path.exists(LEDGER)
    os.makedirs(os.path.dirname(LEDGER), exist_ok=True)
    with open(LEDGER, 'a', encoding='utf-8') as f:
        if new: f.write('time,cmd,model,input_tokens,output_tokens,out' + chr(10))
        f.write(f'{datetime.datetime.now():%Y-%m-%d %H:%M},{cmd},{model},{tin},{tout},{os.path.basename(out)}' + chr(10))

def spent():
    if not os.path.exists(LEDGER): print('no calls logged yet'); return
    import csv, collections
    tot = collections.defaultdict(lambda: [0, 0, 0])
    for r in csv.DictReader(open(LEDGER, encoding='utf-8')):
        t = tot[(r['cmd'] if r['cmd'] in ('edit', 'make') else 'text', r['model'])]
        t[0] += 1; t[1] += int(r['input_tokens'] or 0); t[2] += int(r['output_tokens'] or 0)
    for (kind, model), (n, a, b) in sorted(tot.items()): print(f'{model:28} {kind:5} {n:4} calls  in {a:>10,}  out {b:>10,}')

def data_url(p): return f'data:{mimetypes.guess_type(p)[0] or "image/png"};base64,' + base64.b64encode(open(p, 'rb').read()).decode()

def review(prompt, images, timeout=240):
    content = [{'type': 'input_text', 'text': prompt}] + [{'type': 'input_image', 'image_url': data_url(p)} for p in images]
    req = urllib.request.Request('https://api.openai.com/v1/responses',
        data=json.dumps({'model': CHAT_MODEL, 'reasoning': {'effort': 'max'}, 'stream': True, 'input': [{'role': 'user', 'content': content}]}).encode(),
        method='POST', headers={'Authorization': 'Bearer ' + key(), 'Content-Type': 'application/json', 'Accept': 'text/event-stream'})
    out, usage = [], {}
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            for raw in resp:
                line = raw.decode('utf-8', 'replace').strip()
                if not line.startswith('data:'): continue
                s = line[5:].strip()
                if not s or s == '[DONE]': continue
                ev = json.loads(s)
                if ev.get('type') in ('response.failed', 'response.incomplete', 'error'):
                    # 12-12: a failed/cut-off run used to come back as an empty reply with no hint why
                    r = ev.get('response', {}) or {}
                    usage = r.get('usage', {}) or usage
                    print('[gpt] stream ended with', ev.get('type'), json.dumps(r.get('error') or r.get('incomplete_details')
                          or ev.get('error') or ev.get('message') or '')[:400], file=sys.stderr)
                if ev.get('type') == 'response.output_text.delta': out.append(ev.get('delta', ''))
                elif ev.get('type') == 'response.completed':
                    usage = ev.get('response', {}).get('usage', {})
                    if not out:
                        for item in ev.get('response', {}).get('output', []):
                            for c in item.get('content', []) or []:
                                if c.get('type') in ('output_text', 'text'): out.append(c.get('text', ''))
    except urllib.error.HTTPError as e: sys.exit(f'HTTP {e.code}: {e.read().decode()[:600]}')
    return ''.join(out), usage

# 12-04 (owner: "重量级工作全给gpt"): GPT gets the brief and the whole source files, and answers with edits I can review
# and apply mechanically. Each edit replaces one exact, unique snippet; a new file is an edit with "find": "".
CODE_CONTRACT = """
## Output contract (strict)
Answer with ONE JSON object and nothing else (no Markdown fences, no prose outside JSON):
{"edits": [{"file": "<repo-relative path>", "find": "<exact text copied from the file, unique in it>", "replace": "<new text>"}],
 "notes": "<short summary of what you changed and why>"}
- "find" must be copied character for character from the file shown below (same indentation, same line breaks) and must
  occur exactly once in that file. Keep each "find" short but unique (a few whole lines).
- To create a new file use "find": "" and put the whole file in "replace".
- Edits to the same file are applied in order, each on the result of the previous one.
- Only edit the files the brief allows.
"""

def code(brief, files, root):
    parts = [brief, CODE_CONTRACT, '\n## Files\n']
    for f in files:
        rel = os.path.relpath(f, root).replace(os.sep, '/')
        parts.append(f'\n===== FILE: {rel} =====\n' + open(f, encoding='utf-8').read())
    text, usage = review(''.join(parts), [], timeout=1800)
    t = text.strip()
    if t.startswith('```'): t = t.split('\n', 1)[1].rsplit('```', 1)[0]
    return t, usage

def apply(edits_path, root):
    data = json.load(open(edits_path, encoding='utf-8'))
    staged = {}
    for i, e in enumerate(data['edits']):
        path = os.path.join(root, e['file'])
        if e['find'] == '':
            staged[path] = e['replace']; continue
        cur = staged.get(path)
        if cur is None: cur = open(path, encoding='utf-8').read()
        n = cur.count(e['find'])
        if n != 1: sys.exit(f'edit {i} in {e["file"]}: "find" matches {n} times - nothing applied')
        staged[path] = cur.replace(e['find'], e['replace'], 1)
    for path, text in staged.items():
        os.makedirs(os.path.dirname(path), exist_ok=True)
        open(path, 'w', encoding='utf-8', newline='').write(text)
    print(f'applied {len(data["edits"])} edits to {len(staged)} files'); print('notes:', data.get('notes', ''))

def save_image(r, out):
    d = r['data'][0]
    open(out, 'wb').write(base64.b64decode(d['b64_json']))
    return r.get('usage', {})

if __name__ == '__main__':
    if sys.argv[1] == 'apply':
        apply(sys.argv[2], sys.argv[3]); sys.exit(0)
    if sys.argv[1] == 'spent':
        spent(); sys.exit(0)
    cmd, prompt_file, out = sys.argv[1:4]
    prompt = open(prompt_file, encoding='utf-8').read()
    if cmd == 'code':
        root = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
        text, usage = code(prompt, sys.argv[4:], root)
        open(out, 'w', encoding='utf-8').write(text)
        ledger(cmd, CHAT_MODEL, usage, out)
        try: json.loads(text); print('edits written', out, usage)
        except ValueError as e: print('reply is not valid JSON:', e, '- raw reply written to', out, usage)
        sys.exit(0)
    if cmd == 'review':
        text, usage = review(prompt, sys.argv[4:])
        open(out, 'w', encoding='utf-8').write(text); print('review written', out, usage)
        ledger(cmd, CHAT_MODEL, usage, out)
    elif cmd == 'edit':
        # 12-05: a trailing word "transparent" keeps a see-through background (leaf atlases, cut-outs)
        extra = sys.argv[5:]; clear = 'transparent' in extra; extra = [a for a in extra if a != 'transparent']
        img = sys.argv[4]; files = [('image', img)] + ([('mask', extra[0])] if extra else [])
        fields = {'model': IMAGE_MODEL, 'prompt': prompt, 'quality': 'high', 'size': 'auto'}
        if clear: fields.update(background='transparent', output_format='png')
        usage = save_image(post_form('/v1/images/edits', fields, files), out)
        print('image written', out, usage); ledger(cmd, IMAGE_MODEL, usage, out)
    elif cmd == 'make':
        size = sys.argv[4] if len(sys.argv) > 4 else '1024x1024'
        body = {'model': IMAGE_MODEL, 'prompt': prompt, 'quality': 'high', 'size': size}
        if 'transparent' in sys.argv[5:]: body.update(background='transparent', output_format='png')
        usage = save_image(post_json('/v1/images/generations', body), out)
        print('image written', out, usage); ledger(cmd, IMAGE_MODEL, usage, out)
