# Asset Licensing & Provenance (`ASSETS.md`)

This repository strictly follows a **Code & Assets Separation** model so it can be distributed safely and legally on GitHub:

## Included in this Repository (Safe to Redistribute)

1. **Built-in Placeholder Cat (`PlaceholderCatVisual.cs`)**
   - 100% original hand-coded WPF vector artwork authored specifically for this project.
   - Licensed under **CC0 1.0 / MIT**.
2. **Brand Icon (`plugin/assets/logo.png`) & README screenshots (`docs/images/*`)**
   - The author's own AI-assisted original character (the "Hakimi" mascot), used here purely as the project's brand icon and demonstration screenshots.
   - **Not** licensed for reuse as a character pack and **not** covered by this repository's MIT license; do not redistribute it as artwork. The plugin itself ships no playable character art — users must import their own.
3. **Interaction Sound Effects (`plugin/assets/audio/*.wav`)**
   - `bingbing-*`, `muyu-*`, `starry-*`, `boing-*`: 100% original procedurally synthesized stereo 44.1 kHz WAV sound effects authored for this project (CC0 1.0 / MIT).
   - `bubble-pop-*`, `wood-tap-*`, `interaction-*`, `original-*`: MIT (Codex Maid Widget) & CC0 (Kenney). See [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md).
4. **Default Dialogue (`plugin/assets/dialogue/zh-CN.json`)**
   - Original community text without third-party trademarks.

## Intentionally Excluded (User-Supplied Only)

- **No restricted or third-party character illustrations** (including any Gemini-themed or derivative character packs whose authors have not granted an explicit MIT/CC0 redistribution license) are bundled in this repository or its Releases.
- Users who own or create their own character packs may place them locally in `%USERPROFILE%\.gemini\antigravity\plugin_data\antigravity-hakimi-pet\characters\` — see [docs/custom-character-pack.md](./docs/custom-character-pack.md).
