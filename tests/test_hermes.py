"""Hermes Agent: its shell hooks reach Cronk as the Claude hooks they stand for, and connecting
Hermes adds and removes only Cronk's hooks and approvals, in every profile, without a YAML library."""
import contextlib
import io
import json
import os
from pathlib import Path
import sys
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "bridge"))
sys.path.insert(0, str(ROOT / "tools"))
from companion import Companion, Ledger  # noqa: E402
import connect  # noqa: E402
import hermes_hooks  # noqa: E402
import relay  # noqa: E402

try:
    import yaml
except ImportError:  # macOS's /usr/bin/python3: the edits are checked against the expected text only
    yaml = None

MAC = "/bin/sh -c '/usr/bin/python3 \"$0\" Hermes 2>/dev/null || true' /Applications/Cronk.app/Contents/Resources/bridge/relay.py"
OLD_MAC = "/bin/sh -c '/usr/bin/python3 \"$0\" Hermes 2>/dev/null || true' /Users/me/Old/Cronk.app/Contents/Resources/bridge/relay.py"
WINDOWS = '"C:\\Users\\me\\Apps\\Cronk\\Cronk.exe" --relay Hermes'


def hook(event, session="local-1", profile="wintermaul", **extra):
    return {"hook_event_name": event, "tool_name": None, "tool_input": None, "session_id": session,
            "cwd": "C:\\Users\\me", "profile": profile, "extra": {"kanban_task_id": None, **extra}}


class RelayTests(unittest.TestCase):
    def test_each_hermes_hook_as_the_claude_hook_it_stands_for(self):
        cases = [
            (hook("on_session_start"), {"hook_event_name": "SessionStart", "startup": "startup"}),
            (hook("pre_llm_call"), {"hook_event_name": "UserPromptSubmit"}),
            (hook("post_tool_call"), {"hook_event_name": "PostToolUse"}),
            (hook("on_human_input_request", kind="approval", request_id="r1"),
             {"hook_event_name": "PermissionRequest", "tool_use_id": "r1"}),
            (hook("on_human_input_request", kind="clarify", request_id="r2"),
             {"hook_event_name": "Notification", "notification_type": "elicitation_dialog", "tool_use_id": "r2"}),
            (hook("on_human_input_resolved", kind="clarify", request_id="r2", outcome="answered"),
             {"hook_event_name": "PostToolUse", "tool_use_id": "r2"}),
            (hook("on_session_end", completed=True), {"hook_event_name": "Stop"}),
            (hook("on_session_end", interrupted=True), {"hook_event_name": "Interrupt"}),
        ]
        for data, expected in cases:
            with self.subTest(data["hook_event_name"]):
                event = relay.message("Hermes", data)
                self.assertEqual({k: event[k] for k in expected}, expected)
                self.assertEqual((event["source"], event["session_id"], event["cwd"]), ("Hermes", "local-1", "wintermaul"))

    def test_only_routing_fields_leave_the_hook(self):
        data = hook("pre_llm_call", user_message="my secret prompt", conversation_history=["secret"])
        data["tool_input"] = {"path": "secret.txt"}
        self.assertNotIn("secret", json.dumps(relay.message("Hermes", data)))

    def test_workers_subagents_and_other_events_send_nothing(self):
        self.assertIsNone(relay.message("Hermes", hook("pre_llm_call", kanban_task_id="t_1")))
        self.assertIsNone(relay.message("Hermes", {**hook("pre_llm_call"), "parent_session_id": "local-0"}))
        self.assertIsNone(relay.message("Hermes", hook("pre_llm_call", parent_session_id="local-0")))
        self.assertIsNone(relay.message("Hermes", hook("post_api_request")))
        self.assertIsNone(relay.message("Hermes", {}))

    def test_the_default_profile_is_called_hermes(self):
        self.assertEqual(relay.message("Hermes", hook("pre_llm_call", profile="default"))["cwd"], "hermes")
        self.assertEqual(relay.message("Hermes", {**hook("pre_llm_call"), "profile": None})["cwd"], "hermes")

    def test_claude_and_codex_relays_are_unchanged(self):
        claude = relay.message("Claude", {"hook_event_name": "SessionStart", "session_id": "s", "source": "resume",
                                         "cwd": os.path.abspath("/code/pond")})
        self.assertEqual((claude["startup"], claude["cwd"]), ("resume", "pond"))
        self.assertIn("folder_id", claude)
        self.assertNotIn("startup", relay.message("Codex", {"hook_event_name": "SessionStart", "session_id": "s"}))


class ReaderTests(unittest.TestCase):
    """A Hermes session, relayed, as the reader sees it."""

    def setUp(self):
        self.pet = Companion(Ledger(":memory:"))

    def send(self, data):
        event = relay.message("Hermes", data)
        self.pet.handle("Hermes", event["session_id"], event, time.time(), True)

    def kinds(self):
        kinds = [e["kind"] for e in self.pet.events]
        self.pet.events.clear()
        return kinds

    def test_a_session_greets_works_asks_and_finishes(self):
        self.send(hook("on_session_start"))
        self.send(hook("pre_llm_call"))
        self.assertEqual(self.kinds(), ["new_chat", "work"])
        self.assertTrue(self.pet.report()["busy"])
        self.send(hook("on_human_input_request", kind="approval", request_id="r1"))
        waiting = self.pet.report()["waiting"]
        self.assertEqual([(w["source"], w["project"], w["reason"]) for w in waiting], [("Hermes", "wintermaul", "approval")])
        self.send(hook("on_human_input_resolved", kind="approval", request_id="r1", outcome="approved"))
        self.assertFalse(self.pet.pending)
        self.send(hook("on_human_input_request", kind="clarify", request_id="r2"))
        self.assertEqual(self.pet.report()["waiting"][0]["reason"], "question")
        self.send(hook("on_human_input_resolved", kind="clarify", request_id="r2"))
        self.assertFalse(self.pet.pending)
        self.kinds()
        self.send(hook("on_session_end"))
        self.assertEqual(self.kinds(), ["done"])
        self.assertFalse(self.pet.report()["busy"])

    def test_a_second_prompt_is_a_reply(self):
        self.send(hook("on_session_start"))
        self.pet.opened.clear()               # as if the chat opened a while ago
        self.send(hook("pre_llm_call"))
        self.assertIn("reply", self.kinds())

    def test_an_interrupted_turn_keeps_no_wait_and_says_nothing(self):
        self.send(hook("on_human_input_request", kind="approval", request_id="r1"))
        self.kinds()
        self.send(hook("on_session_end", interrupted=True))
        self.assertFalse(self.pet.pending)
        self.assertEqual(self.kinds(), [])


CONFIG = """model:
  default: some-model
hooks:
  # keep the screen awake while Hermes works
  pre_llm_call:
    - command: "C:/Users/me/AppData/Local/hermes/scripts/keep_awake.py start"
      timeout: 15
  on_session_end:
    - command: "C:/Users/me/AppData/Local/hermes/scripts/keep_awake.py stop"
      timeout: 15
hooks_auto_accept: false
security:
  redact_secrets: true
"""

# How PyYAML (and so Hermes's own `hermes config` writes) lays lists out: the dash level with the key.
INDENTLESS = """hooks:
  pre_llm_call:
  - command: echo hi
    timeout: 15
other: 1
"""


class ConfigTests(unittest.TestCase):
    def hooks(self, text):
        if yaml is None:
            self.skipTest("no PyYAML here")
        return (yaml.safe_load(text) or {}).get("hooks") or {}

    def assert_connected(self, text, command, others):
        hooks = self.hooks(text) if yaml else None
        if hooks is None:
            return
        for event in hermes_hooks.EVENTS:
            mine = [h for h in hooks.get(event) or [] if hermes_hooks.is_cronk(h.get("command"))]
            self.assertEqual(mine, [{"command": command, "timeout": 5}], event)
        theirs = {e: [h for h in hs if not hermes_hooks.is_cronk(h.get("command"))] for e, hs in hooks.items()}
        self.assertEqual({e: hs for e, hs in theirs.items() if hs}, others)

    def test_round_trip_keeps_everything_else_byte_for_byte(self):
        for text in (CONFIG, CONFIG.replace("\n", "\r\n"), INDENTLESS, "model: x\n", "model: x", "hooks: {}\nmodel: x\n"):
            with self.subTest(text[:20]):
                once = hermes_hooks.edit(text, WINDOWS, remove=False)
                self.assertEqual(hermes_hooks.edit(once, WINDOWS, remove=False), once)    # twice: no change
                back = hermes_hooks.edit(once, WINDOWS, remove=True)
                expected = "model: x\n" if text.startswith("hooks: {}") else text        # an empty map goes
                self.assertEqual(back, expected)
                if yaml:
                    self.assertEqual(yaml.safe_load(back), yaml.safe_load(text) if expected == text else yaml.safe_load(expected))

    def test_connected_hooks_are_what_hermes_reads(self):
        keep = {"pre_llm_call": [{"command": "C:/Users/me/AppData/Local/hermes/scripts/keep_awake.py start", "timeout": 15}],
                "on_session_end": [{"command": "C:/Users/me/AppData/Local/hermes/scripts/keep_awake.py stop", "timeout": 15}]}
        self.assert_connected(hermes_hooks.edit(CONFIG, WINDOWS, remove=False), WINDOWS, keep)
        self.assert_connected(hermes_hooks.edit(CONFIG, MAC, remove=False), MAC, keep)
        self.assert_connected(hermes_hooks.edit(INDENTLESS, MAC, remove=False), MAC,
                              {"pre_llm_call": [{"command": "echo hi", "timeout": 15}]})
        self.assert_connected(hermes_hooks.edit("model: x\n", WINDOWS, remove=False), WINDOWS, {})
        if yaml:
            self.assertEqual(yaml.safe_load(hermes_hooks.edit(CONFIG, WINDOWS, remove=False))["security"], {"redact_secrets": True})

    def test_another_copy_is_replaced_not_doubled(self):
        old = hermes_hooks.edit(CONFIG, OLD_MAC, remove=False)
        new = hermes_hooks.edit(old, MAC, remove=False)
        self.assertNotIn("/Users/me/Old/", new)
        self.assertEqual(new, hermes_hooks.edit(CONFIG, MAC, remove=False))

    def test_hooks_it_cant_read_are_left_alone(self):
        for text in ("hooks: {pre_llm_call: [{command: x}]}\n", "hooks:\n  pre_llm_call: [{command: x}]\n", "hooks:\n- x\n"):
            with self.subTest(text):
                with self.assertRaises(hermes_hooks.Unreadable):
                    hermes_hooks.edit(text, WINDOWS, remove=False)

    def test_which_commands_are_cronks(self):
        for command in (MAC, OLD_MAC, WINDOWS, '"C:/Program Files/Cronk/Cronk.exe" --relay Hermes',
                        "/usr/bin/python3 /Applications/Cronk.app/Contents/Resources/bridge/relay.py Hermes"):
            self.assertTrue(hermes_hooks.is_cronk(command), command)
        for command in ("C:/x/keep_awake.py start", '"C:/x/Cronk.exe" --relay Claude', MAC.replace("Hermes", "Codex"),
                        "echo Hermes", None, 5, "unbalanced ' quote"):
            self.assertFalse(hermes_hooks.is_cronk(command), command)


class ProfileTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.home = Path(self.tmp.name)
        (self.home / "profiles/work").mkdir(parents=True)
        (self.home / "profiles/empty").mkdir()           # no config.yaml: not a profile
        (self.home / "config.yaml").write_text(CONFIG)
        (self.home / "profiles/work/config.yaml").write_text(INDENTLESS)
        other = {"event": "pre_llm_call", "command": "C:/x/keep_awake.py start", "approved_at": "then"}
        (self.home / "shell-hooks-allowlist.json").write_text(json.dumps({"approvals": [other]}))
        self.other = other

        quiet = contextlib.redirect_stdout(io.StringIO())   # connect.py prints each file it changes
        quiet.__enter__()
        self.addCleanup(quiet.__exit__, None, None, None)

    def tearDown(self):
        self.tmp.cleanup()

    def approvals(self, profile):
        path = profile / hermes_hooks.ALLOWLIST
        return json.loads(path.read_text())["approvals"] if path.exists() else []

    def test_every_profile_connects_and_disconnects(self):
        found = connect.configure_hermes(False, self.home)
        self.assertEqual(found, [self.home, self.home / "profiles/work"])
        command = connect.relay_command(ROOT / "bridge/relay.py", "Hermes")
        for profile in found:
            approvals = self.approvals(profile)
            self.assertEqual(sorted((a["event"], a["command"]) for a in approvals if hermes_hooks.is_cronk(a["command"])),
                             sorted((e, command) for e in hermes_hooks.EVENTS))
            lines = (profile / "config.yaml").read_text().split("\n")
            _, block, _ = hermes_hooks._split(lines)
            commands = {name: [hermes_hooks._item_command(block[s:e]) for s, e in items]
                        for name, _, items in hermes_hooks._events(block)}
            self.assertTrue(all(command in commands[e] for e in hermes_hooks.EVENTS), commands)
        self.assertIn(self.other, self.approvals(self.home))
        before = {p: (p / "config.yaml").read_bytes() + (p / hermes_hooks.ALLOWLIST).read_bytes() for p in found}
        connect.configure_hermes(False, self.home)
        self.assertEqual(before, {p: (p / "config.yaml").read_bytes() + (p / hermes_hooks.ALLOWLIST).read_bytes() for p in found})
        connect.configure_hermes(True, self.home)
        self.assertEqual((self.home / "config.yaml").read_text(), CONFIG)
        self.assertEqual((self.home / "profiles/work/config.yaml").read_text(), INDENTLESS)
        self.assertEqual(self.approvals(self.home), [self.other])
        self.assertEqual(self.approvals(self.home / "profiles/work"), [])

    def test_a_profile_it_cant_read_is_skipped_not_broken(self):
        flow = "hooks: {pre_llm_call: [{command: x}]}\n"
        (self.home / "profiles/work/config.yaml").write_text(flow)
        connect.configure_hermes(False, self.home)
        self.assertEqual((self.home / "profiles/work/config.yaml").read_text(), flow)
        self.assertEqual(self.approvals(self.home / "profiles/work"), [])

    def test_no_hermes_means_nothing_found(self):
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual(connect.configure_hermes(False, Path(empty)), [])


if __name__ == "__main__":
    unittest.main()
