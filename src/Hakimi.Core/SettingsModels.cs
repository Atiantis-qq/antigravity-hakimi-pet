using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hakimi.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisibilityMode
{
    FollowForeground,
    HideOnMinimizeOnly,
    AlwaysVisible
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FacingMode
{
    AutoInward,
    AlwaysRight,
    AlwaysLeft
}

public sealed class PetSettings
{
    public double RatioX { get; set; } = 0.03;
    public double RatioY { get; set; } = 0.97;
    public int Scale { get; set; } = 220;
    public FacingMode FacingMode { get; set; } = FacingMode.AutoInward;
    public VisibilityMode VisibilityMode { get; set; } = VisibilityMode.FollowForeground;
    public bool SnapEnabled { get; set; } = true;
    public int SnapMarginPx { get; set; } = 16;
    public bool ClickThroughLocked { get; set; } = false;
    public bool ReducedMotion { get; set; } = false;
    public bool BubbleOn { get; set; } = true;
    public string BubblePage { get; set; } = "talk"; // talk | step | today | fiveh
    public bool ShowStepCostOnComplete { get; set; } = true;
    public int StepCostDurationMs { get; set; } = 5000;
    public long FiveHourTokenBudget { get; set; } = 2_000_000; // Local 5h rolling token warning threshold
    public bool SoundEnabled { get; set; } = true;
    public double Volume { get; set; } = 0.35;
    public string SoundSet { get; set; } = "bingbing"; // built-in id or custom:<dir> or file:<name>
    public string CharacterPack { get; set; } = "default-placeholder";
    public bool MirrorOnRight { get; set; } = true;
    public bool Hidden { get; set; } = false;

    public static readonly int[] AllowedScales = [140, 180, 220, 260, 300];
    public static readonly string[] AllowedSoundSets = [
        "bingbing", "muyu", "starry", "boing",
        "bubble-pop", "wood-tap", "original", "interaction"
    ];
    public static readonly string[] AllowedBubblePages = ["talk", "step", "today", "fiveh"];

    public void Sanitize()
    {
        RatioX = double.IsFinite(RatioX) ? Math.Clamp(RatioX, 0.0, 1.0) : 0.03;
        RatioY = double.IsFinite(RatioY) ? Math.Clamp(RatioY, 0.0, 1.0) : 0.97;
        Scale = Math.Clamp(Scale, 120, 360);
        SnapMarginPx = Math.Clamp(SnapMarginPx, 0, 64);
        StepCostDurationMs = Math.Clamp(StepCostDurationMs, 1500, 30000);
        FiveHourTokenBudget = Math.Clamp(FiveHourTokenBudget, 100_000, 500_000_000);
        Volume = double.IsFinite(Volume) ? Math.Clamp(Volume, 0.0, 1.0) : 0.35;
        bool isCustomSound = !string.IsNullOrWhiteSpace(SoundSet) &&
            (SoundSet.StartsWith("custom:", StringComparison.OrdinalIgnoreCase) ||
             SoundSet.StartsWith("file:", StringComparison.OrdinalIgnoreCase));
        if (!isCustomSound && !AllowedSoundSets.Contains(SoundSet)) SoundSet = "bingbing";
        if (!AllowedBubblePages.Contains(BubblePage)) BubblePage = "talk";
        if (string.IsNullOrWhiteSpace(CharacterPack)) CharacterPack = "default-placeholder";
    }

    public PetSettings Clone() => (PetSettings)MemberwiseClone();
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _filePath;
    private readonly RollingLogger? _logger;
    private readonly object _lock = new();
    private PetSettings _current;

    public string FilePath => _filePath;

    public SettingsStore(string dataDir, RollingLogger? logger = null)
    {
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, "settings.json");
        _logger = logger;
        _current = LoadInternal();
    }

    public PetSettings GetSnapshot()
    {
        lock (_lock) return _current.Clone();
    }

    public PetSettings Update(Action<PetSettings> mutator)
    {
        lock (_lock)
        {
            mutator(_current);
            _current.Sanitize();
            SaveInternal(_current);
            return _current.Clone();
        }
    }

    private PetSettings LoadInternal()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                string json = File.ReadAllText(_filePath);
                var parsed = JsonSerializer.Deserialize<PetSettings>(json, JsonOpts);
                if (parsed != null)
                {
                    parsed.Sanitize();
                    return parsed;
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.Warn("Settings", $"Failed to load settings, using defaults: {ex.Message}");
        }
        var def = new PetSettings();
        def.Sanitize();
        return def;
    }

    private void SaveInternal(PetSettings s)
    {
        try
        {
            string tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, JsonOpts));
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger?.Warn("Settings", $"Failed to save settings: {ex.Message}");
        }
    }
}
