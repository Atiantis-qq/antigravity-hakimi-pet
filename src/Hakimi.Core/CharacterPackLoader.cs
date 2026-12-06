using System.Text.Json;

namespace Hakimi.Core;

public sealed class CharacterPackInfo
{
    public string Id { get; init; } = "default-placeholder";
    public string Name { get; init; } = "默认占位小猫 (CC0)";
    public string RootDir { get; init; } = "";
    public bool IsBuiltInPlaceholder { get; init; }
    public bool MirrorArtwork { get; init; } = true;
    public int DefaultWidthPx { get; init; } = 220;
    public string? IdleFramePath { get; init; }
    public string? BlinkFramePath { get; init; }
    public bool BlinkEnabledByDefault { get; init; }
    public string? ProudFramePath { get; init; }
    public string? CryingFramePath { get; init; }
    public IReadOnlyDictionary<string, string> ExtraFrames { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string? DialoguePath { get; init; }
}

public static class CharacterPackLoader
{
    private const long MaxAssetBytes = 10L * 1024 * 1024; // 10 MB safety cap
    private static readonly HashSet<string> AllowedImageExts = new(StringComparer.OrdinalIgnoreCase) { ".png", ".webp", ".jpg", ".jpeg" };
    private static readonly HashSet<string> AllowedJsonExts = new(StringComparer.OrdinalIgnoreCase) { ".json" };
    private static readonly HashSet<string> AllowedAudioExts = new(StringComparer.OrdinalIgnoreCase) { ".wav", ".mp3" };

    public static CharacterPackInfo BuiltInPlaceholder => new()
    {
        Id = "default-placeholder",
        Name = "默认占位小猫 (CC0 原创矢量)",
        IsBuiltInPlaceholder = true,
        MirrorArtwork = true,
        DefaultWidthPx = 220
    };

    public static List<CharacterPackInfo> DiscoverPacks(string pluginRoot, string dataDir, RollingLogger? logger = null)
    {
        var packs = new List<CharacterPackInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string userCharsDir = Path.Combine(dataDir, "characters");
        Directory.CreateDirectory(userCharsDir);

        string[] searchRoots =
        [
            userCharsDir,
            Path.Combine(pluginRoot, "assets", "characters")
        ];

        foreach (string root in searchRoots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (string dir in Directory.GetDirectories(root))
            {
                var pack = TryLoadPack(dir, logger);
                if (pack != null && seen.Add(pack.Id))
                {
                    packs.Add(pack);
                }
            }
        }

        // Only fall back to the built-in CC0 placeholder cat when the user has not imported any custom pack yet
        if (packs.Count == 0)
        {
            packs.Add(BuiltInPlaceholder);
        }
        return packs;
    }

    public static CharacterPackInfo? TryLoadPack(string packDir, RollingLogger? logger = null)
    {
        try
        {
            string fullRoot = Path.GetFullPath(packDir);
            string manifestPath = Path.Combine(fullRoot, "manifest.json");
            if (!File.Exists(manifestPath)) return null;
            if (new FileInfo(manifestPath).Length > MaxAssetBytes) return null;

            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            string id = TryGetString(root, "id") ?? Path.GetFileName(fullRoot);
            if (string.IsNullOrWhiteSpace(id)) return null;
            string name = TryGetString(root, "name") ?? id;

            bool mirrorArtwork = true;
            int defaultWidth = 220;
            if (root.TryGetProperty("render", out var renderObj) && renderObj.ValueKind == JsonValueKind.Object)
            {
                if (renderObj.TryGetProperty("mirrorArtwork", out var ma) && (ma.ValueKind == JsonValueKind.True || ma.ValueKind == JsonValueKind.False))
                    mirrorArtwork = ma.GetBoolean();
                if (renderObj.TryGetProperty("defaultWidthCssPx", out var dw) && dw.TryGetInt32(out int w))
                    defaultWidth = Math.Clamp(w, 140, 360);
            }

            string? idlePath = null, blinkPath = null, proudPath = null, cryingPath = null;
            bool blinkEnabled = false;
            var allFrames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (root.TryGetProperty("frames", out var frames) && frames.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in frames.EnumerateObject())
                {
                    string? resolved = ResolveFrame(frames, prop.Name, fullRoot, out bool ebd, logger);
                    if (resolved == null) continue;
                    allFrames[prop.Name] = resolved;
                    if (prop.Name.Equals("idle", StringComparison.OrdinalIgnoreCase)) idlePath = resolved;
                    else if (prop.Name.Equals("blink", StringComparison.OrdinalIgnoreCase)) { blinkPath = resolved; blinkEnabled = ebd; }
                    else if (prop.Name.Equals("proud", StringComparison.OrdinalIgnoreCase)) proudPath = resolved;
                    else if (prop.Name.Equals("crying", StringComparison.OrdinalIgnoreCase)) cryingPath = resolved;
                    else if (prop.Name.Equals("sad", StringComparison.OrdinalIgnoreCase) && cryingPath == null) cryingPath = resolved;
                }
                if (proudPath == null)
                {
                    if (allFrames.TryGetValue("wink", out var wPath)) proudPath = wPath;
                    else if (allFrames.TryGetValue("laugh", out var lPath)) proudPath = lPath;
                }
            }

            if (idlePath == null)
            {
                logger?.Warn("PackLoader", $"Pack '{id}' skipped: valid idle frame not found inside pack directory.");
                return null;
            }

            // Optional pack-local dialogue override (must reside inside pack directory!)
            string? dialoguePath = null;
            string? dlgRel = TryGetString(root, "dialogue");
            if (!string.IsNullOrWhiteSpace(dlgRel))
                dialoguePath = ResolveSafePath(fullRoot, dlgRel, AllowedJsonExts, logger);

            return new CharacterPackInfo
            {
                Id = id,
                Name = name,
                RootDir = fullRoot,
                IsBuiltInPlaceholder = false,
                MirrorArtwork = mirrorArtwork,
                DefaultWidthPx = defaultWidth,
                IdleFramePath = idlePath,
                BlinkFramePath = blinkPath,
                BlinkEnabledByDefault = blinkEnabled,
                ProudFramePath = proudPath,
                CryingFramePath = cryingPath,
                ExtraFrames = allFrames,
                DialoguePath = dialoguePath
            };
        }
        catch (Exception ex)
        {
            logger?.Warn("PackLoader", $"Failed loading pack from '{packDir}': {ex.Message}");
            return null;
        }
    }

    public static string? ResolveSafeAudioPath(string audioRoot, string relativePath, RollingLogger? logger = null)
        => ResolveSafePath(audioRoot, relativePath, AllowedAudioExts, logger);

    public static string? ResolveSafePath(string rootDir, string relativePath, HashSet<string> allowedExts, RollingLogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return null;

        try
        {
            string normalizedRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                    + Path.DirectorySeparatorChar;
            string combined = Path.GetFullPath(Path.Combine(normalizedRoot, relativePath));

            // Strict path traversal guard: resolved path MUST remain inside pack root
            if (!combined.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                logger?.Warn("Security", $"Blocked path traversal attempt: '{relativePath}' outside '{rootDir}'");
                return null;
            }

            string ext = Path.GetExtension(combined);
            if (!allowedExts.Contains(ext))
            {
                logger?.Warn("Security", $"Blocked disallowed file extension '{ext}' for '{relativePath}'");
                return null;
            }

            if (!File.Exists(combined)) return null;
            var fi = new FileInfo(combined);
            if (fi.Length <= 0 || fi.Length > MaxAssetBytes) return null;
            return combined;
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolveFrame(JsonElement frames, string key, string packRoot, out bool enabledByDefault, RollingLogger? logger)
    {
        enabledByDefault = true;
        if (!frames.TryGetProperty(key, out var item)) return null;

        string? src = null;
        if (item.ValueKind == JsonValueKind.String)
        {
            src = item.GetString();
        }
        else if (item.ValueKind == JsonValueKind.Object)
        {
            src = TryGetString(item, "src");
            if (item.TryGetProperty("enabledByDefault", out var ebd) && (ebd.ValueKind == JsonValueKind.True || ebd.ValueKind == JsonValueKind.False))
                enabledByDefault = ebd.GetBoolean();
        }

        if (string.IsNullOrWhiteSpace(src)) return null;
        return ResolveSafePath(packRoot, src, AllowedImageExts, logger);
    }

    private static string? TryGetString(JsonElement obj, string prop)
        => obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;
}
