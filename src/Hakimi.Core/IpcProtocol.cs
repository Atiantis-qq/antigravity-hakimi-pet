using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Hakimi.Core;

public sealed class HookEventPacket
{
    public int V { get; set; } = 1;
    public string EventName { get; set; } = "";
    public long TimestampMs { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public string? ConversationId { get; set; }
    public string? ModelName { get; set; }
    public string? TranscriptPath { get; set; }
    public string? TerminationReason { get; set; }
    public string? Error { get; set; }
    public bool? FullyIdle { get; set; }
    public bool? ContinuationActive { get; set; }
}

public static class IpcProtocol
{
    public const int PipeConnectTimeoutMs = 30;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static string GetUserPipeName()
    {
        string sid = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        // Sanitize SID into a safe local pipe identifier
        string safe = new string(sid.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        return $"AntigravityHakimiPet_{safe}";
    }

    public static string GetUserMutexName()
    {
        string sid = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        string safe = new string(sid.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        return $@"Local\AntigravityHakimiPet_SingleInstance_{safe}";
    }

    public static HookEventPacket ParseAntigravityHookStdin(string eventName, string stdinJson)
    {
        var pkt = new HookEventPacket { EventName = eventName };
        if (string.IsNullOrWhiteSpace(stdinJson)) return pkt;
        try
        {
            using var doc = JsonDocument.Parse(stdinJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return pkt;

            if (TryGetString(root, "hookEventName", out var ev) && !string.IsNullOrWhiteSpace(ev))
                pkt.EventName = ev;
            if (TryGetString(root, "conversationId", out var conv)) pkt.ConversationId = conv;
            if (TryGetString(root, "modelName", out var model)) pkt.ModelName = model;
            if (TryGetString(root, "transcriptPath", out var tp)) pkt.TranscriptPath = tp;
            if (TryGetString(root, "terminationReason", out var tr)) pkt.TerminationReason = tr;
            if (TryGetString(root, "error", out var err)) pkt.Error = err;
            if (root.TryGetProperty("fullyIdle", out var fi) && (fi.ValueKind == JsonValueKind.True || fi.ValueKind == JsonValueKind.False))
                pkt.FullyIdle = fi.GetBoolean();
            if (root.TryGetProperty("continuationActive", out var ca) && (ca.ValueKind == JsonValueKind.True || ca.ValueKind == JsonValueKind.False))
                pkt.ContinuationActive = ca.GetBoolean();
        }
        catch
        {
            // Keep basic packet with EventName only
        }
        return pkt;
    }

    public static bool TrySendPacket(HookEventPacket packet, int timeoutMs = PipeConnectTimeoutMs)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", GetUserPipeName(), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(timeoutMs);
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(packet, JsonOpts) + "\n");
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static HookEventPacket? DeserializePacket(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<HookEventPacket>(line, JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    private static bool TryGetString(JsonElement obj, string name, out string? value)
    {
        if (obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            value = prop.GetString();
            return true;
        }
        value = null;
        return false;
    }
}

public sealed class HookPipeServer : IDisposable
{
    private const int MaxLineBytes = 1024 * 1024; // 1 MB hard safety cap per IPC message
    private readonly CancellationTokenSource _cts = new();
    private readonly RollingLogger? _logger;
    private Task? _loopTask;

    public event Action<HookEventPacket>? PacketReceived;

    public HookPipeServer(RollingLogger? logger = null)
    {
        _logger = logger;
    }

    public void Start()
    {
        _loopTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        string pipeName = IpcProtocol.GetUserPipeName();
        _logger?.Info("IPC", $"Named pipe server listening on \\\\.\\pipe\\{pipeName} (CurrentUserOnly)");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // PipeOptions.CurrentUserOnly restricts DACL to current Windows SID; local-only server.
                using var server = new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                string? line = await ReadLineBoundedAsync(server, MaxLineBytes, ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(line))
                {
                    var pkt = IpcProtocol.DeserializePacket(line);
                    if (pkt != null) PacketReceived?.Invoke(pkt);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger?.Warn("IPC", $"Pipe accept error: {ex.Message}");
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task<string?> ReadLineBoundedAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        using var ms = new MemoryStream(512);
        byte[] buf = new byte[4096];
        int total = 0;

        while (total <= maxBytes)
        {
            int n = await stream.ReadAsync(buf, 0, Math.Min(buf.Length, maxBytes - total + 1), ct).ConfigureAwait(false);
            if (n <= 0) break;

            int nl = Array.IndexOf(buf, (byte)'\n', 0, n);
            int take = nl >= 0 ? nl : n;
            total += take;
            if (total > maxBytes) return null; // Discard oversized line safely

            ms.Write(buf, 0, take);
            if (nl >= 0) break;
        }

        if (ms.Length == 0) return null;
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length).TrimEnd('\r');
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _loopTask?.Wait(300); } catch { }
        _cts.Dispose();
    }
}
