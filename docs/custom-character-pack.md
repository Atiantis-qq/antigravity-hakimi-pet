# 自定义角色包指南 / Custom Character Pack Guide

`antigravity-hakimi-pet` 严格遵循**代码与素材分离**原则：开源仓库不包含第三方角色立绘，但内置了**可视化「自定义角色导入工坊」**，任何人都能零代码导入自己的角色！

## 方式一：图形化一键导入（最推荐）

1. 在反重力中**右键点击桌宠**打开设置面板；
2. 点击「角色包」右侧的 **`导入`** 按钮，打开 **自定义角色导入工坊**：
   - **直接导入 `.zip` 角色包**：点击顶部「直接导入 `.zip` 角色包」，支持带 `manifest.json` 的他人分享包（内置 zip-slip 路径穿越防护与大小校验）；
   - **本地图片现做角色**：填写角色名称，至少选 1 张「默认待机（必填）」图片（PNG / JPG / WebP），其余微表情（眨眼 `blink`、微笑 `wink`、大笑 `laugh`、眯眼 `squint`、委屈 `crying`、打盹 `sleepy`）按需选填；
   - 勾选 **「纯白底自动抠透明」** 时，白底图片会自动抠成透明 PNG，点 **「保存并立即启用」** 即刻生效！
3. 一旦你导入了至少 1 个自定义角色，下拉框里会自动隐藏内置占位小猫，界面更清爽。

## 方式二：手动放置标准 `manifest.json` 角色包

将角色包目录放入：
```text
%USERPROFILE%\.gemini\antigravity\plugin_data\antigravity-hakimi-pet\characters\<pack-id>\
```

### `manifest.json` 示例（支持任意扩展微表情 + 台词绑定）
```json
{
  "schemaVersion": 1,
  "id": "my-custom-pet",
  "name": "我的专属桌宠",
  "render": {
    "mirrorArtwork": true,
    "defaultWidthCssPx": 220
  },
  "frames": {
    "idle":   { "src": "frames/idle.png" },
    "blink":  { "src": "frames/blink.png", "enabledByDefault": true },
    "wink":   { "src": "frames/wink.png" },
    "laugh":  { "src": "frames/laugh.png" },
    "squint": { "src": "frames/squint.png" },
    "crying": { "src": "frames/crying.png" },
    "sleepy": { "src": "frames/sleepy.png" }
  },
  "dialogue": "dialogue.json"
}
```

### `dialogue.json` 支持每条台词绑定专属表情
```json
{
  "lines": {
    "idle": [
      { "text": "今天也在认真写代码～", "expr": "wink" },
      { "text": "呼噜…有点困了喵…", "expr": "sleepy" }
    ],
    "success": [
      { "text": "搞定啦！快夸我！", "expr": "laugh" }
    ],
    "petting": [
      { "text": "嘿嘿，摸头好舒服～", "expr": "squint" }
    ],
    "error": [
      { "text": "呜…报错了，一起查日志吧！", "expr": "crying" }
    ]
  }
}
```

> 安全说明：角色包内所有路径都会经过严格的根目录越界校验（禁止 `..` 路径穿越与绝对路径），单文件上限 `10 MB`，确保使用他人分享包时安全无风险。
