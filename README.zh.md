> **Unofficial community plugin for Antigravity, not affiliated with Google.（非官方社区插件，与 Google 无关）**

# 反重力哈基米桌宠插件（`antigravity-hakimi-pet`）

[English](./README.md)

专为 **Google Antigravity（Windows 桌面端）** 打造的纯原生 **C# WPF（.NET 8）** 透明桌宠插件。基于反重力官方 **Sidecar** 托管运行，彻底解决独立桌宠的三大痛点：

## 效果截图

<p align="center">
  <img src="docs/images/settings-panel.png" width="420" alt="设置面板">
  <img src="docs/images/bubble-stats.png" width="300" alt="Token / 步骤 / 近 5h 统计气泡">
</p>

<p align="center">
  <img src="docs/images/happy-expression.png" width="260" alt="开心微表情">
  <em>点击桌宠即可在星空云朵气泡里看到今日 Token / 步骤 / 近 5 小时用量，角色支持多套微表情差分与完整设置面板。</em>
</p>

## 核心特性（`v1.0.1`）

- **随开随走、零外部脚本**：打开反重力 1 秒内自动现身；关闭反重力或在插件页禁用后 1 秒内彻底退出，零残留进程；单实例互斥锁杜绝多开泄漏。
- **最小化 / 失焦立刻隐藏**：同进程 Win32 `SetWinEventHook` + `DWMWA_CLOAKED` 实时监听，最小化、切浏览器、切虚拟桌面瞬间隐藏不留桌面（右键设置也支持切换「仅最小化隐藏」或「常驻」）。
- **三窗独立、全交互零跳动**：
  - 挂件本体（`PetWindow`）、星夜暗玻柔云气泡（`BubbleWindow`，固定 `140%` / `24px`）、星夜暗玻设置面板（`SettingsWindow`，`360px` / `18px`）各自独立窗口，**开关气泡、右键设置、开始拖拽、缩放人物全程 0 像素跳动**；
  - 1:1 物理光标锁点自由拖拽、左下角从左往右 / 右下角从右往左锚边缩放、自动朝向内侧、边缘 16px 磁吸、跨屏 DPI（`WM_DPICHANGED`）、穿透锁定（按住 `Alt` 临时拖动），且全程不抢输入框焦点。
- **真实本地 Token 统计与近 5 小时滚动窗口**：
  - **左键点第 1 下**直接看「今日」总计，**再点**切换随机台词；气泡顶部固定 4 页签 **`台词 | 步骤 | 今日 | 近5h`**；
  - 只读增量解析本地 `transcript.jsonl`，精确统计单步输入/输出/缓存 Token、今日总计与自动更新的「近 5 小时真实用量」+ 可调 5h 提醒线（`1M–20M`），完成步骤可自动弹用量卡片。
- **多微表情联动 + 内置「自定义角色导入工坊」**：
  - 向下兼容 `manifest.json`（v1）并支持任意扩展微表情（待机 `idle` / 眨眼 `blink` / 得意 `wink` / 大笑 `laugh` / 眯眼摸头 `squint` / 委屈报错 `crying` / 3 分钟久置打盹 `sleepy`），内置洗牌抽卡台词池 + 每句台词独立绑定微表情；
  - **零代码可视化导入**：右键设置 → 点击「导入」，即可挑 1–7 张本地 PNG/JPG（支持**纯白底一键自动抠透明**）或直接导入 `.zip` 角色包；仓库本体仅含 100% 原创 CC0 矢量占位猫（导入自己的角色后自动隐藏占位项）。
- **8 套合规内置音效（4 套原创合成 CC0 + 4 套 MIT/CC0 第三方）+ 本机自定义 MP3/WAV 热加载**：
  - 内置 4 套原创合成 CC0 音效（`冰冰冰·魔性叮 / 电子木鱼·功德+1 / 星灵魔法·经验叮 / Q弹捏脸·啵叽`）+ 4 套 MIT/CC0 第三方开源音效（Codex Maid Widget / Kenney），覆盖 按下/松开/完成/摸头/报错 5 种动作，支持设置面板内一键「试听」；点击「目录」拖入任意本机 `.mp3` / `.wav` 即可热加载使用。
- **零注入、零系统改动**：绝不改 `.lnk` 快捷方式、不开 `--remote-debugging-port`、不做 CDP/DLL 注入、不修改 `app.asar`。

## 安装方法（Windows 10/11）

1. 先对照下表，从 GitHub Releases 下载对应版本的压缩包：

   | 你的电脑 | 下载哪个 |
   | --- | --- |
   | 没装过 .NET，也不想装 | **独立单文件版**（约 70 MB），不依赖任何运行环境 |
   | 已经装过 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) 或 SDK | **轻量版**（约 1.5 MB），体积最小 |

   拿不准就选「独立单文件版」——任何 Windows 10/11 解压即用，不需要额外设置。

2. **解压前请务必核对 `SHA256SUMS.txt`**（PowerShell 运行 `Get-FileHash <压缩包> -Algorithm SHA256` 比对）。
3. 解压到反重力插件目录：
   ```text
   %USERPROFILE%\.gemini\config\plugins\antigravity-hakimi-pet\
   ```
4. 反重力会自动热加载并拉起桌宠；在反重力「Customizations → Plugins」里可随时一键开关。

> [!IMPORTANT]
> **Windows SmartScreen 提醒**：开源社区发布的未签名 `.exe` 首次运行会触发系统“未知发布者”提示。**请务必先核对 Release 中的 `SHA256SUMS.txt` 再运行**，不要盲目点跳过；也可以直接拉源码自行编译（`dotnet build src/HakimiPet.sln -c Release`）。

## 版权与素材分离声明

- 本仓库仅包含 MIT 许可的自研 C# 源码、原创 CC0 矢量占位猫与图标、4 套原创合成 CC0 音效及 4 套保留完整署名的 MIT/CC0 第三方开源音效（详见 [ASSETS.md](./ASSETS.md) 与 [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md)）。
- **本仓库不包含任何第三方受版权限制的角色立绘或未授权音频**；自定义角色与自定义音频均由用户通过导入工坊保存在本机数据目录。
- 本项目的状态机与角色包 `manifest.json`（v1）结构设计参考自 `Antigravity-Cat-Widget`（MIT, © Monokumakuki），全部代码为原生 C# WPF 从零重写，未包含其源代码。

## 权限透明、隐私与 SmartScreen 说明

- **本插件会执行什么**：
  - 由反重力 Sidecar 托管运行本机 `bin\HakimiPet.exe`；
  - 调用 Windows 公开只读窗口查询 API（`SetWinEventHook` `WINEVENT_OUTOFCONTEXT`、`GetClientRect`、`IsIconic`、`DwmGetWindowAttribute`），仅用于定位反重力主窗口矩形与最小化/前台状态，**绝不记录按键、不读取其他软件窗口标题**；
  - 订阅 4 个低频回合级 `hooks.json` 事件（`SessionStart / PreInvocation / PostInvocation / Stop`），通过仅限当前用户的本地命名管道通知桌宠，不阻塞工具调用。
- **隐私承诺**：仅本地只读解析 `transcript.jsonl` 做本机轮次统计，**零联网、零遥测、绝不上传任何会话内容、绝不触碰账号凭据**。
- **Windows SmartScreen 提示**：开源社区发布的未签名 `.exe` 首次运行可能触发系统“未知发布者”提示，属预期现象。建议核对 Release 中的 `SHA256SUMS.txt`，也可自行源码编译（`dotnet build`）或用 `signtool` 自签。

## 更多文档

- [自定义角色包导入指南](./docs/custom-character-pack.md)
- [从旧版 StarWidget 迁移与手工清理指南](./docs/migration-from-starwidget.md)
- [素材版权说明（ASSETS.md）](./ASSETS.md) · [第三方开源署名（THIRD_PARTY_NOTICES.md）](./THIRD_PARTY_NOTICES.md)
