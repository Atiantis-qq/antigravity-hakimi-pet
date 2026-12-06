using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Hakimi.Core;
using Microsoft.Win32;

namespace Hakimi.App;

/// <summary>
/// Built-in visual custom character pack creator & ZIP importer ("自定义角色工坊").
/// Lets any user turn 1–7 local PNG/JPG images (with optional 1-click white-background matting)
/// or a shared .zip character pack into a ready-to-use pack in plugin_data\characters\ with zero JSON editing!
/// </summary>
internal sealed class CharacterImportWindow : Window
{
    private readonly string _charactersRoot;
    private readonly RollingLogger _logger;
    private readonly Action<string> _onPackImported;

    private readonly TextBox _nameBox;
    private readonly CheckBox _chkAutoMatte;
    private readonly CheckBox _chkMirror;
    private readonly TextBlock _statusText;
    private readonly Dictionary<string, (TextBlock PathLabel, string? FilePath)> _slots = new();

    private static readonly (string Key, string Label, bool Required)[] ExprSlots =
    [
        ("idle",   "默认待机（必填）", true),
        ("blink",  "闭眼眨眼（可选）", false),
        ("wink",   "眨眼得意（可选）", false),
        ("laugh",  "开心大笑（可选）", false),
        ("squint", "眯眼摸头（可选）", false),
        ("crying", "委屈报错（可选）", false),
        ("sleepy", "打盹睡觉（可选）", false),
    ];

    public CharacterImportWindow(string dataDir, RollingLogger logger, Action<string> onPackImported)
    {
        _charactersRoot = Path.Combine(dataDir, "characters");
        Directory.CreateDirectory(_charactersRoot);
        _logger = logger;
        _onPackImported = onPackImported;

        Title = "自定义角色导入工坊";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI, sans-serif");

        var bgBrush = new LinearGradientBrush(
            Color.FromArgb(0xF6, 0x20, 0x1C, 0x3A),
            Color.FromArgb(0xF6, 0x2E, 0x22, 0x4A),
            new Point(0, 0), new Point(1, 1));
        var borderBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x78, 0x83, 0xF5), 0.0));
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x88, 0x6E, 0xE4), 0.52));
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xEC, 0x8C, 0xE5), 1.0));

        var fgPrimary = new SolidColorBrush(Color.FromRgb(0xF3, 0xF1, 0xFF));
        var fgMuted = new SolidColorBrush(Color.FromRgb(0xB6, 0xB0, 0xDC));
        var fgGold = new SolidColorBrush(Color.FromRgb(0xEF, 0xB8, 0x3F));

        var stack = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };

        // Header (draggable)
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeAll };
        header.MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
        var closeBtn = MakeBtn("×", () => Close(), minW: 28);
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock { Text = "✦ ", Foreground = fgGold, FontSize = 17, FontWeight = FontWeights.Bold });
        titleRow.Children.Add(new TextBlock { Text = "自定义角色导入工坊", Foreground = fgPrimary, FontSize = 17, FontWeight = FontWeights.Bold });
        header.Children.Add(titleRow);
        stack.Children.Add(header);

        // Quick ZIP import button
        var zipBtn = MakeBtn("📦 直接导入 .zip 角色包（支持他人分享包）", ImportZipPack);
        zipBtn.Margin = new Thickness(0, 0, 0, 10);
        zipBtn.Padding = new Thickness(10, 6, 10, 6);
        stack.Children.Add(zipBtn);

        stack.Children.Add(new TextBlock
        {
            Text = "或手动挑选本地 PNG / JPG 图片制作新角色：",
            Foreground = fgMuted,
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 6)
        });

        // Character name row
        var nameRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var nameLbl = new TextBlock { Text = "角色名称", Foreground = fgPrimary, FontSize = 14, Width = 78, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(nameLbl, Dock.Left);
        _nameBox = new TextBox
        {
            Text = "我的专属角色",
            FontSize = 14,
            Foreground = fgPrimary,
            CaretBrush = fgPrimary,
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x26, 0x4E)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0x88, 0x6E, 0xE4)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 4, 8, 4)
        };
        nameRow.Children.Add(nameLbl);
        nameRow.Children.Add(_nameBox);
        stack.Children.Add(nameRow);

        // Image slots
        foreach (var (key, label, req) in ExprSlots)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var lbl = new TextBlock
            {
                Text = label,
                Foreground = req ? fgGold : fgPrimary,
                FontSize = 13.5,
                Width = 128,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(lbl, Dock.Left);

            string slotKey = key;
            var pickBtn = MakeBtn("选图", () => PickSlotImage(slotKey), minW: 54);
            DockPanel.SetDock(pickBtn, Dock.Right);

            var pathLbl = new TextBlock
            {
                Text = "未选择",
                Foreground = fgMuted,
                FontSize = 12.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 8, 0)
            };

            row.Children.Add(lbl);
            row.Children.Add(pickBtn);
            row.Children.Add(pathLbl);
            stack.Children.Add(row);
            _slots[key] = (pathLbl, null);
        }

        // Options
        var optRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 6) };
        _chkAutoMatte = new CheckBox
        {
            Content = "纯白底自动抠透明",
            IsChecked = true,
            Foreground = fgPrimary,
            FontSize = 13.5,
            Margin = new Thickness(0, 0, 16, 0)
        };
        _chkMirror = new CheckBox
        {
            Content = "原图朝左（自动镜像贴角）",
            IsChecked = true,
            Foreground = fgPrimary,
            FontSize = 13.5
        };
        optRow.Children.Add(_chkAutoMatte);
        optRow.Children.Add(_chkMirror);
        stack.Children.Add(optRow);

        _statusText = new TextBlock
        {
            Text = "提示：至少选 1 张默认待机图即可使用，其余表情可随时补充。",
            Foreground = fgMuted,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 10)
        };
        stack.Children.Add(_statusText);

        // Save button
        var saveBtn = MakeBtn("✦ 保存并立即启用该角色", SaveCustomPack);
        saveBtn.Padding = new Thickness(12, 7, 12, 7);
        saveBtn.FontWeight = FontWeights.Bold;
        stack.Children.Add(saveBtn);

        var card = new Border
        {
            Margin = new Thickness(14),
            Background = bgBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1.8),
            CornerRadius = new CornerRadius(14),
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(0x78, 0x83, 0xF5),
                Opacity = 0.38,
                BlurRadius = 18,
                ShadowDepth = 3
            },
            Child = stack
        };

        Content = card;
    }

    private void PickSlotImage(string slotKey)
    {
        var dlg = new OpenFileDialog
        {
            Title = $"选择图片 ({slotKey})",
            Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp"
        };
        if (dlg.ShowDialog(this) == true)
        {
            var entry = _slots[slotKey];
            entry.PathLabel.Text = Path.GetFileName(dlg.FileName);
            entry.PathLabel.Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0xE8, 0xB8));
            _slots[slotKey] = (entry.PathLabel, dlg.FileName);
        }
    }

    private void SaveCustomPack()
    {
        if (string.IsNullOrWhiteSpace(_slots["idle"].FilePath))
        {
            _statusText.Text = "请先选择「默认待机（必填）」图片哦！";
            _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0xF6, 0xC4, 0x62));
            return;
        }

        try
        {
            string displayName = string.IsNullOrWhiteSpace(_nameBox.Text) ? "自定义角色" : _nameBox.Text.Trim();
            string slug = BuildSafeSlug(displayName);
            string packDir = Path.Combine(_charactersRoot, slug);
            string framesDir = Path.Combine(packDir, "frames");
            Directory.CreateDirectory(framesDir);

            bool autoMatte = _chkAutoMatte.IsChecked == true;
            var manifestFrames = new Dictionary<string, object>();

            foreach (var (key, _, _) in ExprSlots)
            {
                string? srcPath = _slots[key].FilePath;
                if (string.IsNullOrWhiteSpace(srcPath) || !File.Exists(srcPath)) continue;

                string outPng = Path.Combine(framesDir, $"{key}.png");
                ConvertAndSaveFrame(srcPath, outPng, autoMatte);

                if (key == "blink")
                    manifestFrames[key] = new { src = $"frames/{key}.png", enabledByDefault = true };
                else
                    manifestFrames[key] = new { src = $"frames/{key}.png" };
            }

            if (!manifestFrames.ContainsKey("proud"))
            {
                if (manifestFrames.ContainsKey("wink")) manifestFrames["proud"] = new { src = "frames/wink.png" };
                else if (manifestFrames.ContainsKey("laugh")) manifestFrames["proud"] = new { src = "frames/laugh.png" };
            }

            var manifest = new
            {
                schemaVersion = 1,
                id = slug,
                name = displayName,
                render = new { mirrorArtwork = _chkMirror.IsChecked == true, defaultWidthCssPx = 220 },
                frames = manifestFrames,
                dialogue = "dialogue.json"
            };
            File.WriteAllText(
                Path.Combine(packDir, "manifest.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }),
                Encoding.UTF8);

            WriteStarterDialogue(Path.Combine(packDir, "dialogue.json"));
            _logger.Info("PackImport", $"Created custom character pack '{slug}' ({displayName}) with {manifestFrames.Count} frames.");
            _onPackImported(slug);
            Close();
        }
        catch (Exception ex)
        {
            _logger.Warn("PackImport", $"Failed creating custom pack: {ex.Message}");
            _statusText.Text = $"导入失败：{ex.Message}";
            _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0x92, 0xC4));
        }
    }

    private void ImportZipPack()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择角色包 ZIP 文件",
            Filter = "ZIP 角色包 (*.zip)|*.zip"
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            string stem = Path.GetFileNameWithoutExtension(dlg.FileName);
            string slug = BuildSafeSlug(stem);
            string targetDir = Path.Combine(_charactersRoot, slug);
            Directory.CreateDirectory(targetDir);

            string normalizedRoot = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            long totalBytes = 0;
            const long maxTotalBytes = 50L * 1024 * 1024;
            var allowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp", ".json" };

            using var archive = ZipFile.OpenRead(dlg.FileName);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue; // directory entry
                string ext = Path.GetExtension(entry.Name);
                if (!allowedExts.Contains(ext)) continue;
                totalBytes += entry.Length;
                if (totalBytes > maxTotalBytes) throw new InvalidOperationException("ZIP 角色包超过 50 MB 安全限制。");

                string dest = Path.GetFullPath(Path.Combine(normalizedRoot, entry.FullName));
                if (!dest.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)) continue; // zip-slip guard
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: true);
            }

            // Locate manifest.json (either at root or one subfolder deep)
            string? manifestPath = Directory.EnumerateFiles(targetDir, "manifest.json", SearchOption.AllDirectories).FirstOrDefault();
            if (manifestPath != null)
            {
                string actualPackDir = Path.GetDirectoryName(manifestPath)!;
                var loaded = CharacterPackLoader.TryLoadPack(actualPackDir, _logger);
                if (loaded != null)
                {
                    if (!string.Equals(actualPackDir, targetDir, StringComparison.OrdinalIgnoreCase))
                    {
                        // Flatten nested folder into characters/<loaded.Id>
                        string finalDir = Path.Combine(_charactersRoot, BuildSafeSlug(loaded.Id));
                        if (!Directory.Exists(finalDir)) Directory.Move(actualPackDir, finalDir);
                        try { Directory.Delete(targetDir, recursive: true); } catch { }
                        _onPackImported(loaded.Id);
                        Close();
                        return;
                    }
                    _onPackImported(loaded.Id);
                    Close();
                    return;
                }
            }

            // Fallback: ZIP had raw PNG/JPG images without manifest.json -> auto-build manifest from first image!
            string? firstImg = Directory.EnumerateFiles(targetDir, "*.*", SearchOption.AllDirectories)
                .FirstOrDefault(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));
            if (firstImg == null)
                throw new InvalidOperationException("ZIP 中未找到 manifest.json 或可用的 PNG/JPG 图片。");

            string framesDir = Path.Combine(targetDir, "frames");
            Directory.CreateDirectory(framesDir);
            ConvertAndSaveFrame(firstImg, Path.Combine(framesDir, "idle.png"), autoMatteWhite: _chkAutoMatte.IsChecked == true);
            var autoManifest = new
            {
                schemaVersion = 1,
                id = slug,
                name = stem,
                render = new { mirrorArtwork = true, defaultWidthCssPx = 220 },
                frames = new { idle = new { src = "frames/idle.png" } },
                dialogue = "dialogue.json"
            };
            File.WriteAllText(Path.Combine(targetDir, "manifest.json"), JsonSerializer.Serialize(autoManifest, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
            WriteStarterDialogue(Path.Combine(targetDir, "dialogue.json"));
            _onPackImported(slug);
            Close();
        }
        catch (Exception ex)
        {
            _logger.Warn("PackImport", $"ZIP import failed: {ex.Message}");
            _statusText.Text = $"ZIP 导入失败：{ex.Message}";
            _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0x92, 0xC4));
        }
    }

    private static void ConvertAndSaveFrame(string srcPath, string dstPngPath, bool autoMatteWhite)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri(srcPath, UriKind.Absolute);
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();

        var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        conv.Freeze();
        int w = conv.PixelWidth, h = conv.PixelHeight;
        byte[] bgra = new byte[w * h * 4];
        conv.CopyPixels(bgra, w * 4, 0);

        // Only auto-matte if requested AND image has opaque corners (not already transparent PNG!)
        bool alreadyTransparent = bgra[3] < 200 || bgra[((h - 1) * w) * 4 + 3] < 200;
        if (autoMatteWhite && !alreadyTransparent)
        {
            MatteWhiteBackground(bgra, w, h);
        }

        var wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, w, h), bgra, w * 4, 0);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(wb));
        using var fs = File.Create(dstPngPath);
        enc.Save(fs);
    }

    private static void MatteWhiteBackground(byte[] bgra, int w, int h)
    {
        byte[] alpha = new byte[w * h];
        Array.Fill(alpha, (byte)255);
        var q = new Queue<int>();

        bool IsWhite(int p, int minCh, int maxDiff)
        {
            int i = p * 4;
            byte mn = Math.Min(bgra[i], Math.Min(bgra[i + 1], bgra[i + 2]));
            byte mx = Math.Max(bgra[i], Math.Max(bgra[i + 1], bgra[i + 2]));
            return mn >= minCh && (mx - mn) <= maxDiff;
        }
        void Seed(int x, int y)
        {
            int p = y * w + x;
            if (alpha[p] != 0 && IsWhite(p, 232, 16)) { alpha[p] = 0; q.Enqueue(p); }
        }
        for (int x = 0; x < w; x++) { Seed(x, 0); Seed(x, h - 1); }
        for (int y = 0; y < h; y++) { Seed(0, y); Seed(w - 1, y); }
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            int y = cur / w, x = cur % w;
            if (x > 0) Seed(x - 1, y);
            if (x + 1 < w) Seed(x + 1, y);
            if (y > 0) Seed(x, y - 1);
            if (y + 1 < h) Seed(x, y + 1);
        }

        // Peel 4 rings of white fringe adjacent to transparent
        var next = new List<int>();
        for (int it = 0; it < 4; it++)
        {
            next.Clear();
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int p = y * w + x;
                    if (alpha[p] == 0) continue;
                    if (alpha[p - 1] == 0 || alpha[p + 1] == 0 || alpha[p - w] == 0 || alpha[p + w] == 0)
                    {
                        if (IsWhite(p, 222, 24)) next.Add(p);
                    }
                }
            if (next.Count == 0) break;
            foreach (int p in next) alpha[p] = 0;
        }

        for (int p = 0; p < w * h; p++) bgra[p * 4 + 3] = alpha[p];
    }

    private static string BuildSafeSlug(string raw)
    {
        string ascii = Regex.Replace(raw.ToLowerInvariant(), @"[^a-z0-9\-_]+", "-").Trim('-');
        if (ascii.Length < 2) ascii = $"custom-{DateTime.Now:yyyyMMdd-HHmmss}";
        return ascii.Length > 36 ? ascii[..36] : ascii;
    }

    private static void WriteStarterDialogue(string path)
    {
        const string json = """
{
  "policy": { "defaultTtlMs": 5000, "ambientCooldownMs": 65000, "warningCooldownMs": 180000 },
  "lines": {
    "idle": [
      { "text": "今天也在认真陪你写代码～", "expr": "wink" },
      { "text": "记得喝水，别太累啦！", "expr": "laugh" },
      { "text": "有需要随时戳我哦～", "expr": "idle" }
    ],
    "success": [
      { "text": "搞定啦！太棒了！", "expr": "laugh" }
    ],
    "petting": [
      { "text": "嘿嘿，摸头好舒服～", "expr": "squint" }
    ],
    "error": [
      { "text": "呜…报错了，一起看看日志吧。", "expr": "crying" }
    ],
    "sleepy": [
      { "text": "Zzz…有点困啦…", "expr": "sleepy" }
    ]
  }
}
""";
        File.WriteAllText(path, json, Encoding.UTF8);
    }

    private static Button MakeBtn(string text, Action onClick, double minW = 0)
    {
        var btn = new Button
        {
            Content = text,
            MinWidth = minW,
            Padding = new Thickness(8, 4, 8, 4),
            Foreground = new SolidColorBrush(Color.FromRgb(0xF3, 0xF1, 0xFF)),
            Background = new SolidColorBrush(Color.FromArgb(0x48, 0x78, 0x83, 0xF5)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0x88, 0x6E, 0xE4)),
            BorderThickness = new Thickness(1),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }
}
