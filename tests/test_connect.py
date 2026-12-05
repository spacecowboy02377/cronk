"""Connecting a project keeps one Cronk relay per source, even across copies of the app, and the
relay it installs never blocks Claude Code or Codex, even once the app it points at is gone."""
import json
import os
from pathlib import Path
import shlex
import shutil
import socket
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import connect  # noqa: E402

OLD = "/Applications/Tamagocode.app/Contents/Resources/bridge/relay.py"
THIS = str(ROOT / "bridge/relay.py")
UNRELATED = {"hooks": [{"type": "command", "command": "echo hi"}]}
CLAUDE_EVENTS = ["PermissionRequest", "PostToolUse", "Stop", "PostToolUseFailure", "SessionStart", "UserPromptSubmit"]
# Claude Code runs a hook's command with `sh -c`; Codex with the user's `$SHELL -lc`, whatever it is.
SHELLS = [shell for shell in (["/bin/sh", "-c"], ["/bin/zsh", "-lc"], ["/bin/bash", "-lc"], ["/bin/csh", "-c"],
                              ["/bin/tcsh", "-c"], ["/bin/ksh", "-c"], ["/bin/dash", "-c"]) if os.path.exists(shell[0])]


def group(command):
    return {"hooks": [{"type": "command", "command": command, "timeout": 2}]}


def old_group(path, source):
    """The relay as connect.py installed it before it failed soft."""
    return group("/usr/bin/python3 " + shlex.quote(path) + " " + source)


def script(source):
    return '/usr/bin/python3 "$0" ' + source + " 2>/dev/null || true"


def relay_group(path, source):
    return group(shlex.join(["/bin/sh", "-c", script(source), path]))


class ConnectTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.path = Path(self.folder.name) / "settings.local.json"

    def tearDown(self):
        self.folder.cleanup()

    def write(self, hooks):
        self.path.write_text(json.dumps({"hooks": hooks}))

    def hooks(self):
        return json.loads(self.path.read_text())["hooks"]

    def relays(self, name, source="Claude"):
        return [entry for entry in self.hooks()[name] if connect.is_relay(entry, source)]

    def test_reconnect_replaces_another_copys_relay(self):
        self.write({"PermissionRequest": [old_group(OLD, "Claude"), UNRELATED], "Stop": [old_group(OLD, "Claude")]})
        connect.configure(self.path, "Claude", False)
        for name in CLAUDE_EVENTS:
            self.assertEqual(self.relays(name), [relay_group(THIS, "Claude")], name)
        self.assertIn(UNRELATED, self.hooks()["PermissionRequest"])

    def test_reconnect_replaces_another_copys_fail_soft_relay(self):
        self.write({"Stop": [relay_group(OLD, "Claude")]})
        connect.configure(self.path, "Claude", False)
        self.assertEqual(self.relays("Stop"), [relay_group(THIS, "Claude")])

    def test_reconnect_upgrades_this_copys_old_relay(self):
        self.write({"Stop": [old_group(THIS, "Claude"), UNRELATED]})
        connect.configure(self.path, "Claude", False)
        self.assertEqual(self.hooks()["Stop"], [UNRELATED, relay_group(THIS, "Claude")])

    def test_reconnect_keeps_other_sources(self):
        codex = [old_group(OLD, "Codex"), relay_group(OLD, "Codex")]
        self.write({"Stop": codex})
        connect.configure(self.path, "Claude", False)
        self.assertEqual(self.hooks()["Stop"][:2], codex)

    def test_remove_only_touches_this_copy(self):
        others = [old_group(OLD, "Claude"), relay_group(OLD, "Claude")]
        self.write({"Stop": others + [old_group(THIS, "Claude"), relay_group(THIS, "Claude")]})
        connect.configure(self.path, "Claude", True)
        self.assertEqual(self.hooks()["Stop"], others)

    def test_connecting_twice_changes_nothing(self):
        self.write({"Stop": [relay_group(THIS, "Claude"), UNRELATED]})
        connect.configure(self.path, "Claude", False)
        before = self.path.read_text()
        connect.configure(self.path, "Claude", False)
        self.assertEqual(self.path.read_text(), before)
        self.assertEqual(self.hooks()["Stop"], [relay_group(THIS, "Claude"), UNRELATED])

    def test_is_relay_ignores_other_shapes(self):
        old = old_group(OLD, "Claude")["hooks"][0]["command"]
        new = relay_group(OLD, "Claude")["hooks"][0]["command"]
        for entry in ["text", {}, {"hooks": []}, UNRELATED,
                      group("/usr/bin/python3 'unbalanced Claude"),
                      group("/usr/bin/python3 /x/other.py Claude"),
                      group(old + " 2>/dev/null || true"),
                      group(old + " && rm -rf ~"),
                      group(new + " && rm -rf ~"),
                      group(new + " extra"),
                      group(shlex.join(["/bin/sh", "-c", script("Claude") + "; rm -rf ~", OLD])),
                      group(shlex.join(["/bin/bash", "-c", script("Claude"), OLD])),
                      group(shlex.join(["/bin/sh", "-c", script("Claude"), "/x/other.py"])),
                      old_group(OLD, "Claude") | {"matcher": "Bash"}]:
            self.assertFalse(connect.is_relay(entry, "Claude"), entry)

    def test_is_relay_knows_both_command_shapes(self):
        for entry in (old_group(OLD, "Claude"), relay_group(OLD, "Claude")):
            self.assertTrue(connect.is_relay(entry, "Claude"), entry)
            self.assertFalse(connect.is_relay(entry, "Codex"), entry)


class InstalledHookTests(unittest.TestCase):
    """Runs the commands a copy of the app installs, the way Claude Code and Codex run them."""

    def setUp(self):
        # /tmp keeps the relay's socket path under the Unix socket length limit.
        self.folder = tempfile.TemporaryDirectory(dir="/tmp")
        self.home = Path(self.folder.name).resolve()
        self.app = self.home / "Walter's Cronk 2.app"
        resources = self.app / "Contents/Resources"
        for name in ("tools/connect.py", "bridge/relay.py"):
            (resources / name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(ROOT / name, resources / name)
        self.project = self.home / "pond"
        self.project.mkdir()
        subprocess.run([sys.executable, "-B", str(resources / "tools/connect.py"), str(self.project)],
                       check=True, capture_output=True)

    def tearDown(self):
        self.folder.cleanup()

    def command(self, name):
        hooks = json.loads((self.project / name).read_text())["hooks"]
        commands = {entry["hooks"][0]["command"] for entries in hooks.values() for entry in entries}
        self.assertEqual(len(commands), 1, commands)
        return commands.pop()

    def commands(self):
        """The one relay command each tool's hook file holds, by source."""
        return {"Claude": self.command(".claude/settings.local.json"), "Codex": self.command(".codex/hooks.json")}

    def run_hook(self, shell, command, event):
        return subprocess.run([*shell, command], input=json.dumps(event).encode(), capture_output=True,
                              cwd=self.project, env={"HOME": str(self.home), "PATH": "/usr/bin:/bin"}, timeout=10)

    def test_hooks_succeed_silently_once_the_app_is_gone(self):
        commands = self.commands()
        shutil.rmtree(self.app)
        event = {"hook_event_name": "UserPromptSubmit", "session_id": "s", "cwd": str(self.project), "prompt": "hi"}
        for shell in SHELLS:
            for source, command in commands.items():
                with self.subTest(shell=shell[0], source=source):
                    run = self.run_hook(shell, command, event)
                    self.assertEqual((run.returncode, run.stdout, run.stderr), (0, b"", b""))

    def test_hooks_still_reach_cronk_while_the_app_is_there(self):
        address = self.home / "Library/Application Support/Tamagocode/events.sock"
        address.parent.mkdir(parents=True)
        event = {"hook_event_name": "Stop", "session_id": "s", "cwd": str(self.project)}
        with socket.socket(socket.AF_UNIX, socket.SOCK_DGRAM) as channel:
            channel.bind(str(address))
            channel.settimeout(5)
            for shell in SHELLS:
                for source, command in self.commands().items():
                    with self.subTest(shell=shell[0], source=source):
                        run = self.run_hook(shell, command, event)
                        self.assertEqual((run.returncode, run.stdout, run.stderr), (0, b"", b""))
                        sent = json.loads(channel.recv(4096))
                        self.assertEqual((sent["source"], sent["hook_event_name"], sent["cwd"]), (source, "Stop", "pond"))


if __name__ == "__main__":
    unittest.main()
