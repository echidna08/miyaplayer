using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using MiyaPlayer.Core;

namespace MiyaPlayer
{
    public partial class App : Application
    {
        // "--profile=<folder>" runs a fully separate instance (own settings, own window, own command pipe).
        // Used for testing so a test never touches the instance the user is watching.
        private static string _suffix = "";
        private static string MutexName => "MiyaPlayer.SingleInstance" + _suffix;
        private static string PipeName => "MiyaPlayer.Open" + _suffix;
        private Mutex _mutex;

        public static string[] StartupFiles { get; private set; } = Array.Empty<string>();
        public static event Action<string[]> FilesReceived;

        protected override void OnStartup(StartupEventArgs e)
        {
            var profile = e.Args.FirstOrDefault(a => a.StartsWith("--profile=", StringComparison.OrdinalIgnoreCase));
            if (profile != null)
            {
                var dir = Path.GetFullPath(profile["--profile=".Length..].Trim('"'));
                Store.UseProfile(dir);
                _suffix = "." + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(dir.ToLowerInvariant())))[..12];
            }
            Store.Load();
            if (Store.Settings.UiSoftwareRendering)
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            // file association from the command line (used by installers / scripts)
            if (e.Args.Contains("--register-assoc"))
            {
                MiyaPlayer.Windows.FileAssoc.Register(MediaFiles.Video.Concat(MediaFiles.Audio));
                Shutdown(); return;
            }
            if (e.Args.Contains("--unregister-assoc"))
            {
                MiyaPlayer.Windows.FileAssoc.Unregister(MediaFiles.Video.Concat(MediaFiles.Audio));
                Shutdown(); return;
            }
            StartupFiles = e.Args.Where(a => !a.StartsWith("--")).ToArray();

            _mutex = new Mutex(true, MutexName, out var first);
            if (!first && Store.Settings.SingleInstance)
            {
                if (TrySendToRunning(StartupFiles)) { Shutdown(); return; }
            }
            if (first) StartPipeServer();

            DispatcherUnhandledException += (_, ex) =>
            {
                try { File.AppendAllText(Path.Combine(Store.Dir, "error.log"), $"[{DateTime.Now}] {ex.Exception}\n\n"); } catch { }
                MessageBox.Show(ex.Exception.Message, "MiyaPlayer 오류", MessageBoxButton.OK, MessageBoxImage.Warning);
                ex.Handled = true;
            };

            base.OnStartup(e);
            new MainWindow().Show();
        }

        private static bool TrySendToRunning(string[] files)
        {
            try
            {
                using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                c.Connect(1500);
                var data = Encoding.UTF8.GetBytes(string.Join("\n", files));
                c.Write(data, 0, data.Length);
                c.Flush();
                return true;
            }
            catch { return false; }
        }

        private void StartPipeServer()
        {
            Task.Run(async () =>
            {
                while (true)
                {
                    try
                    {
                        using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                        await s.WaitForConnectionAsync();
                        using var ms = new MemoryStream();
                        await s.CopyToAsync(ms);
                        var files = Encoding.UTF8.GetString(ms.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                        Dispatcher.BeginInvoke(new Action(() => FilesReceived?.Invoke(files)));
                    }
                    catch { await Task.Delay(500); }
                }
            });
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Store.Save();
            base.OnExit(e);
        }
    }
}
