using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TetherDisplay.UI;

namespace TetherDisplay
{
    public static class Program
    {
        private const string MutexName = @"Local\TetherDisplay_SingleInstance_v3";
        private const string ShowEventName = @"Local\TetherDisplay_ShowEvent_v3";

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        [STAThread]
        public static int Main(string[] args)
        {
            // Per-Monitor DPI Awareness for razor-sharp WPF text on 125%-175% displays
            try { SetProcessDpiAwareness(2); } catch { }

            string rootDir = ResolveRootDir();

            // Headless layout self-check for release ZIP verification in CI & local tests
            if (args != null && args.Any(a => string.Equals(a, "--verify-layout", StringComparison.OrdinalIgnoreCase)))
            {
                var apollo = new TetherDisplay.Core.ApolloController(rootDir);
                string installPath = apollo.GetInstallScriptPath();
                string connectPath = apollo.GetConnectScriptPath();
                string depsPath = apollo.GetDependenciesScriptPath();
                bool ok = File.Exists(installPath) && File.Exists(connectPath) && File.Exists(depsPath);
                if (!ok)
                {
                    LogFatal(new FileNotFoundException("Release layout verification failed. Missing one of: " + installPath + ", " + connectPath + ", " + depsPath));
                    return 2;
                }
                return 0;
            }

            // Headless UI verification over all synthetic scenarios in TR & EN (zero hardware side effects)
            if (args != null && args.Any(a => string.Equals(a, "--verify-ui", StringComparison.OrdinalIgnoreCase)))
            {
                var verifyApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var verifyWindow = new MainWindow(rootDir, true, "disconnected", true);
                int exitCode = verifyWindow.RunHeadlessUiVerification();
                return exitCode;
            }

            // Interactive offline simulation preview (does not contend with running normal instance)
            string simulateScenario = ParseSimulateArg(args);
            if (simulateScenario != null)
            {
                TetherDisplay.Core.SystemSnapshot simSnap;
                bool simAdb;
                if (!TetherDisplay.Core.SimulationScenarios.TryBuildScenario(simulateScenario, out simSnap, out simAdb))
                {
                    LogFatal(new ArgumentException("Unknown --simulate scenario: " + simulateScenario + ". Valid: " +
                        string.Join(", ", TetherDisplay.Core.SimulationScenarios.GetScenarioNames())));
                    return 3;
                }
                var simApp = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var simWindow = new MainWindow(rootDir, false, simulateScenario, false);
                simWindow.Show();
                simApp.Run(simWindow);
                return 0;
            }

            bool startMinimized = args != null && args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (!startMinimized)
                    {
                        try
                        {
                            using (var ev = EventWaitHandle.OpenExisting(ShowEventName))
                            {
                                ev.Set();
                            }
                        }
                        catch { }
                    }
                    return 0;
                }

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => LogFatal(e.ExceptionObject as Exception);
                app.DispatcherUnhandledException += (s, e) =>
                {
                    LogFatal(e.Exception);
                    e.Handled = true;
                };

                var mainWindow = new MainWindow(rootDir, startMinimized);

                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                using (var cts = new CancellationTokenSource())
                {
                    Task.Run(() =>
                    {
                        var handles = new WaitHandle[] { showEvent, cts.Token.WaitHandle };
                        while (!cts.IsCancellationRequested)
                        {
                            int idx = WaitHandle.WaitAny(handles);
                            if (idx == 0)
                            {
                                mainWindow.Dispatcher.BeginInvoke(new Action(() => mainWindow.RestoreFromTray()));
                            }
                            else
                            {
                                break;
                            }
                        }
                    });

                    if (!startMinimized)
                    {
                        mainWindow.Show();
                    }
                    else
                    {
                        mainWindow.StartBackgroundOnly();
                    }

                    app.Run();
                    cts.Cancel();
                }
            }
            return 0;
        }

        private static string ParseSimulateArg(string[] args)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (string.Equals(a, "--simulate", StringComparison.OrdinalIgnoreCase))
                {
                    return (i + 1 < args.Length) ? args[i + 1] : "";
                }
                if (a.StartsWith("--simulate=", StringComparison.OrdinalIgnoreCase))
                {
                    return a.Substring("--simulate=".Length);
                }
            }
            return null;
        }

        private static string ResolveRootDir()
        {
            string rootDir = AppDomain.CurrentDomain.BaseDirectory;
            if (!Directory.Exists(Path.Combine(rootDir, "scripts")))
            {
                var parent = Directory.GetParent(rootDir.TrimEnd('\\'));
                if (parent != null && Directory.Exists(Path.Combine(parent.FullName, "scripts")))
                    rootDir = parent.FullName;
            }
            return rootDir;
        }

        private static void LogFatal(Exception ex)
        {
            try
            {
                string logPath = Path.Combine(Path.GetTempPath(), "TetherDisplay_error.log");
                File.AppendAllText(logPath, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}", DateTime.Now, ex, Environment.NewLine));
            }
            catch { }
        }
    }
}
