using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor.Forge
{
    /// <summary>
    /// Local HTTP JSON-RPC Bridge inside Unity Editor (http://127.0.0.1:17890/).
    /// Safely marshals external Python Agent requests onto Unity's main thread
    /// inside Undo-protected transactions.
    /// </summary>
    public static class ForgeBridgeServer
    {
        public const int DefaultPort = 17890;

        private sealed class PendingRequest
        {
            public string Path;
            public string Body;
            public string ResponseJson;
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
        }

        private static HttpListener listener;
        private static Thread listenerThread;
        private static volatile bool running;
        private static readonly ConcurrentQueue<PendingRequest> Queue = new ConcurrentQueue<PendingRequest>();

        public static bool IsRunning => running;

        [MenuItem("YanyunTools/Forge/Start Bridge Server (17890)", false, 501)]
        public static void StartServer()
        {
            if (running)
            {
                Debug.Log("[YanyunForge] Bridge Server already running on http://127.0.0.1:" + DefaultPort + "/");
                return;
            }

            try
            {
                listener = new HttpListener();
                listener.Prefixes.Add($"http://127.0.0.1:{DefaultPort}/");
                listener.Start();
                running = true;

                EditorApplication.update -= PumpMainThreadQueue;
                EditorApplication.update += PumpMainThreadQueue;
                AssemblyReloadEvents.beforeAssemblyReload -= StopServer;
                AssemblyReloadEvents.beforeAssemblyReload += StopServer;

                listenerThread = new Thread(ListenLoop) { IsBackground = true, Name = "YanyunForgeBridge" };
                listenerThread.Start();
                Debug.Log("[YanyunForge] Bridge Server started on http://127.0.0.1:" + DefaultPort + "/");
            }
            catch (Exception ex)
            {
                running = false;
                Debug.LogError("[YanyunForge] Failed to start Bridge Server: " + ex.Message);
            }
        }

        [MenuItem("YanyunTools/Forge/Stop Bridge Server", false, 502)]
        public static void StopServer()
        {
            if (!running) return;
            running = false;
            EditorApplication.update -= PumpMainThreadQueue;
            try { listener?.Stop(); listener?.Close(); } catch { }
            listener = null;
            Debug.Log("[YanyunForge] Bridge Server stopped.");
        }

        private static void ListenLoop()
        {
            while (running && listener != null && listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = listener.GetContext(); }
                catch { break; }

                string body = string.Empty;
                using (StreamReader sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                {
                    body = sr.ReadToEnd();
                }

                PendingRequest req = new PendingRequest
                {
                    Path = ctx.Request.Url.AbsolutePath,
                    Body = body
                };
                Queue.Enqueue(req);

                bool signaled = req.Done.Wait(TimeSpan.FromSeconds(25));
                string resp = signaled ? req.ResponseJson : "{\"ok\":false,\"error\":\"Unity main thread timeout\"}";

                byte[] bytes = Encoding.UTF8.GetBytes(resp);
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.ContentLength64 = bytes.Length;
                try
                {
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    ctx.Response.OutputStream.Close();
                }
                catch { }
            }
        }

        private static void PumpMainThreadQueue()
        {
            int processed = 0;
            while (processed < 8 && Queue.TryDequeue(out PendingRequest req))
            {
                processed++;
                try
                {
                    req.ResponseJson = DispatchOnMainThread(req.Path, req.Body);
                }
                catch (Exception ex)
                {
                    req.ResponseJson = "{\"ok\":false,\"error\":\"" + ForgeToolRegistry.Escape(ex.Message) + "\"}";
                }
                finally
                {
                    req.Done.Set();
                }
            }
        }

        [Serializable]
        private class ToolCallPayload
        {
            public string tool;
            public string payload;
        }

        private static string DispatchOnMainThread(string path, string body)
        {
            if (path.Equals("/health", StringComparison.OrdinalIgnoreCase))
            {
                return "{\"ok\":true,\"unityVersion\":\"" + Application.unityVersion + "\",\"isPlaying\":" + (EditorApplication.isPlaying ? "true" : "false") + "}";
            }
            if (path.Equals("/tools/list", StringComparison.OrdinalIgnoreCase))
            {
                return ForgeToolRegistry.ExportSchemaJson();
            }
            if (path.Equals("/scene/summary", StringComparison.OrdinalIgnoreCase))
            {
                return ToolSceneSummary();
            }
            if (path.Equals("/tools/call", StringComparison.OrdinalIgnoreCase))
            {
                ToolCallPayload call = JsonUtility.FromJson<ToolCallPayload>(body);
                if (call == null || string.IsNullOrEmpty(call.tool))
                {
                    return "{\"ok\":false,\"error\":\"Missing tool field\"}";
                }
                return ForgeToolRegistry.Invoke(call.tool, call.payload);
            }
            return "{\"ok\":false,\"error\":\"Unknown endpoint: " + ForgeToolRegistry.Escape(path) + "\"}";
        }

        [ForgeTool("scene.summary", "Export active scene object counts, POIs, NPCs, and active fault count.", "scene")]
        public static string ToolSceneSummary()
        {
            int total = 0, faultCount = 0;
            GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (GameObject go in all)
            {
                if (!go.scene.IsValid() || !go.scene.isLoaded) continue;
                if ((go.hideFlags & HideFlags.HideAndDontSave) != 0) continue;
                total++;
                if (go.name.StartsWith("ForgeFault_")) faultCount++;
            }

            POIAnchor[] pois = UnityEngine.Object.FindObjectsByType<POIAnchor>(FindObjectsSortMode.None);
            NpcBubbleActor[] npcs = UnityEngine.Object.FindObjectsByType<NpcBubbleActor>(FindObjectsSortMode.None);

            return "{\"ok\":true,\"totalObjects\":" + total +
                   ",\"poiCount\":" + pois.Length +
                   ",\"npcCount\":" + npcs.Length +
                   ",\"activeFaultObjects\":" + faultCount + "}";
        }
    }
}
