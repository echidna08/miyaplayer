using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiyaPlayer.Engine
{
    /// <summary>
    /// Drives an mpv.exe process embedded into a host window through mpv's JSON IPC (named pipe).
    /// All events are marshalled back to the thread that created the client (the UI thread).
    /// </summary>
    public sealed class MpvClient : IDisposable
    {
        private readonly SynchronizationContext _ctx;
        private Process _proc;
        private NamedPipeClientStream _pipe;
        private readonly object _writeLock = new object();
        private int _nextId = 1;
        private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement?>> _pending = new();
        private readonly Dictionary<string, int> _observed = new();
        private CancellationTokenSource _cts;

        public event Action<string, JsonElement> PropertyChanged;
        public event Action<string, JsonElement> EventReceived;
        public event Action Exited;

        public bool IsRunning => _pipe != null && _pipe.IsConnected;
        public string MpvPath { get; private set; }

        public MpvClient()
        {
            _ctx = SynchronizationContext.Current ?? new SynchronizationContext();
        }

        public static string FindMpv(string configured)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured);
            var baseDir = AppContext.BaseDirectory;
            candidates.Add(Path.Combine(baseDir, "mpv", "mpv.exe"));
            candidates.Add(Path.Combine(baseDir, "mpv.exe"));
            candidates.Add(@"C:\Program Files\MPV Player\mpv.exe");
            candidates.Add(@"C:\Program Files\mpv\mpv.exe");
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "mpv", "mpv.exe"));
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try { candidates.Add(Path.Combine(dir.Trim(), "mpv.exe")); } catch { }
            }
            return candidates.FirstOrDefault(File.Exists);
        }

        public async Task StartAsync(string mpvPath, IntPtr wid, IEnumerable<string> extraArgs)
        {
            MpvPath = mpvPath;
            var pipeName = $"miyaplayer-{Environment.ProcessId}-{Guid.NewGuid():N}";
            var args = new List<string>
            {
                "--no-config",
                $"--wid={(long)wid}",
                $"--input-ipc-server=\\\\.\\pipe\\{pipeName}",
                "--idle=yes",
                "--force-window=yes",
                "--keep-open=yes",
                "--osc=no",
                "--input-default-bindings=no",
                "--input-vo-keyboard=no",
                "--input-cursor=no",
                "--input-cursor-passthrough=yes",
                "--drag-and-drop=no",
                "--cursor-autohide=no",
                "--terminal=no",
                "--msg-level=all=warn",
            };
            args.AddRange(extraArgs);

            var psi = new ProcessStartInfo(mpvPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = false,
                RedirectStandardOutput = false,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            _proc = Process.Start(psi);
            _proc.EnableRaisingEvents = true;
            _proc.Exited += (_, __) => _ctx.Post(_ => Exited?.Invoke(), null);

            _pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            var sw = Stopwatch.StartNew();
            while (true)
            {
                try { await _pipe.ConnectAsync(250); break; }
                catch (TimeoutException) { }
                catch (IOException) { await Task.Delay(50); }
                if (_proc.HasExited) throw new InvalidOperationException("mpv가 시작 직후 종료되었습니다.");
                if (sw.ElapsedMilliseconds > 10000) throw new TimeoutException("mpv IPC 연결 시간 초과");
            }
            _cts = new CancellationTokenSource();
            _ = Task.Run(() => ReadLoop(_cts.Token));
        }

        private async Task ReadLoop(CancellationToken ct)
        {
            using var reader = new StreamReader(_pipe, new UTF8Encoding(false), false, 65536, leaveOpen: true);
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct);
                    if (line == null) break;
                    if (line.Length == 0) continue;
                    JsonDocument doc;
                    try { doc = JsonDocument.Parse(line); } catch { continue; }
                    var root = doc.RootElement.Clone();
                    doc.Dispose();

                    if (root.TryGetProperty("request_id", out var rid) && rid.ValueKind == JsonValueKind.Number &&
                        !root.TryGetProperty("event", out _))
                    {
                        if (_pending.TryRemove(rid.GetInt32(), out var tcs))
                        {
                            var ok = root.TryGetProperty("error", out var err) && err.GetString() == "success";
                            JsonElement? data = null;
                            if (ok && root.TryGetProperty("data", out var d)) data = d;
                            tcs.TrySetResult(ok ? (data ?? default(JsonElement)) : (JsonElement?)null);
                        }
                        continue;
                    }
                    if (root.TryGetProperty("event", out var ev))
                    {
                        var name = ev.GetString();
                        if (name == "property-change")
                        {
                            var pname = root.GetProperty("name").GetString();
                            var data = root.TryGetProperty("data", out var d) ? d : default;
                            _ctx.Post(_ => PropertyChanged?.Invoke(pname, data), null);
                        }
                        else
                        {
                            _ctx.Post(_ => EventReceived?.Invoke(name, root), null);
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }

        private void Send(object payload)
        {
            if (_pipe == null || !_pipe.IsConnected) return;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
            lock (_writeLock)
            {
                try
                {
                    _pipe.Write(bytes, 0, bytes.Length);
                    _pipe.WriteByte((byte)'\n');
                    _pipe.Flush();
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            }
        }

        /// <summary>Run a command and await its result (null = error).</summary>
        public Task<JsonElement?> CommandAsync(params object[] args)
        {
            var id = Interlocked.Increment(ref _nextId);
            var tcs = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = tcs;
            Send(new Dictionary<string, object> { ["command"] = args, ["request_id"] = id });
            _ = Task.Delay(5000).ContinueWith(_ => { if (_pending.TryRemove(id, out var t)) t.TrySetResult(null); });
            return tcs.Task;
        }

        /// <summary>Fire-and-forget command.</summary>
        public void Command(params object[] args)
        {
            var id = Interlocked.Increment(ref _nextId);
            Send(new Dictionary<string, object> { ["command"] = args, ["request_id"] = id });
        }

        public void Set(string prop, object value) => Command("set_property", prop, value);

        public async Task<JsonElement?> GetAsync(string prop) => await CommandAsync("get_property", prop);

        public async Task<string> GetStringAsync(string prop)
        {
            var r = await CommandAsync("get_property_string", prop);
            return r.HasValue && r.Value.ValueKind == JsonValueKind.String ? r.Value.GetString() : null;
        }

        public async Task<double?> GetDoubleAsync(string prop)
        {
            var r = await GetAsync(prop);
            return r.HasValue && r.Value.ValueKind == JsonValueKind.Number ? r.Value.GetDouble() : (double?)null;
        }

        public void Observe(string prop)
        {
            if (_observed.ContainsKey(prop)) return;
            var id = _observed.Count + 1;
            _observed[prop] = id;
            Command("observe_property", id, prop);
        }

        public void ShowText(string text, int ms = 1500) => Command("show-text", text, ms);

        public void Dispose()
        {
            try { Command("quit"); } catch { }
            try { _cts?.Cancel(); } catch { }
            try
            {
                if (_proc != null && !_proc.HasExited && !_proc.WaitForExit(1500)) _proc.Kill();
            }
            catch { }
            try { _pipe?.Dispose(); } catch { }
            _pipe = null;
        }
    }
}
