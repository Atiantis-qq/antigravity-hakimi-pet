using System.IO;
using System.Windows.Media;
using Hakimi.Core;

namespace Hakimi.App;

internal readonly record struct SoundSetOption(string Id, string Label);

/// <summary>
/// Lightweight native WAV/MP3 sound effect player using WPF MediaPlayer with strict path safety.
/// Supports built-in CC0/MIT sound packs plus user-supplied local WAV/MP3 packs in plugin_data\audio\.
/// </summary>
internal sealed class AudioPlayer : IDisposable
{
    private readonly string _builtInRoot;
    private readonly string _userAudioRoot;
    private readonly RollingLogger _logger;
    private readonly MediaPlayer _player = new();

    private static readonly SoundSetOption[] BuiltInOptions =
    [
        new("bingbing", "冰冰冰·魔性叮"),
        new("muyu", "电子木鱼·功德+1"),
        new("starry", "星灵魔法·经验叮"),
        new("boing", "Q弹捏脸·啵叽"),
        new("bubble-pop", "气泡啵啵"),
        new("wood-tap", "木质轻敲"),
        new("original", "经典原声"),
        new("interaction", "软萌交互")
    ];

    public string UserAudioDirectory => _userAudioRoot;

    public AudioPlayer(string pluginRoot, string dataDir, RollingLogger logger)
    {
        _builtInRoot = Path.Combine(pluginRoot, "assets", "audio");
        _userAudioRoot = Path.Combine(dataDir, "audio");
        Directory.CreateDirectory(_userAudioRoot);
        _logger = logger;
    }

    public List<SoundSetOption> DiscoverSoundSets()
    {
        var list = new List<SoundSetOption>(BuiltInOptions);
        try
        {
            if (Directory.Exists(_userAudioRoot))
            {
                // Subfolder packs: audio/<packName>/{press,release,success,petting,error}.{wav,mp3}
                foreach (string dir in Directory.GetDirectories(_userAudioRoot))
                {
                    string name = Path.GetFileName(dir);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    bool hasAudio = Directory.EnumerateFiles(dir)
                        .Any(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
                                  f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase));
                    if (hasAudio)
                        list.Add(new SoundSetOption($"custom:{name}", $"自定义: {name}"));
                }

                // Single loose audio files dropped directly in audio\ (e.g. 冰冰冰.mp3, 曼波.mp3)
                foreach (string file in Directory.EnumerateFiles(_userAudioRoot))
                {
                    if (!file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) &&
                        !file.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) continue;
                    string fname = Path.GetFileName(file);
                    string stem = Path.GetFileNameWithoutExtension(file);
                    list.Add(new SoundSetOption($"file:{fname}", $"本地音效: {stem}"));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Audio", $"Failed discovering user audio packs: {ex.Message}");
        }
        return list;
    }

    public void Play(string soundSet, string action, bool enabled, double volume)
    {
        if (!enabled || volume <= 0.001) return;

        string? safePath = ResolveAudioFile(soundSet, action);
        if (safePath == null) return;

        try
        {
            _player.Stop();
            _player.Open(new Uri(safePath, UriKind.Absolute));
            _player.Volume = Math.Clamp(volume, 0.0, 1.0);
            _player.Play();
        }
        catch (Exception ex)
        {
            _logger.Warn("Audio", $"Playback failed for '{soundSet}/{action}': {ex.Message}");
        }
    }

    private string? ResolveAudioFile(string soundSet, string action)
    {
        // 1. Loose user file: file:<filename.mp3|.wav>
        if (soundSet.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            string fname = soundSet["file:".Length..];
            return CharacterPackLoader.ResolveSafeAudioPath(_userAudioRoot, fname, _logger);
        }

        // 2. Custom user folder pack: custom:<folder>
        if (soundSet.StartsWith("custom:", StringComparison.OrdinalIgnoreCase))
        {
            string folder = soundSet["custom:".Length..];
            foreach (string act in GetFallbackActions(action))
            {
                string? p = CharacterPackLoader.ResolveSafeAudioPath(_userAudioRoot, Path.Combine(folder, $"{act}.wav"), _logger)
                         ?? CharacterPackLoader.ResolveSafeAudioPath(_userAudioRoot, Path.Combine(folder, $"{act}.mp3"), _logger);
                if (p != null) return p;
            }
            // Fallback to first audio file in that folder
            try
            {
                string subDir = Path.GetFullPath(Path.Combine(_userAudioRoot, folder));
                if (subDir.StartsWith(Path.GetFullPath(_userAudioRoot), StringComparison.OrdinalIgnoreCase) && Directory.Exists(subDir))
                {
                    string? first = Directory.EnumerateFiles(subDir)
                        .FirstOrDefault(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase));
                    if (first != null) return CharacterPackLoader.ResolveSafeAudioPath(_userAudioRoot, Path.Combine(folder, Path.GetFileName(first)), _logger);
                }
            }
            catch { }
        }

        // 3. Built-in pack
        foreach (string act in GetFallbackActions(action))
        {
            string? p = CharacterPackLoader.ResolveSafeAudioPath(_builtInRoot, $"{soundSet}-{act}.wav", _logger);
            if (p != null) return p;
        }

        // 4. Final fallback to bubble-pop
        string fallbackAct = action is "error" or "press" ? "press" : "release";
        return CharacterPackLoader.ResolveSafeAudioPath(_builtInRoot, $"bubble-pop-{fallbackAct}.wav", _logger);
    }

    private static string[] GetFallbackActions(string action) => action.ToLowerInvariant() switch
    {
        "success" => ["success", "release", "press"],
        "petting" => ["petting", "release", "press"],
        "error" => ["error", "press", "release"],
        "release" => ["release", "press"],
        _ => ["press", "release"]
    };

    public void Dispose()
    {
        try { _player.Close(); } catch { }
    }
}
