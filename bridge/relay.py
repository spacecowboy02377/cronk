"""Observe an approval hook. Send only routing fields to the running desktop pet."""
import hashlib
import json
import os
from pathlib import Path
import socket
import sys
import time

# Hermes Agent shell hooks, as the Claude Code hook each one stands for. Hermes starts a session
# at your first message, so its session start greets a new chat the way Claude's startup does.
HERMES_EVENTS = {
    "on_session_start": "SessionStart",
    "pre_llm_call": "UserPromptSubmit",
    "post_tool_call": "PostToolUse",
    "on_human_input_request": "PermissionRequest",
    "on_human_input_resolved": "PostToolUse",
    "on_session_end": "Stop",
}
# The kinds of human input with which Hermes asks you something, rather than for your OK.
HERMES_QUESTIONS = ("clarify", "elicitation", "secret")


def hermes(data):
    """A Hermes shell hook's payload in the shape of the Claude hook it stands for, or None for one
    Cronk doesn't follow: an event he doesn't know, or work by a subagent or a kanban worker, which
    never needs you itself. The Hermes profile's name stands in for the project folder."""
    extra = data.get("extra") if isinstance(data.get("extra"), dict) else {}
    name = data.get("hook_event_name")
    if name not in HERMES_EVENTS or data.get("parent_session_id") or extra.get("parent_session_id") \
            or extra.get("kanban_task_id"):
        return None
    profile = data.get("profile") if isinstance(data.get("profile"), str) and data.get("profile") else "default"
    hook = {"hook_event_name": HERMES_EVENTS[name], "session_id": data.get("session_id"),
            "cwd": "hermes" if profile == "default" else profile}
    if name == "on_session_start":
        hook["source"] = "startup"
    elif name in ("on_human_input_request", "on_human_input_resolved"):
        hook["tool_use_id"] = extra.get("request_id")
        if name == "on_human_input_request" and extra.get("kind") in HERMES_QUESTIONS:
            hook.update(hook_event_name="Notification", notification_type="elicitation_dialog")
    elif name == "on_session_end" and (extra.get("interrupted") or "interrupt" in str(extra.get("turn_exit_reason") or "")):
        hook["hook_event_name"] = "Interrupt"
    return hook


def forward(source, data, address):
    event = message(source, data)
    if event is None:
        return
    with socket.socket(socket.AF_UNIX, socket.SOCK_DGRAM) as channel:
        channel.setblocking(False)
        channel.sendto(json.dumps(event).encode(), str(address))


def message(source, data):
    """What the relay tells the pet about one hook, or None when it tells nothing."""
    if source == "Hermes" and (data := hermes(data)) is None:
        return None
    fields = ("hook_event_name", "session_id", "tool_use_id", "call_id", "notification_type")
    event = {key: data[key] for key in fields if isinstance(data.get(key), str)}
    event.update(source=source, ts=time.time(), cwd=Path(data.get("cwd") or "").name)
    if data.get("hook_event_name") == "SessionStart" and source in ("Claude", "Hermes"):
        event["startup"] = data.get("source") if data.get("source") in ("startup", "resume", "clear", "compact") else ""
        folder = data.get("cwd")
        if isinstance(folder, str) and os.path.isabs(folder):
            event["folder_id"] = hashlib.sha256(os.path.normpath(folder).encode()).hexdigest()
    return event


if __name__ == "__main__":
    try:
        forward(sys.argv[1], json.load(sys.stdin), Path.home() / "Library/Application Support/Tamagocode/events.sock")
    except (OSError, ValueError, TypeError, AttributeError, IndexError):
        pass
