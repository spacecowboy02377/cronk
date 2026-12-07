# Cronk × Hermes Agent

Cronk reacts to [Hermes Agent](https://hermes-agent.nousresearch.com/docs) sessions the way he reacts to Claude Code
and Codex: a hop for a new chat, busy while Hermes works, his **need ur OK!** sign when Hermes asks for an approval,
**a question!** when it asks you something, and **done! ♥** when a long turn finishes. The name under his sign is your
Hermes profile.

Windows only for now (it talks to the Windows app's local pipe). No change to Cronk himself: use the normal
[Cronk-Windows.zip](https://github.com/waltwildwest/cronk/releases/latest).

## Set it up

1. Have Cronk running (`Cronk.exe`, opened normally, **not** "Run as administrator": Windows blocks normal programs
   from talking to an admin app, so hooks can't reach him).
2. In this folder, run the installer with Hermes's own Python (it has everything it needs):

   ```
   %LOCALAPPDATA%\hermes\hermes-agent\venv\Scripts\python.exe install.py
   ```

   Add `--profile NAME` for a named Hermes profile. It copies `cronk_hermes.py` to `%LOCALAPPDATA%\hermes\scripts\`,
   adds six shell hooks to the profile's `config.yaml` (a backup is kept beside it) and approves them in the profile's
   `shell-hooks-allowlist.json`. Hermes picks them up within about 30 seconds.
3. Check: `hermes hooks list` shows six `cronk_hermes.py` hooks as **allowed**. Send Hermes a message and watch him.

To take it out again: `install.py --remove` (add `--profile NAME` if you used one).

## What maps to what

| Hermes hook | Sent to Cronk as | He does |
|---|---|---|
| `on_session_start` | `SessionStart` (startup) | new-chat celebration (Hermes starts a session at your first message) |
| `pre_llm_call` | `UserPromptSubmit` | reply hop, busy |
| `post_tool_call` | `PostToolUse` (read/edit/search mapped) | busy |
| `on_human_input_request` | `PermissionRequest`, or `Notification` `elicitation_dialog` for clarify/elicitation/secret | sign: need ur OK! / a question! |
| `on_human_input_resolved` | `PostToolUse` with the same id | sign goes away |
| `on_session_end` | `Stop` (or `Interrupt` when the turn was cut short) | done! ♥ after a long turn |

The bridge writes the same routing-only message Cronk's own `--relay` sends to `\\.\pipe\cronk-events`: event name,
a session id, a request id and the profile name. Never prompts, tool input or code. If Cronk isn't running it returns
at once and Hermes never waits on it; every error is swallowed. Kanban workers and subagents are skipped, so only your
own chats move him.

A one-line-per-event log is kept at `%LOCALAPPDATA%\hermes\state\cronk_hermes.log` (capped at about 0.5 MB) so you can
see what reached him.

## Good to know

- Editing `cronk_hermes.py` changes its timestamp; run `install.py` again so the approval matches.
- If he hops but never shows a sign, check `hermes hooks list` for anything **not allowlisted**.
