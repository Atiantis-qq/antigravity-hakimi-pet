using System.IO;
using System.Windows;
using Hakimi.Core;

namespace Hakimi.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "sidecar";

        // Hook subcommand: ultra-fast path BEFORE loading WPF Application/UI!
        if (mode == "hook")
        {
            return RunHook(args);
        }

        return RunSidecar(args);
    }

    private static int RunHook(string[] args)
    {
        string eventName = args.Length > 1 ? args[1] : "Unknown";
        string stdinText = "";
        try
        {
            if (Console.IsInputRedirected)
                stdinText = Console.In.ReadToEnd();
        }
        catch { }

        var packet = IpcProtocol.ParseAntigravityHookStdin(eventName, stdinText);
        IpcProtocol.TrySendPacket(packet, IpcProtocol.PipeConnectTimeoutMs);
        Console.Write("{}");
        Console.Out.Flush();
        return 0;
    }

    private static int RunSidecar(string[] args)
    {
        string pluginRoot = ResolvePluginRoot();
        string dataDir = ResolveDataDir();
        var logger = new RollingLogger(dataDir);

        // Hard single-instance lock per user SID
        using var mutex = new Mutex(initiallyOwned: true, IpcProtocol.GetUserMutexName(), out bool createdNew);
        if (!createdNew)
        {
            logger.Info("Lifecycle", "Another HakimiPet instance is already running; exiting cleanly.");
            return 0;
        }

        // Hold parent process handle once (OpenProcess SYNCHRONIZE) to prevent PID-reuse bugs
        int ppid = Win32Native.GetParentProcessId(Environment.ProcessId);
        IntPtr parentHandle = ppid > 0 ? Win32Native.OpenProcess(Win32Native.SYNCHRONIZE, false, (uint)ppid) : IntPtr.Zero;
        logger.Info("Lifecycle", $"HakimiPet sidecar starting. ppid={ppid}, parentHandle=0x{parentHandle.ToInt64():X}, pluginRoot={pluginRoot}, dataDir={dataDir}");

        using var stateMachine = new PetStateMachine();
        using var transcriptWatcher = new TranscriptWatcher(logger);
        using var pipeServer = new HookPipeServer(logger);
        var settingsStore = new SettingsStore(dataDir, logger);
        var dialogue = new DialogueEngine();

        var app = new Application
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose
        };

        app.DispatcherUnhandledException += (_, exArgs) =>
        {
            logger.Error("Unhandled", "UI dispatcher exception", exArgs.Exception);
            exArgs.Handled = true;
        };

        var window = new PetWindow(
            pluginRoot,
            dataDir,
            logger,
            settingsStore,
            stateMachine,
            dialogue,
            transcriptWatcher);

        pipeServer.PacketReceived += window.HandleHookEvent;
        pipeServer.Start();
        transcriptWatcher.Start();

        // Watch parent language_server handle; shut down cleanly if host vanishes
        if (parentHandle != IntPtr.Zero)
        {
            var watchdog = new Thread(() =>
            {
                try
                {
                    Win32Native.WaitForSingleObject(parentHandle, Win32Native.INFINITE);
                    logger.Info("Lifecycle", "Parent host process exited; shutting down HakimiPet.");
                    app.Dispatcher.BeginInvoke(() => app.Shutdown());
                }
                catch { }
                finally
                {
                    Win32Native.CloseHandle(parentHandle);
                }
            })
            { IsBackground = true, Name = "ParentWatchdog" };
            watchdog.Start();
        }

        app.MainWindow = window;
        window.Show();
        int exitCode = app.Run();
        logger.Info("Lifecycle", $"HakimiPet exited cleanly (code={exitCode}).");
        return exitCode;
    }

    public static string ResolvePluginRoot()
    {
        string? env = Environment.GetEnvironmentVariable("PLUGIN_ROOT");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
            return Path.GetFullPath(env);

        string exeDir = AppContext.BaseDirectory;
        var dir = new DirectoryInfo(exeDir);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "plugin.json")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return exeDir;
    }

    public static string ResolveDataDir()
    {
        string? env = Environment.GetEnvironmentVariable("PLUGIN_DATA");
        if (!string.IsNullOrWhiteSpace(env))
        {
            Directory.CreateDirectory(env);
            return Path.GetFullPath(env);
        }
        string fallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini", "antigravity", "plugin_data", "antigravity-hakimi-pet");
        Directory.CreateDirectory(fallback);
        return fallback;
    }
}
