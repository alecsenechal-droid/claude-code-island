# Security policy

## Supported versions

Only the latest release receives fixes.

| Version | Supported |
| ------- | --------- |
| latest  | yes       |
| older   | no        |

## What this tool touches

claude-code-island runs locally. It receives hook events from Claude Code on standard input, draws a window on your screen, and (when you enable it) can answer Claude Code's permission prompts on your behalf **only when you click a button**. It makes no network connections and sends nothing anywhere.

Things worth reporting:

- A way for another local process or user to make the island approve a permission request without a click by the user at the keyboard.
- A way for crafted hook input (for example a tool command or file path containing control characters or very long text) to crash the island, escape its rendering, or execute code.
- Anything in the installer that writes outside the files it documents.

## Reporting a vulnerability

Please **do not open a public issue**. Use GitHub's private vulnerability reporting: go to the repository's **Security** tab and choose **Report a vulnerability**. You should get a first reply within a week.
