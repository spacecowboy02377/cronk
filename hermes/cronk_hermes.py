"""Hermes -> Cronk bridge (shell hook).

Translates Hermes shell-hook events into the Claude-Code-style hook messages Cronk's Windows app already
understands, and drops them on Cronk's local named pipe (\\\\.\\pipe\\cronk-events). No Cronk rebuild needed.

  on_session_start         -> SessionStart (startup)   : new-chat hop
  pre_llm_call             -> UserPromptSubmit         : busy, clears old signs
  post_tool_call           -> PostToolUse (tool kind)  : working (read/edit/search)
  on_human_input_request   -> PermissionRequest / Notification(elicitation_dialog) : "need ur OK!" / "a question!"
  on_human_input_resolved  -> PostToolUse (same id)    : puts the sign away
  on_session_end           -> Stop / Interrupt         : "done! <3"

Only routing fields and a project label are sent (never prompts or tool input), as Cronk's own relay does.
Silent, always exits 0, never blocks Hermes: if Cronk isn't running the pipe doesn't exist and we return at once.
Kanban workers and subagents are skipped so only your own chats move him.
"""
import json
import os
import sys
import time

PIPE = r"\\.\pipe\cronk-events"
LOG = os.path.join(os.environ.get("LOCALAPPDATA", ""), "hermes", "state", "cronk_hermes.log")

TOOLS = {  # Hermes tool -> Cronk's tool names (SessionModel.Tools)
    "read_file": "read", "write_file": "write", "patch": "edit",
    "search_files": "grep", "web_search": "websearch", "web_extract": "webfetch",
}
QUESTION_KINDS = {"clarify", "elicitation", "secret"}


def log(msg):
    try:
        if os.path.exists(LOG) and os.path.getsize(LOG) > 512_000:
            os.replace(LOG, LOG + ".old")
        with open(LOG, "a", encoding="utf-8") as f:
            f.write(time.strftime("%Y-%m-%d %H:%M:%S ") + msg + "\n")
    except Exception:
        pass


def translate(event, data):
    extra = data.get("extra") or {}
    if extra.get("kanban_task_id") or data.get("parent_session_id") or extra.get("parent_session_id"):
        return None
    session = str(data.get("session_id") or extra.get("session_id") or extra.get("session_key") or "hermes")
    label = str(data.get("profile") or "") or os.path.basename(str(data.get("cwd") or "")) or "hermes"
    msg = {"session_id": "hermes-" + session, "source": "Claude", "ts": time.time(), "cwd": label}

    if event == "on_session_start":
        msg.update(hook_event_name="SessionStart", startup="startup")
    elif event == "pre_llm_call":
        msg["hook_event_name"] = "UserPromptSubmit"
    elif event == "post_tool_call":
        msg.update(hook_event_name="PostToolUse",
                   tool_name=TOOLS.get(str(data.get("tool_name") or ""), str(data.get("tool_name") or "")))
    elif event == "on_human_input_request":
        rid = str(extra.get("request_id") or "")
        kind = str(extra.get("kind") or "")
        if kind in QUESTION_KINDS:
            msg.update(hook_event_name="Notification", notification_type="elicitation_dialog", tool_use_id=rid)
        else:  # approval, sudo, ...
            msg.update(hook_event_name="PermissionRequest", tool_use_id=rid)
    elif event == "on_human_input_resolved":
        msg.update(hook_event_name="PostToolUse", tool_use_id=str(extra.get("request_id") or ""), tool_name="")
    elif event == "on_session_end":
        reason = str(extra.get("turn_exit_reason") or "")
        interrupted = extra.get("interrupted") or "interrupt" in reason or extra.get("completed") is False
        msg["hook_event_name"] = "Interrupt" if interrupted else "Stop"
    else:
        return None
    return msg


def send(msg):
    """Write-only handle (GENERIC_WRITE alone: Cronk's pipe grants no more), like Cronk's own --relay."""
    import ctypes
    from ctypes import wintypes
    k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    k32.CreateFileW.restype = wintypes.HANDLE
    k32.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, wintypes.LPVOID,
                                wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
    k32.WriteFile.argtypes = [wintypes.HANDLE, wintypes.LPCVOID, wintypes.DWORD,
                              ctypes.POINTER(wintypes.DWORD), wintypes.LPVOID]
    k32.CloseHandle.argtypes = [wintypes.HANDLE]
    k32.FlushFileBuffers.argtypes = [wintypes.HANDLE]
    k32.WaitNamedPipeW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD]
    GENERIC_WRITE, OPEN_EXISTING, INVALID = 0x40000000, 3, wintypes.HANDLE(-1).value
    body = json.dumps(msg).encode("utf-8")[:4096]
    deadline = time.time() + 1.0
    while True:
        h = k32.CreateFileW(PIPE, GENERIC_WRITE, 0, None, OPEN_EXISTING, 0, None)
        if h and h != INVALID:
            try:
                n = wintypes.DWORD(0)
                ok = k32.WriteFile(h, body, len(body), ctypes.byref(n), None)
                k32.FlushFileBuffers(h)  # wait until Cronk has read it (WaitForPipeDrain)
                return bool(ok)
            finally:
                k32.CloseHandle(h)
        err = ctypes.get_last_error()
        if err == 2 or time.time() > deadline:  # 2 = Cronk not running
            if err != 2:
                log("pipe error %d" % err)
            return False
        k32.WaitNamedPipeW(PIPE, 200)  # 231 = all instances busy


def main():
    try:
        raw = sys.stdin.read()
        data = json.loads(raw) if raw.strip() else {}
        event = (sys.argv[1] if len(sys.argv) > 1 else "") or str(data.get("hook_event_name") or "")
        msg = translate(event, data)
        ok = bool(msg) and send(msg)
        ex = data.get("extra") or {}
        log("%s sid=%s parent=%s kanban=%s -> %s" % (event, data.get("session_id"), data.get("parent_session_id") or ex.get("parent_session_id"),
                                                     ex.get("kanban_task_id"), (msg or {}).get("hook_event_name") if ok else ("skip" if not msg else "nopipe")))
    except Exception as e:  # never fail Hermes
        log("error: %r" % (e,))
    return 0


if __name__ == "__main__":
    sys.exit(main())
