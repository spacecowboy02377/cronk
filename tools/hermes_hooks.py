"""Add or remove Cronk's hooks in Hermes Agent, preserving everything else.

Hermes keeps its shell hooks in each profile's config.yaml (a top-level `hooks:` map from event to a
list of `{command, timeout}`) and runs one only when the profile's shell-hooks-allowlist.json approves
that exact event and command. Its desktop app and gateway never ask, so connecting writes both. Every
profile is connected: the default one in the Hermes folder, and each under its `profiles/`.

macOS's /usr/bin/python3 has no YAML library, so the hooks block is edited line by line, by indent:
only Cronk's own list items (a command running `bridge/relay.py ... Hermes` or `--relay Hermes`, from
any copy of the app) and event keys left empty are touched. A config whose `hooks:` isn't a block map
Cronk can read (flow style, say) is left as it is and reported.
"""
import json
import os
from pathlib import Path
import re
import shlex
import tempfile
import time

EVENTS = ["on_session_start", "pre_llm_call", "post_tool_call",
          "on_human_input_request", "on_human_input_resolved", "on_session_end"]
TIMEOUT = 5
ALLOWLIST = "shell-hooks-allowlist.json"
_KEY = re.compile(r"^hooks:\s*(#.*)?$")
_EMPTY_KEY = re.compile(r"^hooks:\s*(\{\s*\}|null|~)?\s*(#.*)?$")


class Unreadable(ValueError):
    """The profile's hooks aren't laid out as a block map Cronk can edit safely."""


def hermes_home():
    """The Hermes folder: HERMES_ROOT, else %LOCALAPPDATA%\\hermes on Windows, else ~/.hermes."""
    if os.environ.get("HERMES_ROOT"):
        return Path(os.environ["HERMES_ROOT"])
    if os.name == "nt" and os.environ.get("LOCALAPPDATA"):
        return Path(os.environ["LOCALAPPDATA"]) / "hermes"
    return Path.home() / ".hermes"


def profiles(home):
    """Every profile folder with a config.yaml: the default one first, then the named ones by name."""
    found = [home] if (home / "config.yaml").is_file() else []
    if (home / "profiles").is_dir():
        found += sorted(p for p in (home / "profiles").iterdir() if (p / "config.yaml").is_file())
    return found


def is_cronk(command):
    """Whether a hook command is a Cronk relay for Hermes, from any copy of the app."""
    if not isinstance(command, str):
        return False
    try:
        words = shlex.split(command.replace("\\", "/"))
    except ValueError:
        return False
    windows = len(words) == 3 and words[0].lower().endswith(".exe") and words[1:] == ["--relay", "Hermes"]
    bare = len(words) == 3 and words[1].endswith("/bridge/relay.py") and words[2] == "Hermes"
    wrapped = len(words) == 4 and words[1] == "-c" and words[3].endswith("/bridge/relay.py") \
        and words[2].split()[2:3] == ["Hermes"]
    return windows or bare or wrapped


def _indent(line):
    return len(line) - len(line.lstrip(" "))


def _blank(line):
    return not line.strip() or line.lstrip().startswith("#")


def _scalar(text):
    """The value of a `command:` line, unquoted as YAML would for the plain, '' and "" forms."""
    text = text.strip()
    if text.startswith('"'):
        try:
            return json.loads(text[:text.rindex('"') + 1])
        except ValueError:
            return text
    if text.startswith("'"):
        return text[1:text.rindex("'")].replace("''", "'") if text.count("'") >= 2 else text
    return re.sub(r"\s+#.*$", "", text)


def _item_command(lines):
    """The command of one list item (its lines), or None."""
    for k, line in enumerate(lines):
        body = line.strip()[2:] if k == 0 else line.strip()
        if body.startswith("command:"):
            return _scalar(body[len("command:"):])
    return None


def _split(lines):
    """(before, block, after) around the top-level hooks map; block is None when there is none."""
    for i, line in enumerate(lines):
        if line.startswith("hooks:"):
            if not _EMPTY_KEY.match(line):
                raise Unreadable("its hooks aren't a block map")
            end = i + 1
            while end < len(lines) and (_blank(lines[end]) or _indent(lines[end]) > 0):
                end += 1
            if end < len(lines) and lines[end].startswith("-"):
                raise Unreadable("its hooks are a list, not a map")
            while end > i + 1 and not lines[end - 1].strip():
                end -= 1                          # trailing blank lines belong to what follows
            block = lines[i + 1:end]
            if not _KEY.match(line) and any(not _blank(b) for b in block):
                raise Unreadable("its hooks aren't a block map")
            return lines[:i], block, lines[end:]
    return lines, None, []


def _events(block):
    """[(name, key_line_index, [(start, end) of each list item])] for the block's event keys."""
    keys = [k for k, line in enumerate(block) if not _blank(line)]
    if not keys:
        return []
    width = _indent(block[keys[0]])
    out = []
    for k in keys:
        line = block[k]
        if _indent(line) == width and not line.lstrip().startswith("- "):
            name = line.strip().split(":", 1)[0].strip("'\"")
            if not re.search(r"^[^:]+:\s*(#.*)?$", line.strip()):
                raise Unreadable(f"its {name} hooks aren't a block list")
            out.append([name, k, []])
        elif _indent(line) < width or not out:
            raise Unreadable("its hooks are indented unevenly")
        # else: part of the current key's list (a "- " level with the key is YAML's indentless list)
    for n, (name, k, items) in enumerate(out):
        end = out[n + 1][1] if n + 1 < len(out) else len(block)
        dash = None
        for j in range(k + 1, end):
            line = block[j]
            if _blank(line):
                continue
            if line.lstrip().startswith("- ") and (dash is None or _indent(line) == dash):
                dash = _indent(line)
                items.append([j, j + 1])
            elif items and dash is not None and _indent(line) > dash:
                items[-1][1] = j + 1
            else:
                raise Unreadable(f"its {name} hooks aren't a block list")
    return [(name, k, [tuple(i) for i in items]) for name, k, items in out]


def edit(text, command, remove):
    """config.yaml's text with Cronk's hooks taken out, then (unless removing) added for `command`."""
    newline = "\r\n" if "\r\n" in text else "\n"
    lines = text.split(newline)
    before, block, after = _split(lines)
    had = block is not None
    block = list(block or [])
    drop = set()
    for name, k, items in _events(block):
        mine = [(s, e) for s, e in items if is_cronk(_item_command(block[s:e]))]
        for s, e in mine:
            drop.update(range(s, e))
        if mine and len(mine) == len(items):
            drop.add(k)                           # the key would be left empty
    block = [line for j, line in enumerate(block) if j not in drop]
    if not remove:
        events = _events(block)
        key_width = _indent(block[events[0][1]]) if events else 2
        dashes = [_indent(block[s]) for _, _, items in events for s, _ in items]
        dash = dashes[0] if dashes else key_width + 2
        quoted = json.dumps(command)
        for event in EVENTS:
            entry = [" " * dash + "- command: " + quoted, " " * (dash + 2) + f"timeout: {TIMEOUT}"]
            found = next(((k, items) for name, k, items in _events(block) if name == event), None)
            if found:
                k, items = found
                at = items[-1][1] if items else k + 1
                block[at:at] = entry
            else:
                while block and not block[-1].strip():
                    block.pop()
                block += [" " * key_width + event + ":"] + entry
    has_hooks = any(not _blank(line) for line in block)
    section = ["hooks:"] + block if has_hooks else []    # a map left empty goes, key and all
    if had:
        return newline.join(before + section + after)
    if not has_hooks:
        return text                               # no hooks before, none now
    # No hooks map yet: it goes at the end, before the final newline if there was one.
    body = before[:-1] if before and before[-1] == "" else before
    return newline.join(body + section + ([""] if before and before[-1] == "" else []))


def approved(allowlist, command, remove, mtime=None):
    """The allowlist with Cronk's approvals taken out, then (unless removing) one per event."""
    approvals = [a for a in allowlist.get("approvals", []) if not (isinstance(a, dict) and is_cronk(a.get("command")))]
    if not remove:
        now = time.strftime("%Y-%m-%dT%H:%M:%S+00:00", time.gmtime())
        approvals += [{"event": e, "command": command, "approved_at": now, "script_mtime_at_approval": mtime}
                      for e in EVENTS]
    return {**allowlist, "approvals": approvals}


def _write(path, text):
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile("w", dir=path.parent, delete=False, encoding="utf-8", newline="") as output:
        output.write(text)
    os.replace(output.name, path)


def configure(profile, command, remove, mtime=None):
    """Connects (or disconnects) one profile. Returns the files it changed."""
    changed = []
    config = profile / "config.yaml"
    original = config.read_text(encoding="utf-8-sig")
    updated = edit(original, command, remove)
    if updated != original:
        _write(config, updated)
        changed.append(config)
    allow = profile / ALLOWLIST
    raw = allow.read_text(encoding="utf-8-sig") if allow.exists() else ""
    current = json.loads(raw) if raw.strip() else {"approvals": []}
    if not isinstance(current, dict) or not isinstance(current.get("approvals", []), list):
        raise Unreadable(f"{allow} isn't an allowlist Cronk can read")
    wanted = approved(current, command, remove, mtime)
    same = [a for a in current.get("approvals", []) if isinstance(a, dict) and is_cronk(a.get("command"))]
    if remove and not same:
        return changed
    if not remove and sorted((a.get("event"), a.get("command")) for a in same) == sorted((e, command) for e in EVENTS):
        return changed                            # already approved: connecting twice changes nothing
    _write(allow, json.dumps(wanted, indent=2) + "\n")
    changed.append(allow)
    return changed
