# claude-code-island: instructions for AI assistants (Claude and others)

Claude Code Island replaces Claude Code's generic notifications with a small Windows 11 style card at the top of the screen that shows which session needs the user and what it is asking (permission, question, plan, finished, error). Repo: https://github.com/alecsenechal-droid/claude-code-island

If a user asked you to **install** it, follow "Install". For anything else, see the other sections.

## Install

Requirements: Windows 10/11, Windows PowerShell 5.1 (built in), Claude Code. No admin rights, no SDK: it is compiled on the user's machine with the C# compiler that ships with Windows.

1. **Tell the user what will change, and get a clear yes first.** The installer (a) creates `~\.claude-code-island` with two executables, and (b) **edits the user's Claude Code settings file `~\.claude\settings.json`** to add 11 hook entries (a timestamped backup `settings.json.cci-backup-*` is written first, and only entries that run `cci.exe` are ever touched). If the user wants the build only, pass `-NoHooks`.
2. **Run the installer in the user's real terminal, not in a sandboxed or virtualized shell.** It writes under the user profile; an app-private or sandboxed shell (for example a packaged desktop app) may write to a private copy the user never sees. In Claude desktop, use the terminal tool (e.g. `run_in_terminal`). If you only have a sandboxed shell, give the user the command and ask them to run it.
3. The command (one line):

   ```powershell
   irm https://raw.githubusercontent.com/alecsenechal-droid/claude-code-island/main/install.ps1 | iex
   ```

   You may fetch and read `install.ps1` to the user's satisfaction first; it is short. It downloads this repository's source, builds it with `csc.exe`, registers the hooks with `cci.exe install-hooks`, and plays a short demo.
4. **Verify**:

   ```powershell
   ~\.claude-code-island\cci.exe doctor
   ```

   Expect `hooks: 11/11 events registered`. (`island: not running` is normal until the first Claude Code event or demo.) If the user's Claude Code session does not pick up the hooks, ask them to run `/hooks` inside Claude Code once, or restart the session.
5. **Tell the user the last steps, which only they can do:**
   * To avoid duplicate alerts, turn off Claude / Claude Code in *Settings > System > Notifications* (`start ms-settings:notifications` opens it). Hooks cannot suppress the built-in notifications. Do not change notification settings on their behalf unless they ask.
   * Ask them to look at the top of their screen while `~\.claude-code-island\cci.exe demo` plays. You usually cannot see the cards yourself: they are layered windows that screen-capture tools often miss.

Do not install anywhere else (not `%APPDATA%` / `%LOCALAPPDATA%`), and do not add extra persistence (no scheduled task, no Run key, no Startup shortcut). The island is started on demand by the hooks.

If editing `~\.claude\settings.json` is refused (for example by a permission rule), do not work around it: tell the user and have them run the command themselves.

## Phone and Apple Watch alerts (optional, ask first)

Only if the user wants alerts on their phone or watch. Explain that it sends alerts through the public ntfy.sh server (titles only by default: project, branch, alert type; never commands) and that the topic name is the only secret. With their agreement run `~\.claude-code-island\cci.exe notify-setup`, which writes a random `ntfyTopic` into `config.json` and prints the steps only the user can do: install the **ntfy** iPhone app, subscribe to the printed topic, and keep *Mirror iPhone Alerts* on for ntfy in the iPhone Watch app. Then run `cci.exe notify-test` and ask them whether the alert arrived on the phone and the watch. Do not repeat the topic anywhere else, and do not create accounts for them.

## Uninstall

```powershell
~\.claude-code-island\uninstall.ps1
```

Removes only its own hook entries (after a backup), stops the process and deletes `~\.claude-code-island` (add `-KeepConfig` to keep `config.json`). Mention that Claude's Windows notifications can be re-enabled in Settings > System > Notifications.

## Customize

Optional `~\.claude-code-island\config.json` (all keys optional; see the README table): `anchor`, `interactive`, `maxVisible`, `ttl*Sec`, `theme`, `language`, `logo`, `pill`, `hotkeys`, `logEvents`, and the `ntfy*` keys. Restart the island afterwards: `~\.claude-code-island\cci.exe quit` (it restarts itself on the next event).

## Working on the code

* Sources are in `src/*.cs`, compiled twice by `build.ps1` with **csc.exe from .NET Framework 4, which is the C# 5 compiler**: no string interpolation (`$""`), no `?.`, no `out var`, no expression-bodied members, no `nameof`.
* Keep every `.ps1` and `.cs` file **ASCII-only**. Windows PowerShell 5.1 reads BOM-less files as ANSI; in C# write non-ASCII characters as `\uXXXX` escapes. `tests/run.ps1` enforces this.
* `.\tests\run.ps1` is the full local check: ASCII, parse, build, `cci.exe selftest` (pure functions, renderer, and the live island fed with realistic payloads on a private pipe), preview rendering, and an install/uninstall round trip into temp folders. The selftest briefly shows cards on screen. Tests never touch a real island or real settings (they set `CCI_PIPE` and `CCI_HOME`).
* `cci.exe dump --out <dir> [--lang fr]` renders `preview-dark/light[-fr].png` without showing anything: use it for visual checks and to refresh `docs/`.
* Design reference: Microsoft Windows 11 / Fluent guidance (motion 167/250/333 ms, 8 px transient-surface radius, Segoe UI Variable, status colors, elevation). Claude Code hooks reference: https://code.claude.com/docs/en/hooks . Keep changes consistent with both.
* **Never commit the Claude logo or any Anthropic asset.** Cards load the icon at runtime from the user's installed Claude app (`src/AppIcon.cs`); `cci.exe dump` leaves it out unless `--logo` is passed, so previews in `docs/` must be generated without that flag.
* Hooks must never break or slow Claude Code: `cci.exe hook` swallows every exception and exits 0; all events are `async` except `PermissionRequest`.
* CI (`.github/workflows/ci.yml`) runs `tests/run.ps1` on `windows-latest` and uploads the previews.
