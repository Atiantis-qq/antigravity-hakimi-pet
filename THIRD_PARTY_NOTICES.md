# Third-Party Notices & Attributions

This project is licensed under the MIT License (see [LICENSE](./LICENSE)).
It acknowledges and retains notices for the following third-party works:

## 1. Interaction Audio (`plugin/assets/audio/*.wav`)

- **4 Original Procedurally Synthesized Packs (`bingbing-*`, `muyu-*`, `starry-*`, `boing-*`)**
  - Authored specifically for this project (CC0 1.0 / MIT).
- **4 Third-Party MIT/CC0 Packs (`bubble-pop-*`, `wood-tap-*`, `interaction-*`, `original-*`)**:
  - **Codex Maid Widget** — https://github.com/Feeesack/codex-maid-widget
    - License: **MIT License** (original synthesized chirp presets & audio processing recipes).
  - **Kenney Interface Sounds & Impact Sounds** — https://kenney.nl/assets/interface-sounds & https://kenney.nl/assets/impact-sounds
    - License: **CC0 1.0 Universal (Public Domain)**.
- Note: Unverified upstream audio files (such as legacy duck `.mp3` assets) are intentionally excluded from this repository.

## 2. Design & State-Machine References

- **Antigravity-Cat-Widget** (MIT License, © Monokumakuki)
  - 本项目的状态机与角色包 `manifest.json`（v1）结构设计参考自 `Antigravity-Cat-Widget`（MIT, © Monokumakuki），本项目全部代码为纯原生 C# WPF 从零重写，未包含其源代码，亦不包含其受限角色立绘或 `.lnk`/CDP 注入逻辑。
  - This project's state-machine timing, dialogue cooldown policies, and `manifest.json` v1 character-pack schema design reference `Antigravity-Cat-Widget` (MIT License, © Monokumakuki); all code is rewritten from scratch in native C# WPF and contains none of its source code or restricted artwork.
- **DeepSeek-Balance-Whale-Widget** (`MeteorNOX/DeepSeek-Balance-Whale-Widget`) — MIT License
  - Inspired the companion pet interaction model, bubble pagination, drag-and-snap behavior, and paired press/release feedback.
