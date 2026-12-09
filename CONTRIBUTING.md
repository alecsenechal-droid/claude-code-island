# Contributing

Thanks for helping. This is a small project; the bar is "does it make Claude Code notifications clearer, without ever getting in the way?".

## Quick start

```powershell
git clone https://github.com/alecsenechal-droid/claude-code-island
cd claude-code-island
.\tests\run.ps1        # ASCII check, parse, build, selftest, previews, install round trip
```

You need Windows 10/11 and nothing else (Windows PowerShell 5.1 and the .NET Framework C# compiler are built in). The tests use a private pipe and a temporary config folder, so they do not disturb an island you already run.

## Ground rules

* **C# 5 only** (csc.exe from .NET Framework 4): no `$""`, no `?.`, no `out var`, no expression-bodied members.
* **ASCII-only sources.** In C# use `\uXXXX` escapes for non-ASCII characters (`tests/run.ps1` checks this).
* **A hook must never break or slow Claude Code.** `cci.exe hook` catches everything and exits 0; only `PermissionRequest` is synchronous.
* **Do not suppress or alter Claude Code's behavior** beyond what the documented hook contract allows.
* **Design:** follow Microsoft's Windows 11 / Fluent guidance (motion curves and durations, 8 px / 4 px corner radii, status colors with a distinct glyph per status, light/dark/high-contrast, reduced motion). Include an updated preview when you change how a card looks: `.\bin\cci.exe dump --out docs` (and `--lang fr`).
* **Add a check** to `src/Selftest.cs` for behavior you add or fix.
* Keep user-facing strings in `src/Strings.cs` in both English and French.

## Pull requests

1. Open an issue first for anything bigger than a small fix, so we agree on the direction.
2. Keep each PR focused; describe what you tested (the template has a checklist).
3. CI must be green. Maintainers squash-merge.

## Reporting bugs

Use the bug report form and paste the output of `~\.claude-code-island\cci.exe doctor`. Security issues: see [SECURITY.md](SECURITY.md), not a public issue.
