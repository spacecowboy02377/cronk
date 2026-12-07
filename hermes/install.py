"""Connect (or disconnect) Cronk to Hermes Agent sessions.

    python install.py                 # current Hermes profile (HERMES_HOME, else ~/AppData/Local/hermes or ~/.hermes)
    python install.py --profile NAME  # a named profile
    python install.py --remove        # take the hooks out again

Copies cronk_hermes.py into <hermes home>/scripts/, adds six shell hooks to the profile's config.yaml (a backup is
kept beside it) and approves them in the profile's shell-hooks-allowlist.json, because Hermes Desktop and the gateway
never prompt and would silently skip an unapproved hook. Uses PyYAML only to validate: Hermes's own Python has it.
"""
import argparse
import json
import os
import shutil
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

EVENTS = ["on_session_start", "pre_llm_call", "post_tool_call",
          "on_human_input_request", "on_human_input_resolved", "on_session_end"]
MARK = "  # Cronk desk pet reacts to Hermes sessions (scripts/cronk_hermes.py)"


def hermes_root():
    for c in (os.environ.get("HERMES_ROOT"),
              os.path.join(os.environ.get("LOCALAPPDATA", ""), "hermes") if os.name == "nt" else None,
              os.path.expanduser("~/.hermes")):
        if c and os.path.isdir(c):
            return Path(c)
    sys.exit("Couldn't find your Hermes folder. Set HERMES_ROOT to it.")


def profile_home(root, name):
    if name and name != "default":
        p = root / "profiles" / name
        if not p.is_dir():
            sys.exit(f"No Hermes profile called {name!r} in {root / 'profiles'}")
        return p
    env = os.environ.get("HERMES_HOME")
    return Path(env) if env else root


def strip_hooks(lines, script):
    """Removes our entries (and our marker) from a top-level hooks: block, dropping events left empty."""
    out, i = [], 0
    while i < len(lines):
        line = lines[i]
        if line == MARK:
            i += 1
            continue
        if line.strip().startswith("- command:") and "cronk_hermes.py" in line:
            i += 1
            while i < len(lines) and lines[i].startswith("      ") and not lines[i].strip().startswith("-"):
                i += 1
            continue
        out.append(line)
        i += 1
    cleaned = []
    for k, line in enumerate(out):   # an event key with no entries under it
        if line.startswith("  ") and not line.startswith("   ") and line.rstrip().endswith(":") and line.strip()[:-1] in EVENTS:
            nxt = out[k + 1] if k + 1 < len(out) else ""
            if not nxt.startswith("    "):
                continue
        cleaned.append(line)
    if "hooks:" in cleaned:
        h = cleaned.index("hooks:")
        if h + 1 >= len(cleaned) or not cleaned[h + 1].startswith(" "):
            del cleaned[h]
    return cleaned


def add_hooks(lines, script):
    if "hooks:" not in lines:
        lines += ["hooks:"]
    i = lines.index("hooks:")
    end = next((j for j in range(i + 1, len(lines)) if lines[j] and not lines[j].startswith(" ")), len(lines))
    block = lines[i + 1:end]
    for ev in EVENTS:
        entry = [f'    - command: "{script} {ev}"', "      timeout: 5"]
        if f"  {ev}:" in block:
            k = block.index(f"  {ev}:")
            m = k + 1
            while m < len(block) and block[m].startswith("    "):
                m += 1
            block[m:m] = entry
        else:
            block += [f"  {ev}:"] + entry
    lines[i + 1:end] = [MARK] + block
    return lines


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--profile")
    ap.add_argument("--remove", action="store_true")
    a = ap.parse_args()

    root = hermes_root()
    home = profile_home(root, a.profile)
    cfg = home / "config.yaml"
    if not cfg.exists():
        sys.exit(f"No config.yaml in {home}")
    target = root / "scripts" / "cronk_hermes.py"
    script = str(target).replace("\\", "/")
    if " " in script:
        sys.exit(f"Hermes runs hook scripts by a space-free path; {script} has a space.")

    if not a.remove:
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(Path(__file__).with_name("cronk_hermes.py"), target)

    text = cfg.read_text(encoding="utf-8")
    backup = cfg.with_name(f"config.yaml.bak-cronk-{time.strftime('%Y%m%d%H%M%S')}")
    shutil.copy2(cfg, backup)
    lines = strip_hooks(text.split("\n"), script)
    if not a.remove:
        lines = add_hooks(lines, script)
    new = "\n".join(lines)
    try:
        import yaml
        data = yaml.safe_load(new)
        hooks = (data or {}).get("hooks") or {}
        found = sum(1 for ev in EVENTS for e in hooks.get(ev) or [] if "cronk_hermes.py" in str(e.get("command")))
        assert found == (0 if a.remove else len(EVENTS)), found
    except ImportError:
        pass
    cfg.write_text(new, encoding="utf-8")

    allow = home / "shell-hooks-allowlist.json"
    data = json.loads(allow.read_text(encoding="utf-8-sig")) if allow.exists() else {"approvals": []}
    data["approvals"] = [x for x in data.get("approvals", []) if "cronk_hermes.py" not in str(x.get("command"))]
    if not a.remove:
        now = datetime.now(timezone.utc).isoformat()
        mtime = datetime.fromtimestamp(target.stat().st_mtime, tz=timezone.utc).isoformat().replace("+00:00", "Z")
        for ev in EVENTS:
            data["approvals"].append({"event": ev, "command": f"{script} {ev}", "approved_at": now,
                                      "script_mtime_at_approval": mtime})
    allow.write_text(json.dumps(data, indent=2), encoding="utf-8")

    print(("Removed Cronk's hooks from " if a.remove else "Cronk now follows Hermes sessions in ") + str(home))
    print(f"Backup of your config: {backup}")
    if not a.remove:
        print("Hermes picks the hooks up within about 30 s. Check with: hermes hooks list")


if __name__ == "__main__":
    main()
