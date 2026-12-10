# Claude Code Island

[![CI](https://github.com/alecsenechal-droid/claude-code-island/actions/workflows/ci.yml/badge.svg)](https://github.com/alecsenechal-droid/claude-code-island/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)

**Français : [README.fr.md](README.fr.md)**

Notifications for [Claude Code](https://code.claude.com) that tell you *which session* needs you and *what it is asking*, as a small Windows 11 style card that slides down from the top of your screen instead of a generic toast in the bottom-right corner.

<p align="center">
  <img src="docs/preview-dark.png" alt="Five example cards in dark theme: a permission request with Allow/Deny, a question, a plan, a finished task and an error" width="49%">
  <img src="docs/preview-light.png" alt="The same cards in light theme" width="49%">
</p>

> Unofficial community project. Not affiliated with or endorsed by Anthropic or Microsoft.
>
> **The Claude logo:** on your machine each card shows the Claude icon so you recognize at once who is talking. The icon is read at runtime from your own installed Claude desktop app and is never stored in this repository, which is why the screenshots above show the fallback (the project's colored initial). Without the Claude app, or with `"logo": false`, you get that fallback. The icon is ringed in a per-session color so sessions stay distinguishable.

## Why

When Claude Code works in the background, the built-in notification says little: *"Claude needs your permission"*. With three sessions open you do not know which one, nor what for. This tool shows:

| You see | Source |
|---|---|
| **Project folder + git branch** and a colored initial, so each session is recognizable at a glance | `cwd` of the event |
| **What Claude wants to run** (`Bash`: `npm test`, `Edit`: `src/app.ts`...) | `PermissionRequest` |
| **The question and its options** | `PermissionRequest` for `AskUserQuestion` |
| **The plan** waiting for approval | `PermissionRequest` for `ExitPlanMode` |
| **Finished** with the first lines of the last message | `Stop` |
| **Stopped on an error** | `StopFailure` |
| **Waiting for your reply**, MCP server questions, sign-in results | `Notification`, `Elicitation` |
| The session's **title** or first prompt, to tell two sessions in the same folder apart | `SessionStart`, `UserPromptSubmit` |

Cards that need you stay until you act; the others fade by themselves. A card disappears as soon as you answer in the terminal.

### Design

Built from Microsoft's Windows 11 / Fluent guidance, not from a macOS clone: 8 px corners on the card and 4 px on controls, Segoe UI Variable, status colors from the Fluent palette (informational / success / critical) **plus a different glyph per status** so color is never the only signal, your Windows accent color on the primary button, light/dark follows Windows, high-contrast themes are honored, and animation uses the Fluent curves (333 ms *Direct Entrance* in, 167 ms *Soft Out* with a fade, 250 ms *Point to Point* when cards reflow). With "Animation effects" off in Windows, cards appear without movement. Cards never take keyboard focus, and clicks pass through the transparent shadow.

## Install

Requirements: Windows 10 or 11, Claude Code. Nothing else: no admin rights, no SDK. It compiles itself with the C# compiler that ships with Windows (about 3 seconds).

### With Claude Code (recommended)

Paste this to Claude:

> Install claude-code-island from https://github.com/alecsenechal-droid/claude-code-island following its CLAUDE.md.

### Or by hand

```powershell
irm https://raw.githubusercontent.com/alecsenechal-droid/claude-code-island/main/install.ps1 | iex
```

The script downloads this repository, builds it into `~\.claude-code-island`, backs up and edits `~\.claude\settings.json` to add the hooks, and plays a short demo. Read [`install.ps1`](install.ps1) first if you like; it is short.

**Last step (only you can do it):** Claude and Claude Code have their own Windows notifications, and hooks cannot suppress them. To avoid seeing every alert twice, turn them off in *Settings > System > Notifications* (`start ms-settings:notifications`).

## Use

Nothing to launch. Claude Code runs a tiny hook command (`cci.exe hook`, ~60 ms) on each event; the first one starts a background process (`cci-island.exe`) that draws the cards. Try it any time:

```powershell
~\.claude-code-island\cci.exe demo
```

| Action | Result |
|---|---|
| Click a card | Brings forward the window whose title contains the project folder (best effort) |
| Click the **x** | Dismisses it |
| `Ctrl+Alt+X` | Dismisses all cards |
| Hover | Pauses the fade-out countdown |

### The pastille: every session at a glance

A slim pill sits at the top of the screen as soon as Claude Code has told the island about a session. It shows one glyph and name per session, most urgent first: a ringed dot **needs you**, a check is **done**, an open ring is **working**, a cross is an **error**, two bars mean **waiting for your next message**. Hover it to open the full list with each session's state and how long ago it changed; click a row to jump to that session's window. Cards stack just below it. To get rid of it, open the list and click **x Hide** (it stays off), or run `cci.exe pill off`; `cci.exe pill on` brings it back (same as `"pill": true` in `config.json`).

<p align="center">
  <img src="docs/preview-pill-dark.png" alt="The pastille collapsed and open, dark theme" width="49%">
  <img src="docs/preview-pill-light.png" alt="The pastille collapsed and open, light theme" width="49%">
</p>

### On your phone and Apple Watch (ntfy)

Away from your desk, send the same alerts to your iPhone, and from there to your Apple Watch, through [ntfy](https://ntfy.sh) (free, open source, no account).

```powershell
~\.claude-code-island\cci.exe notify-setup     # creates a private random topic and prints the 3 steps below
~\.claude-code-island\cci.exe notify-test      # sends a test alert
```

1. Install the **ntfy** app on your iPhone and allow its notifications.
2. In ntfy, subscribe to the topic that `notify-setup` printed (keep the `ntfy.sh` server).
3. In the iPhone **Watch** app: *Notifications > ntfy > Mirror iPhone Alerts* (the default). The watch shows alerts while the iPhone is locked.

When it pushes: at once for every card when you have been away from the keyboard and mouse for 60 s (`ntfyIdleSec`) or if `ntfyAlways` is on; otherwise only a card that needs you and is still unanswered after 10 s (`ntfyDelaySec`). A card you answer in time is never pushed, and finished/error cards are not pushed while you are working at the PC.

**Privacy:** the public ntfy server is not private, and the topic name is the only secret, so `notify-setup` generates a long random one and you should not share it. By default only the project, the branch and a plain-language sentence ("Task finished", "Claude needs your permission") are sent, never commands, questions or messages; set `ntfyContent` to `true` to include them, or use a [self-hosted server](https://docs.ntfy.sh/install/) with `ntfyServer` and `ntfyToken`.

### Allow / Deny from the card (experimental, off by default)

Set `"interactive": true` in the config and permission cards get **Allow** / **Deny** buttons (`Ctrl+Alt+Y` / `Ctrl+Alt+N`). The answer is sent back through Claude Code's `PermissionRequest` hook. If you do nothing for 20 seconds, or close the card, Claude Code shows its normal prompt, so you can never get stuck. Whether a blocking `PermissionRequest` hook may wait for a click is not spelled out in the documentation, hence *experimental*. Try it with `cci.exe demo --interactive`.

## Configuration

Optional file `~\.claude-code-island\config.json`; every key is optional. Restart the island after editing (`cci.exe quit`; it restarts by itself on the next event).

| Key | Default | Meaning |
|---|---|---|
| `anchor` | `"top-center"` | `"top-center"` or `"top-right"` |
| `interactive` | `false` | Allow / Deny buttons on permission cards |
| `interactiveTimeoutSec` | `20` | Wait for a click, then fall back to Claude Code's prompt (3 to 120) |
| `maxVisible` | `5` | Stack size (1 to 10); oldest passive card leaves first |
| `ttlDoneSec` / `ttlWaitingSec` / `ttlInfoSec` / `ttlErrorSec` | `8` / `15` / `6` / `20` | Seconds before a passive card fades |
| `dismissOnProgress` | `true` | Drop a permission card once the transcript shows the session moved on |
| `hotkeys` | `true` | `Ctrl+Alt+Y` / `N` / `X` |
| `theme` | `"auto"` | `"auto"`, `"light"` or `"dark"` |
| `language` | `"auto"` | `"auto"`, `"en"` or `"fr"` |
| `logo` | `true` | Show the Claude icon from your installed Claude app (falls back to the project initial) |
| `pill` | `true` | Always-on pastille listing every session |
| `ntfyTopic` | none | Turns on phone / watch alerts (set by `cci notify-setup`) |
| `ntfyServer` / `ntfyToken` | `"https://ntfy.sh"` / none | Server to use; token only for a private server |
| `ntfyDelaySec` / `ntfyIdleSec` | `10` / `60` | Unanswered delay; "away" threshold in seconds without input |
| `ntfyAlways` | `false` | Push every card at once, even when you are at the PC |
| `ntfyContent` | `false` | Include command / question / summary text in the push (default: titles only) |
| `logEvents` | `false` | Also log event content locally (default logs only event names) |

## How it works

```
Claude Code ──hook (stdin JSON)──> cci.exe hook ──named pipe──> cci-island.exe ──> cards
                                   (~60 ms, async)   (current user only)   (layered windows, GDI+)
```

* One C# code base compiled twice: `cci.exe` (console: hook client and CLI) and `cci-island.exe` (same code, no console window: the background island).
* Hooks are registered in the user settings file in exec form (`command` + `args`, no shell quoting issues), `async` except `PermissionRequest`.
* The pipe is restricted to your Windows account. The island makes no network calls.
* Cards are per-pixel-alpha layered windows (`UpdateLayeredWindow`) drawn with GDI+, topmost, no-activate, click-through outside the card.

## Privacy

Everything stays on your machine unless you turn on the ntfy channel (see above), which sends only titles by default. The island makes no other network call. By default `~\.claude-code-island\events.log` contains only timestamps, event names, short session ids and tool names (capped at 512 KB). Command text is kept out of the log unless you set `logEvents` to `true`.

## Troubleshooting

```powershell
~\.claude-code-island\cci.exe doctor
```

prints the version, whether the island runs, how many hooks are registered and the last events. Please attach its output to bug reports.

* **No card appears:** check `doctor` shows `11/11` hooks, then run `cci.exe demo`. If the demo works but Claude Code events do not, run `/hooks` inside Claude Code to see whether the entries are loaded.
* **Two notifications for each event:** turn off Claude in *Settings > System > Notifications* (see above).
* **Remove it completely:** `~\.claude-code-island\uninstall.ps1` (or run [`uninstall.ps1`](uninstall.ps1) from a checkout). It removes only its own hook entries, after making a backup.

## What is verified, and what is not

Honesty matters more than a clean README:

* **Verified:** the 82 built-in checks (`cci.exe selftest`, run in CI) feed the real island realistic hook payloads built from Claude Code's documented schemas: card creation, replacement instead of duplicates, dismissal rules, session disambiguation, pastille states, stack limit, Allow/Deny round trip, settings merge and uninstall that keep your other hooks, rendering at 100 to 200 % scaling in both themes. The ntfy channel is tested against a local fake server: payload, titles-only privacy default, "answered in time means no push", and the unanswered delay.
* **Not verified by the author:** the last hop to the phone and watch (ntfy.sh to the iPhone app to the Apple Watch). It relies on ntfy's iOS app and on the watch mirroring iPhone alerts; run `cci.exe notify-test` to check it on your own devices.
* **Not yet verified against live sessions:** that `AskUserQuestion` and `ExitPlanMode` reach `PermissionRequest` hooks in every Claude Code version; that hooks fire the same way in the Claude desktop app as in the CLI; that a blocking `PermissionRequest` hook may wait for a click (hence *interactive* being opt-in); that `session_title` is provided when you rename a session. When one of these does not hold the island degrades gracefully (falls back to the plain `Notification` card, or the first prompt as label). Reports from real use are very welcome.

## Contributing

Issues and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md). AI assistants: see [CLAUDE.md](CLAUDE.md) / [AGENTS.md](AGENTS.md). Security reports: [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE)
