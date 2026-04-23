using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UnityEditorBridge
{
    /// <summary>
    /// HTTP bridge that lets external tools (AI agents, scripts, anything that can curl)
    /// drive the running Unity Editor. Listens on http://localhost:7787 by default while
    /// the Editor is open with this package installed.
    ///
    /// Endpoints:
    ///   GET  /status                        Editor readiness, version, isCompiling/isPlaying.
    ///   POST /menu      {path: "..."}       Invokes a menu item via EditorApplication.ExecuteMenuItem.
    ///   POST /invoke    {type, method}      Calls a static method by reflection. Type is a fully-
    ///                                       qualified type name resolvable from any loaded assembly.
    ///   GET  /console?limit=N               Returns the last N Console messages (default 50).
    ///   POST /refresh                       AssetDatabase.Refresh().
    ///   POST /save-all                      EditorSceneManager.SaveOpenScenes + AssetDatabase.SaveAssets.
    ///   GET  /scene                         Active scene info: name, path, isDirty.
    ///   POST /play                          EditorApplication.EnterPlaymode().
    ///   POST /stop                          EditorApplication.ExitPlaymode().
    ///
    /// Configuration: project settings under Edit ▸ Project Settings ▸ Editor Bridge.
    ///   - Port (default 7787)
    ///   - Bearer token (default empty = no auth; set if exposing to LAN)
    ///   - Bind address (default localhost; change to 0.0.0.0 for LAN exposure)
    ///
    /// Security: bound to localhost by default with no auth. Don't change either of those
    /// without understanding the implications — exposing this on the network without a
    /// bearer token means anyone on your LAN can drive your Editor.
    ///
    /// Lifecycle: started on assembly load via [InitializeOnLoad]. Stopped on assembly
    /// reload + on EditorApplication.quitting. Any in-flight requests during a domain reload
    /// are dropped — clients should poll /status and retry.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorBridge
    {
        private const string PrefKeyPort  = "UnityEditorBridge.Port";
        private const string PrefKeyToken = "UnityEditorBridge.AuthToken";
        private const string PrefKeyBind  = "UnityEditorBridge.BindAddress";
        private const int    DefaultPort  = 7787;
        private const string DefaultBind  = "localhost";

        private static HttpListener _listener;
        private static Thread _listenerThread;
        private static readonly ConcurrentQueue<Action> _mainThreadQueue = new();
        private static readonly List<LogEntry> _consoleLog = new();
        private static readonly object _consoleLock = new();
        private const int MaxConsoleEntries = 500;

        public static int    Port        { get; private set; }
        public static string BindAddress { get; private set; }
        public static string Url         => $"http://{BindAddress}:{Port}/";

        static EditorBridge()
        {
            Port        = EditorPrefs.GetInt    (PrefKeyPort, DefaultPort);
            BindAddress = EditorPrefs.GetString (PrefKeyBind, DefaultBind);

            Application.logMessageReceivedThreaded += OnLog;
            EditorApplication.update += PumpMainThreadQueue;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            Start();
        }

        // ── lifecycle ───────────────────────────────────────────────────────

        private static void Start()
        {
            if (_listener != null) return;

            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add(Url);
                _listener.Start();

                _listenerThread = new Thread(ListenLoop) { IsBackground = true, Name = "EditorBridge" };
                _listenerThread.Start();

                Debug.Log($"[EditorBridge] Listening on {Url} (PID {System.Diagnostics.Process.GetCurrentProcess().Id})");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EditorBridge] Failed to start HTTP listener on {Url}: {e.Message}. " +
                                 "Another instance may already own this port — change it under " +
                                 "Edit ▸ Project Settings ▸ Editor Bridge.");
                _listener = null;
            }
        }

        private static void Stop()
        {
            try { _listener?.Stop(); _listener?.Close(); } catch { }
            _listener = null;
        }

        // ── HTTP listener thread ────────────────────────────────────────────

        private static void ListenLoop()
        {
            while (_listener != null && _listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = _listener.GetContext(); }
                catch { return; }

                ThreadPool.QueueUserWorkItem(_ => HandleRequest(ctx));
            }
        }

        private static void HandleRequest(HttpListenerContext ctx)
        {
            try
            {
                if (!Authorize(ctx)) { Reply(ctx, Error("unauthorized"), 401); return; }

                string path = ctx.Request.Url.AbsolutePath.Trim('/').ToLowerInvariant();
                string method = ctx.Request.HttpMethod.ToUpperInvariant();
                string body = ReadBody(ctx.Request);

                string response = path switch
                {
                    "status"   when method == "GET"  => Status(),
                    "menu"     when method == "POST" => Menu(body),
                    "invoke"   when method == "POST" => Invoke(body),
                    "console"  when method == "GET"  => Console(ctx.Request.QueryString),
                    "refresh"  when method == "POST" => Refresh(),
                    "save-all" when method == "POST" => SaveAll(),
                    "scene"    when method == "GET"  => Scene(),
                    "play"     when method == "POST" => Play(),
                    "stop"     when method == "POST" => StopPlaymode(),
                    "" or "help" => Help(),
                    _ => Error($"Unknown endpoint: {method} /{path}")
                };

                Reply(ctx, response);
            }
            catch (Exception e)
            {
                try { Reply(ctx, Error(e.ToString()), 500); } catch { }
            }
        }

        private static bool Authorize(HttpListenerContext ctx)
        {
            string required = EditorPrefs.GetString(PrefKeyToken, "");
            if (string.IsNullOrEmpty(required)) return true;

            string header = ctx.Request.Headers["Authorization"];
            if (string.IsNullOrEmpty(header) || !header.StartsWith("Bearer "))
                return false;

            return string.Equals(header.Substring(7).Trim(), required, StringComparison.Ordinal);
        }

        private static string ReadBody(HttpListenerRequest req)
        {
            if (!req.HasEntityBody) return "{}";
            using var reader = new StreamReader(req.InputStream, req.ContentEncoding);
            return reader.ReadToEnd();
        }

        private static void Reply(HttpListenerContext ctx, string json, int status = 200)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            ctx.Response.ContentType = "application/json";
            ctx.Response.ContentEncoding = Encoding.UTF8;
            ctx.Response.ContentLength64 = bytes.Length;
            ctx.Response.StatusCode = status;
            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            ctx.Response.OutputStream.Close();
        }

        // ── main-thread marshalling ─────────────────────────────────────────

        private static void PumpMainThreadQueue()
        {
            while (_mainThreadQueue.TryDequeue(out var action))
            {
                try { action(); } catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static T RunOnMainThread<T>(Func<T> fn)
        {
            T result = default;
            Exception error = null;
            using var done = new ManualResetEventSlim(false);

            _mainThreadQueue.Enqueue(() =>
            {
                try { result = fn(); }
                catch (Exception e) { error = e; }
                finally { done.Set(); }
            });

            if (!done.Wait(TimeSpan.FromSeconds(30)))
                throw new TimeoutException("Main thread didn't process the request within 30s. " +
                                           "Editor may be busy compiling, importing, or in playmode transition.");

            if (error != null) throw error;
            return result;
        }

        // ── endpoint handlers ───────────────────────────────────────────────

        private static string Status() => RunOnMainThread(() =>
            JsonOk(new {
                ready = !EditorApplication.isCompiling && !EditorApplication.isPlayingOrWillChangePlaymode,
                isCompiling = EditorApplication.isCompiling,
                isPlaying = EditorApplication.isPlaying,
                isUpdating = EditorApplication.isUpdating,
                unityVersion = Application.unityVersion,
                projectName = Application.productName,
                pid = System.Diagnostics.Process.GetCurrentProcess().Id
            }));

        private static string Menu(string body)
        {
            var req = JsonUtility.FromJson<MenuRequest>(body);
            if (string.IsNullOrEmpty(req.path)) return Error("Body needs {path: \"Menu/Path\"}");
            return RunOnMainThread(() =>
            {
                bool ok = EditorApplication.ExecuteMenuItem(req.path);
                return JsonOk(new { menu = req.path, executed = ok });
            });
        }

        private static string Invoke(string body)
        {
            var req = JsonUtility.FromJson<InvokeRequest>(body);
            if (string.IsNullOrEmpty(req.type) || string.IsNullOrEmpty(req.method))
                return Error("Body needs {type: \"Namespace.Class\", method: \"StaticMethodName\"}");

            return RunOnMainThread(() =>
            {
                Type t = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType(req.type))
                    .FirstOrDefault(x => x != null);
                if (t == null) return Error($"Type not found: {req.type}");

                var m = t.GetMethod(req.method, BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic);
                if (m == null) return Error($"Static method not found: {req.type}.{req.method}");

                var result = m.Invoke(null, null);
                return JsonOk(new { type = req.type, method = req.method, result = result?.ToString() ?? "void" });
            });
        }

        private static string Console(System.Collections.Specialized.NameValueCollection query)
        {
            int limit = 50;
            if (int.TryParse(query["limit"], out var n)) limit = Math.Clamp(n, 1, MaxConsoleEntries);

            lock (_consoleLock)
            {
                var slice = _consoleLog.Skip(Math.Max(0, _consoleLog.Count - limit)).ToList();
                var sb = new StringBuilder();
                sb.Append("{\"ok\":true,\"entries\":[");
                for (int i = 0; i < slice.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"type\":\"").Append(slice[i].type).Append("\",\"message\":");
                    sb.Append(JsonString(slice[i].message)).Append("}");
                }
                sb.Append("]}");
                return sb.ToString();
            }
        }

        private static string Refresh() => RunOnMainThread(() =>
        {
            AssetDatabase.Refresh();
            return JsonOk(new { refreshed = true });
        });

        private static string SaveAll() => RunOnMainThread(() =>
        {
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            return JsonOk(new { saved = true });
        });

        private static string Scene() => RunOnMainThread(() =>
        {
            var s = EditorSceneManager.GetActiveScene();
            return JsonOk(new { name = s.name, path = s.path, isDirty = s.isDirty, rootCount = s.rootCount });
        });

        private static string Play() => RunOnMainThread(() =>
        {
            EditorApplication.EnterPlaymode();
            return JsonOk(new { entering = true });
        });

        private static string StopPlaymode() => RunOnMainThread(() =>
        {
            EditorApplication.ExitPlaymode();
            return JsonOk(new { exiting = true });
        });

        private static string Help() =>
            JsonOk(new {
                bridge = "cla-unity",
                version = "0.1.0",
                endpoints = new[] {
                    "GET  /status",
                    "POST /menu     {path}",
                    "POST /invoke   {type, method}",
                    "GET  /console?limit=50",
                    "POST /refresh",
                    "POST /save-all",
                    "GET  /scene",
                    "POST /play",
                    "POST /stop",
                }
            });

        // ── Console capture ────────────────────────────────────────────────

        private static void OnLog(string condition, string stack, LogType type)
        {
            lock (_consoleLock)
            {
                _consoleLog.Add(new LogEntry { type = type.ToString(), message = condition });
                if (_consoleLog.Count > MaxConsoleEntries)
                    _consoleLog.RemoveRange(0, _consoleLog.Count - MaxConsoleEntries);
            }
        }

        // ── helpers / DTOs ─────────────────────────────────────────────────

        [Serializable] private class MenuRequest   { public string path; }
        [Serializable] private class InvokeRequest { public string type; public string method; }
        private struct LogEntry { public string type; public string message; }

        private static string JsonOk(object payload)
            => "{\"ok\":true,\"data\":" + ToJson(payload) + "}";

        private static string Error(string msg)
            => $"{{\"ok\":false,\"error\":{JsonString(msg)}}}";

        private static string JsonString(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"':  sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n");  break;
                    case '\r': sb.Append("\\r");  break;
                    case '\t': sb.Append("\\t");  break;
                    default:
                        if (c < 0x20) sb.Append($"\\u{(int)c:X4}");
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static string ToJson(object obj)
        {
            if (obj == null) return "null";
            if (obj is bool b) return b ? "true" : "false";
            if (obj is string s) return JsonString(s);
            if (obj is int or long or float or double) return obj.ToString();
            if (obj is System.Collections.IEnumerable enumerable && obj is not string)
            {
                var items = new List<string>();
                foreach (var item in enumerable) items.Add(ToJson(item));
                return "[" + string.Join(",", items) + "]";
            }
            var props = obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
            var fields = obj.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);
            var members = new List<string>();
            foreach (var p in props)  members.Add(JsonString(p.Name) + ":" + ToJson(p.GetValue(obj)));
            foreach (var f in fields) members.Add(JsonString(f.Name) + ":" + ToJson(f.GetValue(obj)));
            return "{" + string.Join(",", members) + "}";
        }
    }
}
