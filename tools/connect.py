"""Add or remove Croco's approval hook for one project, preserving other hooks.

Connecting replaces a relay that another copy of the app (an older Tamagocode.app, a moved
Cronk.app) installed for the same source, so a project never runs two relays. Removing only
touches this copy's relay.

The relay always ends in silent success. Claude Code and Codex both read exit 2 from a
UserPromptSubmit or Stop hook as "block": the prompt is erased, or the turn can't end. Python
exits 2 when the relay it should run is gone (the app was moved, renamed or deleted), so the
command discards that error and succeeds. Codex runs the command with the user's own `$SHELL -lc`
(Claude Code with `sh -c`), so /bin/sh does the discarding, whatever that shell is."""
import argparse
import json
import os
from pathlib import Path
import shlex
import sys
import tempfile


PYTHON = "/usr/bin/python3"
SHELL = "/bin/sh"


def fail_soft_script(source):
    """Runs the relay, passed as $0, and succeeds silently even when python can't."""
    return PYTHON + ' "$0" ' + source + " 2>/dev/null || true"


def relay_command(relay, source):
    return shlex.join([SHELL, "-c", fail_soft_script(source), str(relay)])


def relay_path(entry, source):
    """The bridge/relay.py that a Croco relay group for `source` runs, from any copy of the app:
    exactly one command hook running it through the fail-soft /bin/sh wrapper, or bare on
    /usr/bin/python3 as older copies installed it. None for any other hook group."""
    if not isinstance(entry, dict) or set(entry) != {"hooks"}:
        return None
    hooks = entry["hooks"]
    if not isinstance(hooks, list) or len(hooks) != 1 or not isinstance(hooks[0], dict):
        return None
    command = hooks[0].get("command")
    if hooks[0].get("type") != "command" or not isinstance(command, str):
        return None
    try:
        words = shlex.split(command)
    except ValueError:
        return None
    bare = len(words) == 3 and words[0] == PYTHON and words[2] == source
    wrapped = len(words) == 4 and words[:3] == [SHELL, "-c", fail_soft_script(source)]
    path = words[1] if bare else words[3] if wrapped else ""
    return path if path.endswith("/bridge/relay.py") else None


def is_relay(entry, source):
    """Whether a hook group is a Croco relay for `source`, from any copy of the app."""
    return relay_path(entry, source) is not None


def configure(path, source, remove):
    relay = Path(__file__).resolve().parents[1] / "bridge/relay.py"
    command = relay_command(relay, source)
    original = path.read_text() if path.exists() else "{}"
    config = json.loads(original)
    hooks = config.setdefault("hooks", {})
    group = {"hooks": [{"type": "command", "command": command, "timeout": 2}]}
    # Explicit hook removal only touches the matching relay group.
    events = ["PermissionRequest", "PostToolUse", "Stop"]
    if source == "Claude":
        events.extend(["PostToolUseFailure", "SessionStart", "UserPromptSubmit"])
    for name in events:
        entries = hooks.get(name, [])
        if remove:
            # This copy's relay goes in either shape, so an upgraded copy leaves no line that blocks.
            entries = [entry for entry in entries if relay_path(entry, source) != str(relay)]
        else:
            # Another copy's relay goes; this copy's stays where it is, so connecting twice is a no-op.
            entries = [entry for entry in entries if entry == group or not is_relay(entry, source)]
            if group not in entries:
                entries.append(group)
        if entries:
            hooks[name] = entries
        else:
            hooks.pop(name, None)
    if not hooks:
        config.pop("hooks", None)
    if config == json.loads(original):
        return
    path.parent.mkdir(exist_ok=True, parents=True)
    with tempfile.NamedTemporaryFile("w", dir=path.parent, delete=False) as output:
        json.dump(config, output, indent=2)
        output.write("\n")
    os.replace(output.name, path)
    print(path)


def configure_hermes(remove, home=None):
    """Connects (or disconnects) every Hermes Agent profile: see hermes_hooks.py. Returns the
    profiles it found; a profile whose config Cronk can't edit safely is reported and skipped."""
    import hermes_hooks
    home = home or hermes_hooks.hermes_home()
    found = hermes_hooks.profiles(home)
    relay = Path(__file__).resolve().parents[1] / "bridge/relay.py"
    command = relay_command(relay, "Hermes")
    for profile in found:
        try:
            for path in hermes_hooks.configure(profile, command, remove):
                print(path)
        except (hermes_hooks.Unreadable, ValueError) as error:
            print(f"{profile / 'config.yaml'}: left as it is, {error}", file=sys.stderr)
    return found


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("project", type=Path, nargs="?")
    p.add_argument("--remove", action="store_true")
    p.add_argument("--hermes", action="store_true", help="connect Hermes Agent (every profile) instead of a project")
    args = p.parse_args()
    if args.hermes:
        if not configure_hermes(args.remove):
            sys.exit("Hermes Agent isn't set up on this computer (no config.yaml in ~/.hermes).")
        sys.exit(0)
    if args.project is None:
        p.error("Choose a project directory, or --hermes")
    target = args.project.resolve(strict=True)
    if not target.is_dir():
        p.error("Choose a project directory")
    configure(target / ".codex/hooks.json", "Codex", args.remove)
    configure(target / ".claude/settings.local.json", "Claude", args.remove)
