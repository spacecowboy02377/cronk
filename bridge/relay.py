"""Observe an approval hook. Send only routing fields to the running desktop pet."""
import hashlib
import json
import os
from pathlib import Path
import socket
import sys
import time


def forward(source, data, address):
    fields = ("hook_event_name", "session_id", "tool_use_id", "call_id", "notification_type")
    event = {key: data[key] for key in fields if isinstance(data.get(key), str)}
    event.update(source=source, ts=time.time(), cwd=Path(data.get("cwd") or "").name)
    if data.get("hook_event_name") == "SessionStart" and source == "Claude":
        event["startup"] = data.get("source") if data.get("source") in ("startup", "resume", "clear", "compact") else ""
        folder = data.get("cwd")
        if isinstance(folder, str) and os.path.isabs(folder):
            event["folder_id"] = hashlib.sha256(os.path.normpath(folder).encode()).hexdigest()
    with socket.socket(socket.AF_UNIX, socket.SOCK_DGRAM) as channel:
        channel.setblocking(False)
        channel.sendto(json.dumps(event).encode(), str(address))


if __name__ == "__main__":
    try:
        forward(sys.argv[1], json.load(sys.stdin), Path.home() / "Library/Application Support/Tamagocode/events.sock")
    except (OSError, ValueError, TypeError, AttributeError, IndexError):
        pass
