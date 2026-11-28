"""Antigravity (Gemini) as a helper from the command line.

    python tools/ai/agy.py ask  <prompt.txt|-> [--model M535] [--title T] [--out reply.md] [--wait 900] [--settle 2]
    python tools/ai/agy.py send <conversation_id> <prompt.txt|-> [--out reply.md] [--wait 900]
    python tools/ai/agy.py read <conversation_id> [--out reply.md]

The Antigravity desktop app must be running (it hosts the language server). The script finds the server's port and
CSRF token in ~/.gemini/antigravity/daemon/hub_*.json, starts or continues a conversation through the bundled
`agentapi` command, then polls the conversation's SQLite file until the agent has gone quiet and prints the agent's
final reply. Model ids: M535 = the owner's "Neon extra high" pick in the app (default here), M530 = the app default.
"""
import argparse, glob, json, os, sqlite3, subprocess, sys, time

HOME = os.path.expanduser("~")
AGY = os.path.join(HOME, ".gemini", "antigravity")
EXE = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Programs", "antigravity", "resources", "bin", "language_server.exe")


def server_env():
    hubs = sorted(glob.glob(os.path.join(AGY, "daemon", "hub_*.json")), key=os.path.getmtime, reverse=True)
    for h in hubs:
        d = json.load(open(h, encoding="utf-8"))
        r = subprocess.run(["tasklist", "/FI", f"PID eq {d['pid']}"], capture_output=True, text=True)
        if str(d["pid"]) in r.stdout:
            env = dict(os.environ)
            env["ANTIGRAVITY_LS_ADDRESS"] = f"127.0.0.1:{d['httpPort']}"
            env["ANTIGRAVITY_CSRF_TOKEN"] = d["csrfToken"]
            return env
    sys.exit("Antigravity is not running (no live language server) - open the Antigravity app first.")


def agentapi(args):
    r = subprocess.run([EXE, "agentapi"] + args, capture_output=True, text=True, encoding="utf-8", env=server_env())
    try:
        return json.loads(r.stdout)
    except ValueError:
        sys.exit("agentapi failed: " + r.stdout + r.stderr)


# ---- tiny protobuf reader: every string field with its path ----
def _varint(b, i):
    r = s = 0
    while True:
        x = b[i]; i += 1; r |= (x & 0x7F) << s; s += 7
        if x < 0x80:
            return r, i


def _parse(b, path="", depth=0):
    i, out = 0, []
    try:
        while i < len(b):
            k, i = _varint(b, i)
            f, w = k >> 3, k & 7
            p = f"{path}/{f}"
            if w == 0:
                _, i = _varint(b, i)
            elif w == 1:
                i += 8
            elif w == 5:
                i += 4
            elif w == 2:
                n, i = _varint(b, i)
                sub = b[i:i + n]; i += n
                inner = _parse(sub, p, depth + 1) if n and depth < 14 else None
                if inner is not None:
                    out += inner
                else:
                    try:
                        out.append((p, sub.decode("utf-8")))
                    except UnicodeDecodeError:
                        pass
            else:
                return None
            if i > len(b):
                return None
        return out
    except IndexError:
        return None


def steps(cid):
    db = os.path.join(AGY, "conversations", cid + ".db")
    if not os.path.exists(db):
        return []
    c = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
    try:
        return list(c.execute("select idx, step_type, status, step_payload from steps order by idx"))
    except sqlite3.Error:
        return []
    finally:
        c.close()


def reply_text(rows, since=0):
    """The agent's own words (planner responses, field /20/1) after step `since`."""
    out = []
    for idx, kind, status, pl in rows:
        if idx < since or kind != 15:
            continue
        for p, s in _parse(pl or b"") or []:
            if p == "/20/1" and s.strip():
                out.append(s)
    return "\n\n".join(out)


def wait(cid, since, limit, settle=2):
    """settle: polls (4 s each) the conversation must stay unchanged after the agent's last words. An agent that waits
    on its own background command also looks finished for a moment; for long jobs pass e.g. 60 (four minutes)."""
    t0, last, quiet = time.time(), None, 0
    while time.time() - t0 < limit:
        time.sleep(4)
        rows = steps(cid)
        sig = [(r[0], r[2], len(r[3] or b"")) for r in rows]
        # only this message's steps count, and 6 / 7 (cancelled, failed) are finished too: one old cancelled step in
        # a long conversation kept every later send waiting until its time limit (11-28)
        recent = [r for r in rows if r[0] >= since]
        done = recent and rows[-1][1] == 15 and all(r[2] in (3, 6, 7) for r in recent)   # 7: a step that ended in error (11-28: three tool calls of the bipeds batch)
        quiet = quiet + 1 if sig == last else 0
        last = sig
        if done and quiet >= settle:
            return rows
    print(f"[agy] still running after {limit}s - read it later with: agy.py read {cid}", file=sys.stderr)
    return steps(cid)


def load_prompt(arg):
    return sys.stdin.read() if arg == "-" else open(arg, encoding="utf-8").read()


def emit(text, out):
    if out:
        open(out, "w", encoding="utf-8").write(text)
    sys.stdout.reconfigure(encoding="utf-8")
    print(text)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("cmd", choices=["ask", "send", "read"])
    ap.add_argument("a")
    ap.add_argument("b", nargs="?")
    ap.add_argument("--model", default="M535")
    ap.add_argument("--title", default="lingmu helper")
    ap.add_argument("--out")
    ap.add_argument("--wait", type=int, default=900)
    ap.add_argument("--settle", type=int, default=2, help="polls (4 s) of silence before the reply counts as finished")
    o = ap.parse_args()
    if o.cmd == "ask":
        model = o.model if o.model.startswith("MODEL_") or o.model in ("flash", "flash_lite", "pro") else "MODEL_PLACEHOLDER_" + o.model
        r = agentapi(["new-conversation", f"--model={model}", f"--title={o.title}", load_prompt(o.a)])
        cid = r["response"]["newConversation"]["conversationId"]
        print(f"[agy] conversation {cid}", file=sys.stderr)
        rows = wait(cid, 0, o.wait, o.settle)
        emit(reply_text(rows), o.out)
    elif o.cmd == "send":
        cid = o.a
        since = len(steps(cid))
        agentapi(["send-message", cid, load_prompt(o.b)])
        rows = wait(cid, since, o.wait, o.settle)
        emit(reply_text(rows, since), o.out)
    else:
        emit(reply_text(steps(o.a)), o.out)


if __name__ == "__main__":
    main()
