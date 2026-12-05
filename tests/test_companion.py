import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "bridge"))
from companion import Companion, Ledger, Watcher


class EventTests(unittest.TestCase):
    def setUp(self):
        self.pet = Companion(Ledger(":memory:"))

    def send(self, source, record, session="s", live=True):
        self.pet.handle(source, session, record, time.time(), live)

    def test_codex_dual_usage_and_legacy_repeats(self):
        response = {"type": "token_usage_record", "payload": {"response_id": "r", "usage":
                    {"output_tokens": 90, "input_tokens": 990, "reasoning_output_tokens": 28}}}
        legacy = {"type": "event_msg", "payload": {"type": "token_count", "info": {
                  "total_token_usage": {"output_tokens": 990}, "last_token_usage": {"output_tokens": 90}}}}
        for entry in (response, legacy, response, legacy):
            self.send("Codex", entry)
        self.assertEqual(self.pet.ledger.total, 90)
        self.send("Codex", legacy, "old", live=False)
        self.send("Codex", legacy, "old")
        legacy["payload"]["info"]["total_token_usage"]["output_tokens"] += 90
        self.send("Codex", legacy, "old")
        self.send("Codex", legacy, "old")
        self.assertEqual(self.pet.ledger.total, 180)

    def test_claude_partial_updates_and_relaunch(self):
        with tempfile.TemporaryDirectory() as folder:
            db = Path(folder) / "xp.db"
            self.pet = Companion(Ledger(db))
            def output(amount, live):
                self.send("Claude", {"type":"assistant", "message":{"id":"same","usage":{"output_tokens":amount}}}, live=live)
            output(40, False)
            output(40, True)
            output(60, True)
            self.assertEqual(self.pet.ledger.total, 20)
            self.pet.ledger.db.close()
            self.pet = Companion(Ledger(db))
            output(60, False)
            output(100, True)
            output(100, True)
            self.assertEqual(self.pet.ledger.total, 60)
            self.pet.ledger.db.close()

    def test_parallel_waits_and_async_ack(self):
        wait = {"hook_event_name":"PermissionRequest","tool_use_id":"A","cwd":"/code/Rocket"}
        self.send("Claude", wait)
        self.send("Claude", {"hookEvent":"PermissionRequest"})
        self.send("Codex", {"type":"response_item","payload":{"type":"function_call","name":"request_user_input_async","call_id":"Q"}})
        self.send("Codex", {"type":"response_item","payload":{"type":"function_call_output","call_id":"Q"}})
        self.send("Claude", {"hook_event_name":"PostToolUse","tool_use_id":"different"})
        self.assertEqual(len(self.pet.pending), 2)
        self.send("Claude", {"hook_event_name":"PostToolUse","tool_use_id":"A"})
        self.assertEqual([w["source"] for w in self.pet.pending.values()], ["Codex"])
        self.send("Codex", {"type":"event_msg","payload":{"type":"user_message"}})
        self.assertFalse(self.pet.pending)

    def test_same_permission_keeps_identity_when_richer_hook_arrives(self):
        self.send("Claude", {"hookEvent":"PermissionRequest"})
        first = self.pet.report()["waiting"][0]
        self.send("Claude", {"hook_event_name":"PermissionRequest","tool_use_id":"A"})
        self.send("Claude", {"hook_event_name":"PermissionRequest","tool_use_id":"A"})
        identified = self.pet.report()["waiting"][0]
        self.assertEqual((identified["request"], identified["at"]), (first["request"], first["at"]))
        self.send("Claude", {"hook_event_name":"PermissionRequest","tool_use_id":"B"})
        self.assertEqual(len({wait["request"] for wait in self.pet.report()["waiting"]}), 2)

    def test_claude_question_resolves_only_matching_tool(self):
        self.send("Claude", {"type":"assistant","cwd":"/private/pond","message":{"content":[
            {"type":"tool_use","name":"AskUserQuestion","id":"Q","input":{"questions":["secret?"]}}]}})
        self.assertEqual(self.pet.report()["waiting"][0]["project"], "pond")
        self.assertNotIn("secret", json.dumps(self.pet.report()))
        self.send("Claude", {"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"X"}]}})
        self.assertTrue(self.pet.pending)
        self.send("Claude", {"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"Q"}]}})
        self.assertFalse(self.pet.pending)

    def test_existing_logs_new_records_and_partial_rotation(self):
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            now = time.time()
            log = home / ".claude/projects/project/claude.jsonl"
            log.parent.mkdir(parents=True)
            def record(msg, at):
                return json.dumps({"type":"assistant","timestamp":at,"sessionId":"c","cwd":"/repo",
                                   "message":{"id":msg,"usage":{"output_tokens":120}}})
            log.write_text(record("past", now-10) + "\n")
            w = Watcher(home, self.pet, now)
            w.discover(now)
            self.assertEqual(w.poll(now)["total"], 0)
            with log.open("a") as f:
                f.write(record("new", now+1))
            self.assertEqual(w.poll(now+1)["total"], 0)
            with log.open("a") as f:
                f.write("\n")
            self.assertEqual(w.poll(now+2)["total"], 120)
            log.rename(log.with_suffix(".old"))
            log.write_text(record("new", now+1) + "\n" + record("after", now+3) + "\n")
            self.assertEqual(w.poll(now+3)["total"], 240)

    def test_a_closed_claude_session_stops_waiting(self):
        # Closing a terminal kills Claude Code without a SessionEnd hook, and the logs the bridge
        # replays still show its approval, so Croco waited on it for a day. Claude Code keeps
        # ~/.claude/sessions/<pid>.json while a session runs. A wait is dropped once the process that
        # owned its session has exited, or, replayed from old logs, when no running session holds it.
        # A live wait with no owner on record (its id changed under /clear or --resume) is kept:
        # dropping a real prompt is worse than a stale one. Without that folder nothing is dropped.
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            now = time.time()
            w = Watcher(home, self.pet, now - 60)
            def ask(session, at, live=True):
                self.pet.handle("Claude", session, {"hook_event_name": "PermissionRequest", "session_id": session}, at, live)
            for session in ("open", "closed", "cleared", "owned"):
                ask(session, now - 30)
            ask("history", now - 3600, live=False)
            self.pet.handle("Codex", "codex", {"type": "event_msg", "payload": {"type": "exec_approval_request",
                                                                               "call_id": "x"}}, now - 30, True)
            waiting = lambda at: sorted(x["session"] for x in w.poll(at)["waiting"])
            everyone = ["cleared", "closed", "codex", "history", "open", "owned"]
            self.assertEqual(waiting(now), everyone)                          # no sessions folder: keep all
            sessions = home / ".claude/sessions"
            sessions.mkdir(parents=True)
            child = subprocess.Popen(["sleep", "30"])
            try:
                (sessions / f"{os.getpid()}.json").write_text(json.dumps({"pid": os.getpid(), "sessionId": "open"}))
                (sessions / "999999.json").write_text(json.dumps({"pid": 999999, "sessionId": "closed"}))   # dead
                (sessions / f"{child.pid}.json").write_text(json.dumps({"pid": child.pid, "sessionId": "owned"}))
                self.assertEqual(waiting(now), ["cleared", "codex", "open", "owned"])
                child.kill()
                child.wait()
                (sessions / f"{child.pid}.json").unlink()                          # its owner exits
                self.assertEqual(waiting(now + 1), ["cleared", "codex", "open"])
                self.assertEqual(waiting(now + 3600), ["cleared", "codex", "open"])  # no owner on record: kept
            finally:
                child.kill()
                child.wait()

    def test_coding_entrances_and_replays(self):
        def meta(sid, folder, live=True):
            self.send("Codex", {"type":"session_meta","payload":{"cwd":folder}}, sid, live)
        meta("old", "/first/pond", False)
        meta("new", "/first/pond")
        meta("new", "/first/pond")
        meta("elsewhere", "/second/pond")
        self.assertEqual([e["kind"] for e in self.pet.events], ["new_chat","new_project"])
        self.pet.events.clear()
        self.send("Claude", {"type":"user","cwd":"/first/pond","message":{"content":"hi"}}, "c")
        self.assertEqual([e["kind"] for e in self.pet.events], ["new_chat","work"])
        self.assertTrue(self.pet.report()["busy"])
        self.send("Claude", {"hook_event_name":"Stop"}, "c")
        self.assertFalse(self.pet.report()["busy"])

    def test_actual_desktop_reply_resolves_one_question(self):
        def record(payload, at, typ="response_item"):
            self.pet.handle("Codex","desktop",{"type":typ,"payload":payload},at,True)
        for at,call in [(1,"A"),(2,"A"),(3,"B")]:
            record({"type":"function_call","name":"functions.request_user_input_async","call_id":call},at)
        self.assertEqual([w["at"] for w in self.pet.report()["waiting"]], [1,3])
        record({"type":"task_complete"},4,"event_msg")
        record({"type":"message","role":"user","content":[{"text":"<environment_context>…"}]},5)
        self.assertEqual(len(self.pet.pending),2)
        body=json.dumps([{"questionItemId":json.dumps(["request_user_input_async","A",0]),"answer":"yes"}])
        record({"type":"message","role":"user","content":[{"text":"<send_user_message_question_reply>"+body+"</send_user_message_question_reply>"}]},6)
        self.assertEqual([w["request"] for w in self.pet.report()["waiting"]],["B"])
        self.assertEqual(sum(e["kind"]=="reply" for e in self.pet.events),1)
        self.assertNotIn("answer",json.dumps(self.pet.report()))
        self.assertTrue(self.pet.report(now=7)["busy"])
        record({"type":"turn_complete"},8,"event_msg")
        self.assertFalse(self.pet.report(now=8)["busy"])

    def test_worker_never_raises_a_human_greeting_or_alert(self):
        self.send("Codex",{"type":"session_meta","payload":{"source":{"subagent":{}},"cwd":"/work/pond"}})
        self.send("Codex",{"type":"event_msg","payload":{"type":"task_started"}})
        self.send("Codex",{"type":"event_msg","payload":{"type":"request_user_input","id":"q"}})
        self.assertFalse(self.pet.events or self.pet.pending or self.pet.report()["busy"])

    def test_project_hook_round_trip(self):
        with tempfile.TemporaryDirectory() as tmp:
            project = Path(tmp) / "project"
            config = project / ".claude/settings.local.json"
            config.parent.mkdir(parents=True)
            original = {"hooks":{"Stop":[{"hooks":[{"type":"command","command":"existing"}]}]}, "other":True}
            config.write_text(json.dumps(original))
            args = [sys.executable, str(ROOT/"tools/connect.py"), str(project)]
            subprocess.run(args, check=True, capture_output=True)
            once = config.read_bytes()
            subprocess.run(args, check=True, capture_output=True)
            self.assertEqual(once, config.read_bytes())
            subprocess.run(args+["--remove"], check=True, capture_output=True)
            self.assertEqual(json.loads(config.read_bytes()), original)


if __name__ == "__main__":
    unittest.main()
