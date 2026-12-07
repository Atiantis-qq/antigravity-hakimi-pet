> **Unofficial community plugin for Antigravity, not affiliated with Google.**

# Antigravity Hakimi Pet (`antigravity-hakimi-pet`)

[中文说明](./README.zh.md)

A lightweight, native Windows **C# WPF (.NET 8)** desktop pet plugin for **Google Antigravity**. Runs as an official Antigravity **Sidecar**—starts automatically with Antigravity, exits cleanly with zero orphan processes when Antigravity closes or the plugin is disabled, hides immediately on minimize/blur, and drags freely anywhere inside the Antigravity window.

## Screenshots

<p align="center">
  <img src="docs/images/settings-panel.png" width="420" alt="Settings panel">
  <img src="docs/images/bubble-stats.png" width="300" alt="Token, step and 5-hour usage bubble">
</p>

<p align="center">
  <img src="docs/images/happy-expression.png" width="260" alt="Happy micro-expression">
  <em>The pet shows exact local token / step / rolling 5-hour stats in a starry cloud bubble, with per-expression artwork and a full settings card.</em>
</p>

## Highlights (`v1.0.1`)

- **Official Sidecar Lifecycle**: Supervised by Antigravity `language_server` (`restart_policy: always`, `has_web_ui: false`) + `OpenProcess(SYNCHRONIZE)` parent handle watchdog + per-user Named Mutex single-instance lock. Zero external start/stop scripts.
- **Zero Injection & Zero System Tampering**: Does **not** modify `.lnk` shortcuts, does **not** enable `--remote-debugging-port`, does **not** inject CDP/DLLs, and does **not** patch `app.asar`.
- **Zero-Jump Independent Windows & Silky 1:1 Dragging**:
  - Cat stage (`PetWindow`), StarryDark FluffyCloud bubble (`BubbleWindow`, 140% / 24px), and StarryDark settings card (`SettingsWindow`, 360px / 18px) each run in independent lightweight HWNDs—**0.00px cat jump** when opening/closing bubbles, right-clicking settings, or scaling!
  - Anchored edge scaling (expands L→R on the left half, R→L on the right half, B→T), auto-inward facing, 16px edge snap, per-monitor DPI (`WM_DPICHANGED`), click-through lock (`Alt` to drag), and never steals editor focus.
- **Exact Local Token, Step & Rolling 5-Hour Stats**:
  - Left-click once to check **Today's total** (`今日`), then click again for shuffled **Dialogue** (`台词`), with 4 pinned tabs (`台词 | 步骤 | 今日 | 近5h`).
  - Read-only tailing of local `transcript.jsonl` (`PLANNER_RESPONSE`) for exact `input_tokens`, `cache_read_tokens`, `output_tokens`, step-completion popups, and a live **rolling 5-hour token window** with configurable alert threshold (`1M–20M`)—zero CDP or private API scraping.
- **Rich Multi-Expression Packs & Built-In Character Importer**:
  - Supports arbitrary named micro-expressions (`idle`, `blink`, `wink`, `laugh`, `squint`, `crying`, `sleepy`), automatic 3-minute idle nap (`Zzz`), and expression-bound dialogue with a non-repeating Fisher-Yates shuffle bag.
  - Built-in **Character Import Workshop** (`右键 → 导入`): import 1–7 local PNG/JPG images (with 1-click automatic white-background matting) or shared `.zip` packs with strict zip-slip/path-traversal protection—zero manual JSON editing!
  - Ships ONLY with an original CC0/MIT vector placeholder cat (automatically hidden once you import your own character pack).
- **8 Built-In Sound Packs (4 Original Synthesized CC0 + 4 MIT/CC0 Third-Party) + Custom MP3/WAV Hot-Loading**:
  - Includes 4 original procedurally synthesized CC0 sound sets (`bingbing`, `muyu`, `starry`, `boing`) + 4 MIT/CC0 third-party sets (Codex Maid Widget / Kenney) across 5 actions (`press / release / success / petting / error`), 1-click in-panel **Audition**, and local custom `.mp3`/`.wav` drop-in support in `plugin_data\audio\`.

## Installation (Windows 10/11)

1. Pick the right build for your machine, then download its ZIP from the latest GitHub Release:

   | Your machine | Download |
   | --- | --- |
   | No .NET installed, and you don't want to install it | `self-contained` (~70 MB) — zero dependencies |
   | Already has [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) or SDK | `framework-dependent` (~1.5 MB) — smallest download |

   Not sure? Choose `self-contained`: it runs on any Windows 10/11 with no extra setup.

2. **Verify `SHA256SUMS.txt` before extracting** (`Get-FileHash <zip> -Algorithm SHA256` in PowerShell).
3. Extract into:
   ```text
   %USERPROFILE%\.gemini\config\plugins\antigravity-hakimi-pet\
   ```
4. Antigravity automatically discovers and launches the plugin. Toggle it anytime in **Customizations → Plugins**.

> [!IMPORTANT]
> **Windows SmartScreen Notice**: Community GitHub Releases are currently unsigned, so Windows SmartScreen may display an "Unknown publisher" warning on first run. **Always verify the ZIP hash against `SHA256SUMS.txt` first**, or build directly from source (`dotnet build src/HakimiPet.sln -c Release`).

## Transparency, Privacy & SmartScreen

- **What this plugin runs**:
  - One native Windows executable (`bin\HakimiPet.exe`) managed by Antigravity's Sidecar supervisor.
  - Read-only public Win32 window queries (`SetWinEventHook` `WINEVENT_OUTOFCONTEXT`, `GetClientRect`, `IsIconic`, `DwmGetWindowAttribute`) solely to track Antigravity's window rectangle and visibility. It never logs keystrokes or reads other apps' titles.
  - 4 official Antigravity lifecycle hooks (`SessionStart`, `PreInvocation`, `PostInvocation`, `Stop`) forwarding turn metadata over a local `CurrentUserOnly` Named Pipe.
- **Privacy**: Reads local `transcript.jsonl` read-only for local stats. **Zero network requests, zero telemetry, zero uploads, zero access to account credentials.**
- **Windows SmartScreen**: Because community releases are unsigned, Windows SmartScreen may show an "Unknown publisher" warning on first run. Verify against `SHA256SUMS.txt`, build from source (`dotnet build`), or self-sign with `signtool`.

## More Docs

- Importing custom character packs: [docs/custom-character-pack.md](./docs/custom-character-pack.md)
- Migrating from legacy `StarWidget`: [docs/migration-from-starwidget.md](./docs/migration-from-starwidget.md)
- Asset provenance & third-party licenses: [ASSETS.md](./ASSETS.md) · [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md)

## License

MIT License — see [LICENSE](./LICENSE).
