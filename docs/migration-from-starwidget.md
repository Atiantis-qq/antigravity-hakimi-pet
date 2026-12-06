# 从旧版 StarWidget 迁移与手工清理指南

本插件**不会**自动修改或删除你电脑上的旧软件或 Antigravity 系统文件。如你之前安装过独立 Electron 版 `StarWidget` 或主题补丁，请按以下步骤手工清理：

## 1. 保留你本地的角色包素材（可选）

如果你之前有自用角色包（例如 `%LOCALAPPDATA%\Programs\AntigravityStarSuite\Widget\resources\app\Antigravity-Cat-Widget\assets\character-packs\gemini-star-v1`）：

1. 在清理旧软件前，将该文件夹复制到新插件的角色目录：
   `%USERPROFILE%\.gemini\antigravity\plugin_data\antigravity-hakimi-pet\characters\gemini-star-v1\`
2. 在新桌宠右键菜单点击「刷新」即可无缝切换。

## 2. 停止并卸载旧版 StarWidget

1. 打开任务管理器，结束所有残留的 `StarWidget.exe` 与 `ForegroundHost.exe` 进程。
2. 如之前配置过开关脚本或开机自启项，手动移除对应快捷方式 / 启动项。
3. 检查桌面、开始菜单、任务栏里的 Antigravity 快捷方式（`.lnk`）右键属性 → 目标，若末尾被旧版加入了 `--remote-debugging-port=0`，请手动删除该参数恢复干净启动。
4. 通过系统「应用和功能」卸载旧版 `AntigravityStarSuite`（或删除其安装目录）。

## 3. 关于曾打过补丁的 `app.asar`（如有）

本插件**完全不涉及** Antigravity 主题皮肤。如果你此前手动打过 `app.asar` 皮肤补丁且存在备份文件 `app.asar.hakimi-bak`：
- 完全关闭 Antigravity 后，将 `app.asar.hakimi-bak` 改回 `app.asar` 即可恢复原版签名包（或在 Antigravity 下次自动更新时会自动覆盖还原）。
