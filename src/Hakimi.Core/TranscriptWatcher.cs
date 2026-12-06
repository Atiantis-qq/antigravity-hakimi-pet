using System.Text;
using System.Text.Json;

namespace Hakimi.Core;

public sealed record ModelStepUsage(
    string SessionId,
    int StepIndex,
    string Model,
    string Status,
    long InputTokens,
    long CacheReadTokens,
    long OutputTokens,
    DateTimeOffset CreatedAt,
    double? DurationSeconds,
    string? LastToolName,
    bool Historical);

public sealed record TokenAggregate(
    int Steps,
    long InputTokens,
    long CacheReadTokens,
    long OutputTokens)
{
    public long TotalTokens => InputTokens + OutputTokens;
    public long TotalWithCache => InputTokens + CacheReadTokens + OutputTokens;
}

public sealed record TranscriptStats(
    string? ActiveSessionId,
    string? ActiveModel,
    ModelStepUsage? LatestStep,
    TokenAggregate Session,
    TokenAggregate Last5Hours,
    TokenAggregate Today,
    int ScannedSessions,
    int ToolCallsCount,
    int ToolErrorsCount,
    string? LatestToolName,
    DateTimeOffset? LastUpdatedAt);

/// <summary>
/// Read-only asynchronous incremental parser for Antigravity's local transcript.jsonl files.
/// Extracts exact real input_tokens, cache_read_tokens, output_tokens, model, and step status
/// from PLANNER_RESPONSE entries across up to 64 recent local sessions—zero CDP, zero network.
/// </summary>
public sealed class TranscriptWatcher : IDisposable
{
    private sealed class FileCursor
    {
        public long Offset;
        public long BaselineSize;
        public DateTimeOffset? LastStepTime;
        public readonly Dictionary<int, StepRecord> Steps = new();
    }

    private sealed record StepRecord(
        string Status,
        string Model,
        long InputTokens,
        long CacheReadTokens,
        long OutputTokens,
        DateTimeOffset CreatedAt,
        double? DurationSeconds,
        string? LastToolName);

    private readonly RollingLogger? _logger;
    private readonly string _appDataDir;
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, FileCursor> _cursors = new(StringComparer.OrdinalIgnoreCase);

    private string? _activeSessionId;
    private string? _activeTranscriptPath;
    private string? _activeModel;
    private ModelStepUsage? _latestStep;
    private int _toolCallsCount;
    private int _toolErrorsCount;
    private string? _latestToolName;
    private DateTimeOffset? _lastUpdatedAt;
    private Task? _pollTask;

    public event Action<TranscriptStats>? StatsUpdated;
    public event Action<ModelStepUsage>? LiveModelStepCompleted;
    public event Action<string, bool>? ToolActivityObserved;

    public TranscriptWatcher(RollingLogger? logger = null, string? appDataDir = null)
    {
        _logger = logger;
        _appDataDir = ResolveAppDataDir(appDataDir);
    }

    private static string ResolveAppDataDir(string? explicitDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir) && Directory.Exists(explicitDir))
            return explicitDir;

        string? env = Environment.GetEnvironmentVariable("ANTIGRAVITY_APP_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
            return env;

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini", "antigravity");
    }

    public void Start()
    {
        _pollTask = Task.Run(() => PollLoopAsync(_cts.Token));
    }

    public void SetTranscriptPath(string? path, string? modelName = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        // Prefer compact transcript.jsonl alongside transcript_full.jsonl for faster reading
        string preferred = path;
        if (path.EndsWith("transcript_full.jsonl", StringComparison.OrdinalIgnoreCase))
        {
            string compact = Path.Combine(Path.GetDirectoryName(path) ?? "", "transcript.jsonl");
            if (File.Exists(compact)) preferred = compact;
        }

        string? sid = ExtractSessionId(preferred);
        lock (_lock)
        {
            if (!string.IsNullOrWhiteSpace(modelName)) _activeModel = modelName;
            if (!string.IsNullOrWhiteSpace(sid)) _activeSessionId = sid;
            if (!string.Equals(_activeTranscriptPath, preferred, StringComparison.OrdinalIgnoreCase))
            {
                _activeTranscriptPath = preferred;
                _logger?.Info("Transcript", $"Active transcript: session={sid ?? "?"} file={Path.GetFileName(preferred)}");
            }
        }
    }

    public void RecordTurnCompleted()
    {
        // Trigger immediate scan on turn end so latest step tokens appear right away
        Task.Run(ScanAllOnce);
    }

    public TranscriptStats GetSnapshot()
    {
        lock (_lock)
        {
            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            DateTimeOffset fiveHoursAgoUtc = nowUtc.AddHours(-5);
            DateOnly todayLocal = DateOnly.FromDateTime(DateTime.Now);
            int todaySteps = 0, sessionSteps = 0, fiveHSteps = 0;
            long todayIn = 0, todayCache = 0, todayOut = 0;
            long sessIn = 0, sessCache = 0, sessOut = 0;
            long fiveHIn = 0, fiveHCache = 0, fiveHOut = 0;

            string? activeSid = _activeSessionId ?? _latestStep?.SessionId;

            foreach (var (filePath, cursor) in _cursors)
            {
                string sid = ExtractSessionId(filePath) ?? filePath;
                bool isActive = activeSid != null && string.Equals(sid, activeSid, StringComparison.OrdinalIgnoreCase);

                foreach (var rec in cursor.Steps.Values)
                {
                    if (isActive)
                    {
                        sessionSteps++;
                        sessIn += rec.InputTokens;
                        sessCache += rec.CacheReadTokens;
                        sessOut += rec.OutputTokens;
                    }

                    if (rec.CreatedAt >= fiveHoursAgoUtc)
                    {
                        fiveHSteps++;
                        fiveHIn += rec.InputTokens;
                        fiveHCache += rec.CacheReadTokens;
                        fiveHOut += rec.OutputTokens;
                    }

                    if (DateOnly.FromDateTime(rec.CreatedAt.ToLocalTime().DateTime) == todayLocal)
                    {
                        todaySteps++;
                        todayIn += rec.InputTokens;
                        todayCache += rec.CacheReadTokens;
                        todayOut += rec.OutputTokens;
                    }
                }
            }

            return new TranscriptStats(
                activeSid,
                _latestStep?.Model ?? _activeModel,
                _latestStep,
                new TokenAggregate(sessionSteps, sessIn, sessCache, sessOut),
                new TokenAggregate(fiveHSteps, fiveHIn, fiveHCache, fiveHOut),
                new TokenAggregate(todaySteps, todayIn, todayCache, todayOut),
                _cursors.Count,
                _toolCallsCount,
                _toolErrorsCount,
                _latestToolName,
                _lastUpdatedAt);
        }
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        // Initial scan immediately so Today / Latest Step are populated on startup!
        ScanAllOnce();
        var initSnap = GetSnapshot();
        _logger?.Info("Transcript", $"Initial scan: sessions={initSnap.ScannedSessions}, todaySteps={initSnap.Today.Steps}, todayIn={initSnap.Today.InputTokens}, todayCache={initSnap.Today.CacheReadTokens}, todayOut={initSnap.Today.OutputTokens}, latestStep=#{initSnap.LatestStep?.StepIndex}({initSnap.LatestStep?.Model})");

        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(1500, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }

            ScanAllOnce();
        }
    }

    private void ScanAllOnce()
    {
        try
        {
            var files = DiscoverRecentTranscripts();
            bool anyChange = false;
            var completedLiveSteps = new List<ModelStepUsage>();
            var newTools = new List<(string Tool, bool HadError)>();

            var activeSet = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            lock (_lock)
            {
                foreach (string stale in _cursors.Keys.Where(k => !activeSet.Contains(k)).ToList())
                    _cursors.Remove(stale);
            }

            foreach (string file in files)
            {
                if (ScanFile(file, completedLiveSteps, newTools))
                    anyChange = true;
            }

            foreach (var (tool, hadErr) in newTools)
                ToolActivityObserved?.Invoke(tool, hadErr);

            foreach (var step in completedLiveSteps)
                LiveModelStepCompleted?.Invoke(step);

            if (anyChange)
            {
                StatsUpdated?.Invoke(GetSnapshot());
            }
        }
        catch (Exception ex)
        {
            _logger?.Warn("Transcript", $"Scan error: {ex.Message}");
        }
    }

    private List<string> DiscoverRecentTranscripts()
    {
        var list = new List<(string Path, DateTime Mtime)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string? explicitPath;
        lock (_lock) explicitPath = _activeTranscriptPath;
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
        {
            list.Add((explicitPath, File.GetLastWriteTimeUtc(explicitPath)));
            seen.Add(explicitPath);
        }

        string brainDir = Path.Combine(_appDataDir, "brain");
        if (Directory.Exists(brainDir))
        {
            try
            {
                foreach (string convDir in Directory.GetDirectories(brainDir))
                {
                    string compact = Path.Combine(convDir, ".system_generated", "logs", "transcript.jsonl");
                    string full = Path.Combine(convDir, ".system_generated", "logs", "transcript_full.jsonl");
                    string? chosen = File.Exists(compact) ? compact : (File.Exists(full) ? full : null);
                    if (chosen != null && seen.Add(chosen))
                    {
                        try { list.Add((chosen, File.GetLastWriteTimeUtc(chosen))); } catch { }
                    }
                }
            }
            catch { }
        }

        return list
            .OrderByDescending(x => x.Mtime)
            .Take(64)
            .Select(x => x.Path)
            .ToList();
    }

    private bool ScanFile(string filePath, List<ModelStepUsage> liveCompleted, List<(string Tool, bool HadError)> newTools)
    {
        FileInfo fi;
        try { fi = new FileInfo(filePath); } catch { return false; }
        if (!fi.Exists || fi.Length == 0) return false;

        FileCursor cursor;
        bool firstSeen = false;
        lock (_lock)
        {
            if (!_cursors.TryGetValue(filePath, out cursor!) || fi.Length < cursor.Offset)
            {
                cursor = new FileCursor { Offset = 0, BaselineSize = fi.Length };
                _cursors[filePath] = cursor;
                firstSeen = true;
            }
        }

        if (fi.Length == cursor.Offset) return false;

        string sessionId = ExtractSessionId(filePath) ?? Path.GetFileName(filePath);
        bool changed = false;

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            fs.Seek(cursor.Offset, SeekOrigin.Begin);
            using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 8192, leaveOpen: true);

            while (reader.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line) || line.Length > 4 * 1024 * 1024) continue;
                bool historical = firstSeen && fs.Position <= cursor.BaselineSize;
                if (ProcessLine(sessionId, cursor, line, historical, liveCompleted, newTools))
                    changed = true;
            }
            cursor.Offset = fs.Position;
        }
        catch
        {
            return false;
        }

        return changed;
    }

    private bool ProcessLine(
        string sessionId,
        FileCursor cursor,
        string line,
        bool historical,
        List<ModelStepUsage> liveCompleted,
        List<(string Tool, bool HadError)> newTools)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;

            string? source = GetStr(root, "source");
            string? type = GetStr(root, "type");
            string? status = GetStr(root, "status") ?? "";
            DateTimeOffset createdAt = ParseTimestamp(GetStr(root, "created_at"));

            // Track step timestamp for duration calculation
            double? durationSec = null;
            if (cursor.LastStepTime.HasValue && createdAt > cursor.LastStepTime.Value)
            {
                double diff = (createdAt - cursor.LastStepTime.Value).TotalSeconds;
                if (diff > 0 && diff < 600) durationSec = Math.Round(diff, 1);
            }
            if (createdAt != default) cursor.LastStepTime = createdAt;

            // Check tool errors on non-planner steps
            if (!historical && type != "PLANNER_RESPONSE")
            {
                bool hasErr = !string.IsNullOrWhiteSpace(GetStr(root, "error"))
                    || string.Equals(status, "ERROR", StringComparison.OrdinalIgnoreCase);
                if (hasErr)
                {
                    lock (_lock) { _toolErrorsCount++; }
                    newTools.Add((type ?? "step", true));
                }
            }

            // Exact token accounting from official PLANNER_RESPONSE steps
            if (!string.Equals(source, "MODEL", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(type, "PLANNER_RESPONSE", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!root.TryGetProperty("step_index", out var idxEl) || !idxEl.TryGetInt32(out int stepIndex))
                return false;

            long inputTokens = GetLong(root, "input_tokens");
            long cacheReadTokens = GetLong(root, "cache_read_tokens");
            long outputTokens = GetLong(root, "output_tokens");
            string model = GetStr(root, "model") ?? "unknown";

            string? lastTool = null;
            int toolCountInStep = 0;
            if (root.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
            {
                foreach (var call in calls.EnumerateArray())
                {
                    string? tn = GetStr(call, "name");
                    if (!string.IsNullOrWhiteSpace(tn))
                    {
                        lastTool = tn;
                        toolCountInStep++;
                    }
                }
            }

            var rec = new StepRecord(status, model, inputTokens, cacheReadTokens, outputTokens, createdAt, durationSec, lastTool);

            lock (_lock)
            {
                if (cursor.Steps.TryGetValue(stepIndex, out var prev) &&
                    prev.Status == rec.Status &&
                    prev.InputTokens == rec.InputTokens &&
                    prev.CacheReadTokens == rec.CacheReadTokens &&
                    prev.OutputTokens == rec.OutputTokens)
                {
                    return false;
                }

                bool isNewStep = !cursor.Steps.ContainsKey(stepIndex);
                cursor.Steps[stepIndex] = rec;

                if (isNewStep && toolCountInStep > 0)
                {
                    _toolCallsCount += toolCountInStep;
                    if (!string.IsNullOrWhiteSpace(lastTool)) _latestToolName = lastTool;
                }

                var usage = new ModelStepUsage(
                    sessionId,
                    stepIndex,
                    model,
                    status,
                    inputTokens,
                    cacheReadTokens,
                    outputTokens,
                    createdAt,
                    durationSec,
                    lastTool,
                    historical);

                if (_latestStep == null || createdAt >= _latestStep.CreatedAt)
                {
                    _latestStep = usage;
                    _activeModel = model;
                    _lastUpdatedAt = DateTimeOffset.Now;
                }

                if (!historical && string.Equals(status, "DONE", StringComparison.OrdinalIgnoreCase))
                {
                    liveCompleted.Add(usage);
                }

                if (!historical && !string.IsNullOrWhiteSpace(lastTool))
                {
                    newTools.Add((lastTool, false));
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ExtractSessionId(string transcriptPath)
    {
        try
        {
            // <appData>/brain/<sessionId>/.system_generated/logs/transcript.jsonl
            var logsDir = Directory.GetParent(transcriptPath);
            var sysGenDir = logsDir?.Parent;
            var convDir = sysGenDir?.Parent;
            return convDir?.Name;
        }
        catch { return null; }
    }

    private static string? GetStr(JsonElement obj, string key)
        => obj.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static long GetLong(JsonElement obj, string key)
        => obj.TryGetProperty(key, out var el) && el.TryGetInt64(out long v) && v >= 0 ? v : 0;

    private static DateTimeOffset ParseTimestamp(string? iso)
        => !string.IsNullOrWhiteSpace(iso) && DateTimeOffset.TryParse(iso, out var dt) ? dt : DateTimeOffset.Now;

    public void Dispose()
    {
        _cts.Cancel();
        try { _pollTask?.Wait(300); } catch { }
        _cts.Dispose();
    }
}
