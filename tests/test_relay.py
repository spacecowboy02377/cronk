import hashlib
import socket
import json
import os
from pathlib import Path
import selectors
import subprocess
import sys
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "bridge"))
from relay import forward


class RelayTest(unittest.TestCase):
    def test_new_claude_chat_sends_only_routing_fields(self):
        with tempfile.TemporaryDirectory(dir="/tmp") as tmp, socket.socket(socket.AF_UNIX, socket.SOCK_DGRAM) as channel:
            address = str(Path(tmp)/"events.sock")
            channel.bind(address)
            path="/private/desk/pond"
            forward("Claude", {"hook_event_name":"SessionStart", "source":"startup","session_id":"s",
                               "cwd":path,"prompt":"private prompt"},address)
            event = json.loads(channel.recv(4096))
            self.assertEqual((event["source"],event["startup"],event["cwd"]),("Claude","startup","pond"))
            self.assertEqual(event["folder_id"],hashlib.sha256(path.encode()).hexdigest())
            self.assertNotIn("/private",json.dumps(event))
            self.assertNotIn("prompt",event)

    def test_two_apps_can_request_and_resolve_independently(self):
        with tempfile.TemporaryDirectory(dir="/tmp") as tmp:
            home = Path(tmp)
            support = home / "pet"
            proc = subprocess.Popen([sys.executable, "-B", "-u", "-c",
                "from pathlib import Path; import sys; from companion import run; run(Path(sys.argv[1]),Path(sys.argv[2]))",
                str(home), str(support)], cwd=ROOT/"bridge", stdout=subprocess.PIPE,
                env={k:v for k,v in os.environ.items() if k not in ("CODEX_HOME", "CLAUDE_CONFIG_DIR")})
            self.addCleanup(proc.stdout.close)
            self.addCleanup(proc.wait, 5)
            self.addCleanup(proc.terminate)
            with selectors.DefaultSelector() as sel:
                sel.register(proc.stdout, selectors.EVENT_READ)
                def update(expect):
                    end = time.monotonic() + 5
                    while time.monotonic() < end:
                        if sel.select(timeout=max(0, end-time.monotonic())):
                            line = proc.stdout.readline()
                            self.assertTrue(line, "reader terminated early")
                            report = json.loads(line)
                            if sorted(w["source"] for w in report["waiting"]) == expect:
                                return report
                    self.fail("timed out waiting for " + str(expect))
                update([])
                for source in ("Codex","Claude"):
                    forward(source, {"hook_event_name":"PermissionRequest","session_id":"same-id",
                              "tool_use_id":"T","cwd":"/work/pond", "tool_input":{"text":"private"}},
                            support/"events.sock")
                report = update(["Claude","Codex"])
                self.assertNotIn("private", json.dumps(report))
                forward("Codex", {"hook_event_name":"PostToolUse", "session_id":"same-id","tool_use_id":"T"}, support/"events.sock")
                update(["Claude"])
                forward("Claude", {"hook_event_name":"PostToolUseFailure", "session_id":"same-id","tool_use_id":"T"}, support/"events.sock")
                self.assertEqual(update([])["total"], 0)
