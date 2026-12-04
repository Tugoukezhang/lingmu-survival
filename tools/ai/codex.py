"""GPT (Codex CLI, gpt-6.2-astra) as the art helper from the command line.

    python tools/ai/codex.py <prompt.txt|-> [--cwd DIR] [--img ref.png ...] [--model gpt-6.2-astra]
                             [--effort high] [--out reply.md] [--write]

Runs `codex exec` non-interactively on the owner's ChatGPT plan (no API billing). Image generation uses Codex's
built-in image_gen tool; the preamble below tells it to paint with that tool (never draw with code), to save every
image under --cwd with the file name the brief asks for, and to finish with a plain list of saved paths.
By default it may only write inside --cwd (sandbox workspace-write); --write is the same, kept for readability.
The Codex binary is a copy of the one bundled with the Codex desktop app (D:/ClaudeTools/codex/codex.exe), since the
WindowsApps original cannot be executed from outside the app.
"""
import argparse, os, subprocess, sys

CODEX = os.environ.get("CODEX_EXE", "D:/ClaudeTools/codex/codex.exe")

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


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("prompt")
    ap.add_argument("--cwd", default=".")
    ap.add_argument("--img", nargs="*", default=[])
    ap.add_argument("--model", default="gpt-6.2-astra")
    ap.add_argument("--effort", default="max")   # 12-04 owner: astra at the highest effort for every job
    ap.add_argument("--out")
    ap.add_argument("--raw", action="store_true", help="send the prompt without the art preamble")
    ap.add_argument("--write", action="store_true")
    o = ap.parse_args()
    brief = sys.stdin.read() if o.prompt == "-" else open(o.prompt, encoding="utf-8").read()
    os.makedirs(o.cwd, exist_ok=True)
    cwd = os.path.abspath(o.cwd)
    last = os.path.join(cwd, ".codex_last.md")
    cmd = [CODEX, "exec", "-m", o.model, "--skip-git-repo-check", "-s", "workspace-write", "-C", cwd,
           "-c", f"model_reasoning_effort={o.effort}", "-c", "suppress_unstable_features_warning=true",
           "--output-last-message", last]
    for im in o.img:
        cmd += ["-i", os.path.abspath(im)]
    cmd.append("-")
    text = brief if o.raw else PREAMBLE + brief
    r = subprocess.run(cmd, input=text, capture_output=True, text=True, encoding="utf-8", errors="replace", cwd=cwd)
    log = os.path.join(cwd, ".codex_log.txt")
    open(log, "w", encoding="utf-8").write(r.stdout + "\n" + r.stderr)
    reply = open(last, encoding="utf-8").read() if os.path.exists(last) else r.stdout[-4000:]
    if o.out:
        open(o.out, "w", encoding="utf-8").write(reply)
    sys.stdout.reconfigure(encoding="utf-8")
    print(reply)
    if r.returncode:
        print(f"[codex] exit {r.returncode}; full log: {log}", file=sys.stderr)
    sys.exit(r.returncode)


if __name__ == "__main__":
    main()
