using System.Text.Json;

namespace Hakimi.Core;

public readonly record struct DialogueEntry(string Text, string? Expr = null);

public sealed class DialogueEngine
{
    private readonly Random _rng = new();
    private readonly Dictionary<string, List<DialogueEntry>> _lines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Queue<int>> _shuffleBags = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _lastIndex = new(StringComparer.OrdinalIgnoreCase);

    public int DefaultTtlMs { get; private set; } = 5000;
    public int AmbientCooldownMs { get; private set; } = 60_000;
    public int WarningCooldownMs { get; private set; } = 300_000;

    private long _lastAmbientTickMs;
    private long _lastWarningTickMs;

    public DialogueEngine()
    {
        LoadFallbackLines();
    }

    public void LoadFromFile(string? path, RollingLogger? logger = null)
    {
        LoadFallbackLines();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;

            if (root.TryGetProperty("policy", out var policy) && policy.ValueKind == JsonValueKind.Object)
            {
                if (policy.TryGetProperty("defaultTtlMs", out var ttl) && ttl.TryGetInt32(out int t))
                    DefaultTtlMs = Math.Clamp(t, 1500, 30000);
                if (policy.TryGetProperty("ambientCooldownMs", out var ac) && ac.TryGetInt32(out int a))
                    AmbientCooldownMs = Math.Clamp(a, 5000, 600000);
                if (policy.TryGetProperty("warningCooldownMs", out var wc) && wc.TryGetInt32(out int w))
                    WarningCooldownMs = Math.Clamp(w, 10000, 600000);
            }

            if (root.TryGetProperty("lines", out var linesObj) && linesObj.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in linesObj.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    var list = new List<DialogueEntry>();
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (el.ValueKind == JsonValueKind.String)
                        {
                            string s = el.GetString()?.Trim() ?? "";
                            if (s.Length > 0) list.Add(new DialogueEntry(s));
                        }
                        else if (el.ValueKind == JsonValueKind.Object)
                        {
                            string s = el.TryGetProperty("text", out var tEl) && tEl.ValueKind == JsonValueKind.String
                                ? (tEl.GetString()?.Trim() ?? "")
                                : "";
                            string? expr = el.TryGetProperty("expr", out var eEl) && eEl.ValueKind == JsonValueKind.String
                                ? eEl.GetString()?.Trim()
                                : null;
                            if (s.Length > 0) list.Add(new DialogueEntry(s, string.IsNullOrWhiteSpace(expr) ? null : expr));
                        }
                    }
                    if (list.Count > 0)
                    {
                        _lines[prop.Name] = list;
                        _lastIndex.Remove(prop.Name);
                        _shuffleBags.Remove(prop.Name);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger?.Warn("Dialogue", $"Failed to parse dialogue file '{path}': {ex.Message}");
        }
    }

    public DialogueEntry PickEntry(string category)
    {
        string key = category;
        if (!_lines.TryGetValue(key, out var pool) || pool.Count == 0)
        {
            key = "idle";
            if (!_lines.TryGetValue(key, out pool) || pool.Count == 0)
                return new DialogueEntry("喵～");
        }
        if (pool.Count == 1) return pool[0];

        if (!_shuffleBags.TryGetValue(key, out var bag) || bag.Count == 0)
        {
            var indices = Enumerable.Range(0, pool.Count).ToList();
            for (int i = indices.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (indices[i], indices[j]) = (indices[j], indices[i]);
            }
            // Avoid back-to-back repeat across bag boundary
            if (_lastIndex.TryGetValue(key, out int prev) && indices.Count > 1 && indices[0] == prev)
            {
                (indices[0], indices[^1]) = (indices[^1], indices[0]);
            }
            bag = new Queue<int>(indices);
            _shuffleBags[key] = bag;
        }

        int next = bag.Dequeue();
        _lastIndex[key] = next;
        return pool[next];
    }

    public string Pick(string category) => PickEntry(category).Text;

    public DialogueEntry? TryPickAmbientEntry()
    {
        long now = Environment.TickCount64;
        if (now - _lastAmbientTickMs < AmbientCooldownMs) return null;
        _lastAmbientTickMs = now;
        return PickEntry("idle");
    }

    public string? TryPickAmbient() => TryPickAmbientEntry()?.Text;

    public DialogueEntry? TryPickWarningEntry()
    {
        long now = Environment.TickCount64;
        if (now - _lastWarningTickMs < WarningCooldownMs) return null;
        _lastWarningTickMs = now;
        return PickEntry("warning");
    }

    public string? TryPickWarning() => TryPickWarningEntry()?.Text;

    private static List<DialogueEntry> FromStrings(params string[] items)
        => items.Select(s => new DialogueEntry(s)).ToList();

    private void LoadFallbackLines()
    {
        _lines.Clear();
        _shuffleBags.Clear();
        _lastIndex.Clear();
        _lines["idle"] = [
            new("才、才不是特意陪你的！", "wink"),
            new("代码写累了？准你摸一下耳朵。", "wink"),
            new("先保存文件，再夸本喵，两件都很重要。", "laugh"),
            new("人类，今天也要记得喝水。", "idle"),
            new("提交之前看一眼 diff，少掉两根头发。", "idle"),
            new("本喵没摸鱼，只是在进行低功耗推理。", "blink"),
            new("有点困了喵…要不要一起歇五分钟？", "sleepy")
        ];
        _lines["thinking"] = FromStrings(
            "别催，在长脑子了。",
            "本喵认真起来，你可看好了。",
            "让我捋捋，脑袋还没冒烟呢。",
            "喵式推理中，先别揪耳朵。");
        _lines["success"] = [
            new("又走完一步啦，夸本喵！", "laugh"),
            new("小小一步，得意一下怎么了？", "wink"),
            new("搞定啦！不愧是本喵！", "squint")
        ];
        _lines["warning"] = [
            new("刚才有一步不太顺，注意看看日志哦。", "crying"),
            new("省着点用！才不是怕你不够。", "crying")
        ];
        _lines["error"] = [
            new("呜…这步没走通，陪你再看看。", "crying"),
            new("哼，报错而已，一起查就是了。", "crying"),
            new("本喵也会卡壳，不许笑！", "crying")
        ];
        _lines["canceled"] = [
            new("好吧，先歇口气，等你下次喊我。", "blink"),
            new("停下啦？那本喵先伸个懒腰。", "sleepy")
        ];
        _lines["petting"] = [
            new("只准摸一下……再一下也行！", "squint"),
            new("哼，手法还算合格～", "laugh"),
            new("谁、谁在呼噜？反正不是本喵！", "squint")
        ];
        _lines["sleepy"] = [
            new("呼噜呼噜…好困喵…", "sleepy"),
            new("本喵先眯一会儿，有事戳我哦…", "sleepy")
        ];
        _lines["dragged"] = FromStrings("本喵会走路！放下来啦。", "轻点拎，呆毛要乱了！");
        _lines["pressed"] = FromStrings("喵？有事求本喵？", "哼，戳到聪明猫猫了。");
        _lines["release"] = FromStrings("站稳了！才没有晃。", "本喵的弹性，满分。");
        _lines["proud"] = [new("哼，天才猫猫得意一下怎么了？", "wink"), new("看吧，本喵就是这么厉害！", "laugh")];
        _lines["crying"] = [new("才、才没哭！眼睛在散热！", "crying"), new("呜呜，摸摸头就原谅你。", "crying")];
    }
}
