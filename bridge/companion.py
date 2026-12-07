"""Local event reader for Tamagocode. The UI receives labels, counts and state only."""
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import re
import socket
import sqlite3
import sys
import time

SUPPORT = Path.home() / "Library/Application Support/Tamagocode"
DAY = 86400
GRACE = 10   # seconds a new prompt may beat its session's file in <config>/sessions
LIMIT = 2 * 1024 * 1024
ASK = {"askuserquestion", "request_user_input", "request_user_input_async"}
TOOLS = {"read": "read", "edit": "edit", "write": "edit", "multiedit": "edit",
         "apply_patch": "edit", "grep": "search", "glob": "search",
         "websearch": "search", "webfetch": "search"}
UUID = re.compile(r"[0-9a-fA-F-]{36}$")


def stamp(value):
    if isinstance(value, (float, int)):
        return value / 1000 if value > 1e11 else value
    try:
        return dt.datetime.fromisoformat(value.replace("Z", "+00:00")).timestamp()
    except (ValueError, AttributeError, OverflowError):
        return 0


def label(path):
    return "".join(c for c in Path(str(path or "")).name if c.isprintable())[:48]


class Ledger:
    """One receipt per model response. Claude can repeat a message with higher usage."""
    def __init__(self, db):
        self.db = sqlite3.connect(db, timeout=3)
        self.db.execute("CREATE TABLE IF NOT EXISTS meals (receipt TEXT PRIMARY KEY, amount INTEGER NOT NULL)")
        columns = {col[1] for col in self.db.execute("PRAGMA table_info(meals)")}
        if "seen" not in columns:
            with self.db:
                self.db.execute("ALTER TABLE meals ADD COLUMN seen INTEGER NOT NULL DEFAULT 0")
                self.db.execute("UPDATE meals SET seen=amount")
        self.db.execute("CREATE TABLE IF NOT EXISTS encounters (identity TEXT PRIMARY KEY)")
        self.known = {row[0] for row in self.db.execute("SELECT identity FROM encounters")}
        self.total = self.db.execute("SELECT COALESCE(SUM(amount),0) FROM meals").fetchone()[0]

    def first(self, kind, value, digest=None):
        identity = kind + "/" + (digest or hashlib.sha256(value.encode()).hexdigest())
        if identity in self.known:
            return False
        with self.db:
            inserted = self.db.execute("INSERT OR IGNORE INTO encounters VALUES (?)", (identity,)).rowcount
        self.known.add(identity)
        return bool(inserted)

    def eat(self, receipt, amount, live=True):
        if type(amount) is not int or amount <= 0 or not receipt:
            return 0
        with self.db:
            credited, seen = self.db.execute("SELECT amount, seen FROM meals WHERE receipt=?", (receipt,)).fetchone() or (0, 0)
            delta = max(0, amount - seen) if live else 0
            if amount > seen:
                self.db.execute("INSERT OR REPLACE INTO meals(receipt,amount,seen) VALUES (?,?,?)",
                                (receipt, credited + delta, amount))
        self.total += delta
        return delta


class Companion:
    def __init__(self, ledger):
        self.ledger = ledger
        self.names = {}
        self.pending = {}
        self.ceiling = {}
        self.modern = set()
        self.events = []
        self.active = {}
        self.last_reply = {}
        self.opened = {}
        self.background = set()

    def emit(self, kind, source, sid, **extras):
        self.events.append(dict(kind=kind, source=source, project=self.names.get((source, sid), ""), **extras))

    def report(self, now=None):
        pending = sorted(self.pending.values(), key=lambda w: w["at"])
        now = time.time() if now is None else now
        busy = any(at >= now-1800 for at in self.active.values())
        return dict(total=self.ledger.total, waiting=pending, events=self.events, busy=busy)

    def handle(self, source, session, obj, at, live):
        key = (source, session)
        payload = obj.get("payload") or {}
        record = obj.get("type", "")
        folder = obj.get("cwd") or payload.get("cwd") or ""
        project = label(folder)
        if project:
            self.names[key] = project
        if record == "session_meta" and isinstance(payload.get("source"), dict) and "subagent" in payload["source"]:
            self.background.add(key)
        def notice(kind, **details):
            if key in self.background and kind != "meal":
                return
            if kind in ("work", "meal") and key not in self.background:
                self.active[key] = at
            elif kind == "done":
                self.active.pop(key, None)
            if live:
                self.emit(kind, source, session, **details)
        def encounter(announce):
            if key in self.background: return
            first_chat = self.ledger.first("chat", source + "/" + session)
            digest = obj.get("folder_id")
            if isinstance(digest, str) and re.fullmatch("[0-9a-f]{64}", digest):
                first_folder = self.ledger.first("folder", "", digest)
            else:
                first_folder = (isinstance(folder, str) and os.path.isabs(folder)
                                and self.ledger.first("folder", os.path.normpath(folder)))
            if announce and live and first_chat:
                self.opened[key] = at
                notice("new_project" if first_folder else "new_chat")
        def reply():
            # Prompt hooks and transcripts describe the same submission. New chat gets its own greeting.
            if at-self.last_reply.get(key, -1e12)>2 and at-self.opened.get(key, -1e12)>5:
                notice("reply")
            self.last_reply[key] = at
        def wait(what, call):
            if key in self.background: return
            call = str(call or "unidentified")
            if call == "unidentified" and any(k == key and v["reason"] == what for (k, _), v in self.pending.items()):
                return
            previous = self.pending.get((key, call)) or self.pending.get((key, "async-" + call))
            if what == "approval" and not previous:
                previous = self.pending.pop((key, "unidentified"), None)
            at_first = previous["at"] if previous else at
            request = previous["request"] if previous else call
            if (key, "async-"+call) in self.pending:
                return
            self.pending[(key, call)] = dict(source=source, session=session, project=self.names.get(key, ""),
                                             reason=what, at=at_first, request=request,
                                             live=live or bool(previous and previous.get("live")),
                                             owner=previous.get("owner") if previous else None)
        def clear(call=None, fallback=False, keep_async=False):
            resolved = False
            if call:
                resolved = self.pending.pop((key, str(call)), None) is not None
            if fallback:
                resolved = self.pending.pop((key, "unidentified"), None) is not None or resolved
            if resolved:
                reply()
            if call is None and not fallback:
                for seq in [seq for seq in self.pending if seq[0] == key and not (keep_async and seq[1].startswith("async-"))]:
                    del self.pending[seq]
        def user_message(content, kinds=()):
            # Codex Desktop also uses role=user for environment and agent envelopes.
            if kinds and not any(isinstance(k, str) and k.startswith("user.") for k in kinds):
                return
            text = next((b.get("text", "") for b in content if isinstance(b, dict) and b.get("text")), "") if isinstance(content, list) else content
            text = text.lstrip() if isinstance(text, str) else ""
            if text.startswith(("<environment_context>", "<subagent_notification>", "<agent_message", "<collaboration_mode>")):
                return
            if text.startswith("<send_user_message_question_reply>"):
                try:
                    answers = json.loads(text.split(">", 1)[1].rsplit("<", 1)[0])
                    for answer in answers:
                        route = json.loads(answer["questionItemId"])
                        if isinstance(route, list) and len(route)>1:
                            clear("async-" + str(route[1]))
                except (ValueError, KeyError, TypeError):
                    return
            else:
                clear()
            reply()
            notice("work", action="start")
        def tool(name, call=None):
            short = str(name or "").split(".")[-1].lower()
            if short in ASK:
                wait("question", call)
            elif short in TOOLS:
                notice("work", action=TOOLS[short])
        def eat(receipt, amount):
            if receipt:
                delta = self.ledger.eat(source + "/" + session + "/" + str(receipt), amount, live)
                if delta:
                    notice("meal", amount=delta)

        if obj.get("hook_event_name") or obj.get("hookEvent") or ("ts" in obj and record):
            event = obj.get("hook_event_name") or obj.get("hookEvent") or record
            call = obj.get("tool_use_id") or obj.get("call_id")
            if event == "SessionStart":
                encounter(obj.get("startup") == "startup" or obj.get("trigger") == "startup")
            elif event == "PermissionRequest":
                wait("approval", call)
            elif event == "Notification" and obj.get("notification_type") in ("permission_prompt", "elicitation_dialog"):
                wait("approval" if obj["notification_type"] == "permission_prompt" else "question", call)
            elif event in ("PostToolUse", "PostToolUseFailure"):
                clear(call, fallback=True)
                notice("work", action=TOOLS.get(str(obj.get("tool_name") or obj.get("toolName")).lower(), ""))
            elif event == "UserPromptSubmit":
                reply()
                clear()
                notice("work", action="start")
            elif event in ("SessionEnd", "Stop", "Interrupt"):
                self.active.pop(key, None)
                clear(keep_async=event == "Stop")
                if event == "Stop":
                    notice("done")
            return

        if source == "Codex":
            typ = payload.get("type", "")
            call = payload.get("call_id") or payload.get("id")
            if record == "session_meta":
                encounter(True)
            elif record == "token_usage_record":
                self.modern.add(key)
                eat(payload.get("response_id"), (payload.get("usage") or {}).get("output_tokens", 0))
            elif record == "event_msg" and typ == "token_count":
                info = payload.get("info") or {}
                total = (info.get("total_token_usage") or {}).get("output_tokens")
                last = (info.get("last_token_usage") or {}).get("output_tokens", 0)
                if type(total) is int:
                    previous = self.ceiling.get(key, max(0, total-last))
                    if key not in self.modern and total > previous:
                        eat("total-" + str(total), min(last, total-previous))
                    self.ceiling[key] = total
            elif record == "response_item":
                if typ == "message" and payload.get("role") == "user":
                    metadata = payload.get("internal_chat_message_metadata_passthrough") or {}
                    user_message(payload.get("content"), metadata.get("content_item_kinds", ()))
                elif typ in ("function_call", "custom_tool_call"):
                    tool(payload.get("name"), call)
                    # Async dialogs remain outstanding after their immediate tool acknowledgement.
                    if str(payload.get("name", "")).endswith("request_user_input_async") and (key, str(call)) in self.pending:
                        self.pending[(key, "async-" + str(call))] = self.pending.pop((key, str(call)))
                elif typ in ("function_call_output", "custom_tool_call_output"):
                    clear(call, fallback=True)
            elif record == "event_msg":
                if typ in ("request_user_input", "exec_approval_request", "apply_patch_approval_request"):
                    wait("question" if typ == "request_user_input" else "approval", call)
                elif typ in ("user_message", "task_started", "turn_started"):
                    if typ == "user_message":
                        user_message(payload.get("message"))
                    else:
                        notice("work", action="start")
                elif typ in ("turn_aborted", "task_complete", "turn_complete"):
                    self.active.pop(key, None)
                    clear(keep_async=typ != "turn_aborted")
                    if typ != "turn_aborted":
                        notice("done")
            return

        msg = obj.get("message") or {}
        if record == "assistant" and isinstance(msg, dict):
            encounter(False)
            self.active[key] = at
            eat(msg.get("id"), (msg.get("usage") or {}).get("output_tokens", 0))
            blocks = msg.get("content")
            if isinstance(blocks, list):
                for block in blocks:
                    if isinstance(block, dict) and block.get("type") == "tool_use":
                        tool(block.get("name"), block.get("id"))
            if msg.get("stop_reason") == "end_turn":
                clear()
                notice("done")
        elif record == "user" and isinstance(msg, dict):
            content = msg.get("content")
            results = [b for b in content if isinstance(b, dict) and b.get("type") == "tool_result"] if isinstance(content, list) else []
            if results:
                for result in results:
                    clear(result.get("tool_use_id"), fallback=True)
            elif not obj.get("isMeta") and not obj.get("isSidechain") and content:
                encounter(not obj.get("parentUuid"))
                reply()
                clear()
                notice("work", action="start")


class Tail:
    """Read complete JSONL records in bounded chunks, including across writes/rotation."""
    def __init__(self, path, source, initial):
        self.path, self.source = path, source
        st = path.stat()
        self.inode = st.st_ino
        self.offset = max(0, st.st_size - LIMIT) if initial else 0
        self.skip = self.offset > 0
        self.remainder = b""
        self.project = ""
        self.background = False
        self.session = path.stem
        if source == "Codex":
            match = UUID.search(path.stem)
            self.session = match.group() if match else path.stem
            with path.open("rb") as stream:
                try:
                    meta = json.loads(stream.readline(LIMIT))
                    if meta.get("type") == "session_meta":
                        self.project = label(meta.get("payload", {}).get("cwd"))
                        origin = meta["payload"].get("source")
                        self.background = isinstance(origin, dict) and "subagent" in origin
                except (ValueError, AttributeError):
                    pass

    def read(self):
        st = self.path.stat()
        if self.inode != st.st_ino or st.st_size < self.offset:
            self.offset, self.inode, self.remainder, self.skip = 0, st.st_ino, b"", False
        if self.offset == st.st_size:
            return
        with self.path.open("rb") as stream:
            stream.seek(self.offset)
            data = self.remainder + stream.read(LIMIT)
            self.offset = stream.tell()
        parts = data.split(b"\n")
        self.remainder = parts.pop()
        for line in parts:
            if self.skip:
                self.skip = False
                continue
            if not line or len(line) > LIMIT:
                continue
            try:
                obj = json.loads(line)
            except (ValueError, UnicodeDecodeError):
                continue
            if isinstance(obj, dict):
                yield obj
        if len(self.remainder) >= LIMIT:
            self.remainder, self.skip = b"", True


def claude_home(home):
    return Path(os.environ.get("CLAUDE_CONFIG_DIR", home / ".claude"))


def claude_session_owners(home):
    """Session id -> pid, from the <config>/sessions/<pid>.json files Claude Code keeps while a
    session runs; None when that folder is missing (liveness unknown)."""
    folder = claude_home(home) / "sessions"
    if not folder.is_dir():
        return None
    owners = {}
    for path in folder.glob("*.json"):
        try:
            info = json.loads(path.read_text())
            owners[str(info["sessionId"])] = int(info["pid"])
        except (OSError, ValueError, KeyError, TypeError):
            continue
    return owners


def process_alive(pid):
    try:
        os.kill(pid, 0)
    except PermissionError:
        return True                   # running, just not ours to signal
    except OSError:
        return False
    return True


def candidates(home):
    codex = Path(os.environ.get("CODEX_HOME", home / ".codex"))
    claude = claude_home(home)
    for base, pattern, source in [(codex / "sessions", "*/*/*/*.jsonl", "Codex"),
                                  (claude / "projects", "*/*.jsonl", "Claude"),
                                  (home / ".cockpit/events", "*.jsonl", "Claude")]:
        for path in base.glob(pattern):
            yield path, source
    yield home / ".tamagocode/events.log", "Claude"


class Watcher:
    def __init__(self, home, model, since):
        self.home, self.model, self.since = home, model, since
        self.streams = {}

    def discover(self, now):
        for path, source in candidates(self.home):
            try:
                if path in self.streams:
                    continue
                stat = path.stat()
                if stat.st_mtime >= now - DAY:
                    existing = getattr(stat, "st_birthtime", 0) < self.since
                    self.streams[path] = Tail(path, source, existing)
            except OSError:
                pass

    def poll(self, now, signals=()):
        batch = list(signals)
        for path, stream in list(self.streams.items()):
            try:
                if path.stat().st_mtime < now - DAY:
                    del self.streams[path]
                    continue
                for obj in stream.read():
                    at = stamp(obj.get("timestamp", obj.get("ts")))
                    if at < now - DAY:
                        continue
                    sid = obj.get("sessionId") or obj.get("session_id") or stream.session
                    if stream.background:
                        self.model.background.add((stream.source, sid))
                    if stream.project:
                        self.model.names[(stream.source, sid)] = stream.project
                    batch.append((at, stream.source, sid, obj))
            except OSError:
                self.streams.pop(path, None)
        self.model.events.clear()
        for at, source, sid, obj in sorted(batch, key=lambda row: row[0]):
            self.model.handle(source, sid, obj, at, at >= self.since)
        for key, wait in list(self.model.pending.items()):
            if wait["at"] < now-DAY:
                del self.model.pending[key]
        # Closing a terminal kills Claude Code without a SessionEnd hook, and replayed logs still
        # show its prompt. A Claude wait is dropped once the process that owned its session has
        # exited, or, replayed from old logs, when no running session holds it. A live wait with no
        # owner on record (its id changed under /clear or --resume) is kept: dropping a real prompt
        # is worse than a stale one.
        claude = [key for key, wait in self.model.pending.items() if wait["source"] == "Claude"]
        owners = claude_session_owners(self.home) if claude else None
        if owners is not None:
            for key in claude:
                wait = self.model.pending[key]
                pid = owners.get(wait["session"])
                if pid is not None and process_alive(pid):
                    wait["owner"] = pid
                    continue
                owner = wait.get("owner")
                exited = pid is not None or (owner is not None and not process_alive(owner))
                ghost = not wait.get("live") and wait["at"] < now-GRACE
                if exited or ghost:
                    del self.model.pending[key]
        return self.model.report(now)


def run(home=None, support=None):
    home = home or Path.home()
    support = support or SUPPORT
    support.mkdir(parents=True, exist_ok=True, mode=0o700)
    model = Companion(Ledger(support / "meals.sqlite"))
    watcher = Watcher(home, model, time.time())
    # The hook relays only while a pet is running. It always returns control to the coding app.
    address = support / "events.sock"
    channel = socket.socket(socket.AF_UNIX, socket.SOCK_DGRAM)
    address.unlink(missing_ok=True)
    channel.bind(str(address))
    os.chmod(address, 0o600)
    channel.setblocking(False)
    next_scan, last = 0, None
    parent = os.getppid()
    while os.getppid() == parent:
        now = time.time()
        if now >= next_scan:
            watcher.discover(now)
            next_scan = now + 5
        signals = []
        for _ in range(128):
            try:
                obj = json.loads(channel.recv(4096))
            except BlockingIOError:
                break
            except ValueError:
                continue
            if isinstance(obj, dict) and obj.get("source") in ("Codex", "Claude", "Hermes") and isinstance(obj.get("session_id"), str):
                signals.append((stamp(obj.get("ts")), obj["source"], obj["session_id"], obj))
        report = watcher.poll(now, signals)
        line = json.dumps(report, separators=(",", ":"))
        if line != last or report["events"]:
            print(line, flush=True)
            last = line
        time.sleep(0.8)


if __name__ == "__main__":
    try:
        run()
    except (BrokenPipeError, KeyboardInterrupt):
        pass
