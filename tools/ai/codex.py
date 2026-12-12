"""GPT (Codex CLI, gpt-6.3-astra) as the art helper from the command line.

    python tools/ai/codex.py <prompt.txt|-> [--cwd DIR] [--img ref.png ...] [--model gpt-6.3-astra]
                             [--effort high] [--out reply.md] [--write]

Runs `codex exec` non-interactively on the owner's ChatGPT plan (no API billing). Image generation uses Codex's
built-in image_gen tool; the preamble below tells it to paint with that tool (never draw with code), to save every
image under --cwd with the file name the brief asks for, and to finish with a plain list of saved paths.
By default it may only write inside --cwd (sandbox workspace-write); --write is the same, kept for readability.
The Codex binary is a copy of the one bundled with the Codex desktop app (D:/ClaudeTools/codex/codex.exe, refreshed
12-12 10:42 from app 26.1209.2770 = CLI 0.177.1, the first that runs gpt-6.3-astra on the ChatGPT plan), since the WindowsApps original cannot be executed from outside the app.
"""
import argparse, json, os, subprocess, sys, time

CODEX = os.environ.get("CODEX_EXE", "D:/ClaudeTools/codex/codex.exe")
FALLBACK = "gpt-6.2-astra"   # the best model the ChatGPT plan is known to offer (12-12)

PREAMBLE = """You are the art helper of the 暖云 (Warm Cloud) mobile game team. The lead engineer (Claude) gives you
a brief; do exactly that brief, nothing else.
Rules:
- Paint images with your built-in image generation tool (image_gen). Never draw images with code, PIL, SVG or canvas.
  You MAY use Python/PIL afterwards only for mechanical steps the brief asks for (crop, resize, alpha cleanup, tiling
  check), never to invent the picture.
- Save every result inside the current working directory using exactly the file names the brief gives.
- Do not touch any file outside the current working directory (exception: image_gen's own cache under
  C:/Users/1/.codex/generated_images is fine — that is how the tool works). Do not run git. Do not edit game code.
- If a reference image is attached, match its style, palette and proportions closely.
- End your reply with a section `SAVED:` listing each saved file path, one per line, and one sentence per file on
  what it shows. If something failed, say so plainly.
---- BRIEF ----
"""


def usable_model(want):
    """12-12: the API lists gpt-6.3-astra, but the ChatGPT plan's Codex list may lag behind it. Codex refreshes
    ~/.codex/models_cache.json on every run; if the wanted model is not in it yet, use the best Astra it does list
    (so the script upgrades itself once the rollout reaches the account)."""
    listed = None
    for _ in range(6):   # another Codex run may be rewriting the cache right now: retry a moment, never guess
        try:
            with open(os.path.expanduser("~/.codex/models_cache.json"), encoding="utf-8") as f:
                listed = [m.get("slug") for m in json.load(f).get("models", [])]
            break
        except (OSError, ValueError):
            time.sleep(.5)
    if listed is None:
        print(f"[codex] could not read the model list; using {FALLBACK}", file=sys.stderr)
        return FALLBACK
    if not listed or want in listed:
        return want
    astra = [s for s in listed if s and s.endswith("-astra")]
    pick = astra[0] if astra else listed[0]
    print(f"[codex] {want} is not offered to this Codex account yet; using {pick}", file=sys.stderr)
    return pick


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("prompt")
    ap.add_argument("--cwd", default=".")
    ap.add_argument("--img", nargs="*", default=[])
    ap.add_argument("--model", default="gpt-6.3-astra")
    ap.add_argument("--effort", default="max")   # 12-04 owner: astra at the highest effort for every job
    ap.add_argument("--out")
    ap.add_argument("--raw", action="store_true", help="send the prompt without the art preamble")
    ap.add_argument("--write", action="store_true")
    ap.add_argument("--resume", help="session id to continue (e.g. after the host restarted); prompt = follow-up")
    # 12-12 owner: "允许它们使用所有需要用到的软件，没有就下载" — helpers may research online and fetch tools they need
    ap.add_argument("--search", action="store_true", help="enable Codex's web search tool")
    ap.add_argument("--net", action="store_true", help="allow network access inside the workspace-write sandbox")
    o = ap.parse_args()
    o.model = usable_model(o.model)
    brief = sys.stdin.read() if o.prompt == "-" else open(o.prompt, encoding="utf-8").read()
    os.makedirs(o.cwd, exist_ok=True)
    cwd = os.path.abspath(o.cwd)
    # Per-run reply/log files next to --out, so parallel jobs never overwrite each other's reply (and the repo stays
    # clean); without --out they fall back to the old names in cwd.
    base = os.path.abspath(o.out) if o.out else os.path.join(cwd, ".codex")
    last, log = (base + ".last.md", base + ".log.txt") if o.out else (base + "_last.md", base + "_log.txt")
    if os.path.exists(last):
        os.remove(last)
    common = ["-m", o.model, "--skip-git-repo-check", "-c", f"model_reasoning_effort={o.effort}",
              "-c", "suppress_unstable_features_warning=true"]
    if o.search:
        common += ["-c", 'web_search="live"', "-c", "tools.web_search=true"]
    if o.net:
        common += ["-c", "sandbox_workspace_write.network_access=true"]
    if o.resume:   # `exec resume` has no -s/-C/--output-last-message: sandbox via config, reply from stdout
        cmd = [CODEX, "exec", "resume", o.resume, *common, "-c", 'sandbox_mode="workspace-write"']
    else:
        cmd = [CODEX, "exec", *common, "-s", "workspace-write", "-C", cwd, "--output-last-message", last]
    for im in o.img:
        cmd += ["-i", os.path.abspath(im)]
    cmd.append("-")
    text = brief if (o.raw or o.resume) else PREAMBLE + brief
    r = subprocess.run(cmd, input=text, capture_output=True, text=True, encoding="utf-8", errors="replace", cwd=cwd)
    open(log, "w", encoding="utf-8").write(r.stdout + "\n" + r.stderr)
    reply = open(last, encoding="utf-8").read() if os.path.exists(last) else r.stdout[-6000:]
    if o.out:
        open(o.out, "w", encoding="utf-8").write(reply)
    sys.stdout.reconfigure(encoding="utf-8")
    print(reply)
    if r.returncode:
        print(f"[codex] exit {r.returncode}; full log: {log}", file=sys.stderr)
    sys.exit(r.returncode)


if __name__ == "__main__":
    main()
