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
    /// Local HTTP JSON-RPC + Live 3D Viewport Bridge inside Unity Editor (http://127.0.0.1:17890/).
    /// Automatically starts when Unity Editor opens (non-batchmode) so the Web Workbench
    /// receives real-time 3D scene frames with zero manual setup.
    /// </summary>
    [InitializeOnLoad]
    public static class ForgeBridgeServer
    {
        public const int DefaultPort = 17890;
        private const float CampusMapScale = 1.8f;

        private sealed class PendingRequest
        {
            public string Path;
            public string Query;
            public string Body;
            public string ContentType = "application/json; charset=utf-8";
            public byte[] ResponseBytes;
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
        }

        private static HttpListener listener;
        private static Thread listenerThread;
        private static volatile bool running;
        private static readonly ConcurrentQueue<PendingRequest> Queue = new ConcurrentQueue<PendingRequest>();

        static ForgeBridgeServer()
        {
            if (!Application.isBatchMode)
            {
                EditorApplication.delayCall += () =>
                {
                    if (!running) StartServer();
                };
            }
        }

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
                    Query = ctx.Request.Url.Query ?? string.Empty,
                    Body = body
                };
                Queue.Enqueue(req);

                bool signaled = req.Done.Wait(TimeSpan.FromSeconds(25));
                byte[] bytes;
                string contentType;
                if (signaled && req.ResponseBytes != null)
                {
                    bytes = req.ResponseBytes;
                    contentType = req.ContentType;
                }
                else
                {
                    bytes = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Unity main thread timeout\"}");
                    contentType = "application/json; charset=utf-8";
                }

                ctx.Response.ContentType = contentType;
                ctx.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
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
                    DispatchOnMainThread(req);
                }
                catch (Exception ex)
                {
                    req.ContentType = "application/json; charset=utf-8";
                    req.ResponseBytes = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"" + ForgeToolRegistry.Escape(ex.Message) + "\"}");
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

        private static void DispatchOnMainThread(PendingRequest req)
        {
            string path = req.Path;
            if (path.Equals("/viewport.jpg", StringComparison.OrdinalIgnoreCase))
            {
                string view = GetQueryParam(req.Query, "view", "lake");
                int w = ClampInt(GetQueryParam(req.Query, "w", "1280"), 320, 1920, 1280);
                int h = ClampInt(GetQueryParam(req.Query, "h", "720"), 180, 1200, 720);
                byte[] jpg = RenderViewportJpeg(view, w, h);
                req.ContentType = "image/jpeg";
                req.ResponseBytes = jpg;
                return;
            }

            string json;
            if (path.Equals("/health", StringComparison.OrdinalIgnoreCase))
            {
                json = "{\"ok\":true,\"unityVersion\":\"" + Application.unityVersion + "\",\"isPlaying\":" + (EditorApplication.isPlaying ? "true" : "false") + "}";
            }
            else if (path.Equals("/tools/list", StringComparison.OrdinalIgnoreCase))
            {
                json = ForgeToolRegistry.ExportSchemaJson();
            }
            else if (path.Equals("/scene/summary", StringComparison.OrdinalIgnoreCase))
            {
                json = ToolSceneSummary();
            }
            else if (path.Equals("/tools/call", StringComparison.OrdinalIgnoreCase))
            {
                ToolCallPayload call = JsonUtility.FromJson<ToolCallPayload>(req.Body);
                if (call == null || string.IsNullOrEmpty(call.tool))
                {
                    json = "{\"ok\":false,\"error\":\"Missing tool field\"}";
                }
                else
                {
                    json = ForgeToolRegistry.Invoke(call.tool, call.payload);
                }
            }
            else
            {
                json = "{\"ok\":false,\"error\":\"Unknown endpoint: " + ForgeToolRegistry.Escape(path) + "\"}";
            }

            req.ContentType = "application/json; charset=utf-8";
            req.ResponseBytes = Encoding.UTF8.GetBytes(json);
        }

        public static byte[] RenderViewportJpeg(string view, int width, int height)
        {
            GameObject camGo = new GameObject("__ForgeLiveViewportCam");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            Camera cam = camGo.AddComponent<Camera>();
            cam.aspect = (float)width / height;
            cam.nearClipPlane = 0.4f;
            cam.farClipPlane = 1200f;
            cam.clearFlags = CameraClearFlags.Skybox;

            string mode = (view ?? "lake").ToLowerInvariant();
            if (mode == "sceneview" && SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
            {
                Camera svCam = SceneView.lastActiveSceneView.camera;
                cam.transform.position = svCam.transform.position;
                cam.transform.rotation = svCam.transform.rotation;
                cam.orthographic = svCam.orthographic;
                cam.orthographicSize = svCam.orthographicSize;
                cam.fieldOfView = svCam.fieldOfView;
            }
            else if (mode == "topdown")
            {
                cam.orthographic = true;
                cam.orthographicSize = 104f * CampusMapScale;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.84f, 0.88f, 0.87f, 1f);
                cam.transform.position = new Vector3(-3f * CampusMapScale, 240f, 117f * CampusMapScale);
                cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
            else if (mode == "lake")
            {
                // Close-up 3D waterfront view: Siyuan Lake (-114, 0, 69) looking north toward Bao Library (-114, 3.2, 93)
                cam.orthographic = false;
                cam.fieldOfView = 50f;
                Vector3 focus = new Vector3(-114f * CampusMapScale, 8f, 82f * CampusMapScale);
                cam.transform.position = new Vector3(-114f * CampusMapScale - 26f, 20f, 52f * CampusMapScale);
                cam.transform.LookAt(focus);
            }
            else if (mode == "mainlib")
            {
                // Close-up 3D view of Main Library (4, 6, 122) & East Lower Hall (2, 2, 92)
                cam.orthographic = false;
                cam.fieldOfView = 50f;
                Vector3 focus = new Vector3(4f * CampusMapScale, 14f, 118f * CampusMapScale);
                cam.transform.position = new Vector3(4f * CampusMapScale - 38f, 24f, 86f * CampusMapScale);
                cam.transform.LookAt(focus);
            }
            else if (mode == "plaza")
            {
                // Street-level 3D perspective near Siyuan Gate & West Campus avenue
                cam.orthographic = false;
                cam.fieldOfView = 56f;
                Vector3 focus = new Vector3(-114f * CampusMapScale, 7f, 65f * CampusMapScale);
                cam.transform.position = new Vector3(-116f * CampusMapScale + 12f, 9f, 34f * CampusMapScale);
                cam.transform.LookAt(focus);
            }
            else
            {
                // Isometric 3D aerial view spanning West & East Minhang Campus
                cam.orthographic = false;
                cam.fieldOfView = 46f;
                Vector3 center = new Vector3(-45f * CampusMapScale, 10f, 96f * CampusMapScale);
                cam.transform.position = center + new Vector3(-95f, 82f, -135f);
                cam.transform.LookAt(center);
            }

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture prev = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                return tex.EncodeToJPG(88);
            }
            finally
            {
                RenderTexture.active = prev;
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        private static string GetQueryParam(string query, string key, string fallback)
        {
            if (string.IsNullOrEmpty(query)) return fallback;
            string trimmed = query.StartsWith("?") ? query.Substring(1) : query;
            string[] pairs = trimmed.Split('&');
            foreach (string pair in pairs)
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                string k = Uri.UnescapeDataString(pair.Substring(0, eq));
                if (k.Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    return Uri.UnescapeDataString(pair.Substring(eq + 1));
                }
            }
            return fallback;
        }

        private static int ClampInt(string raw, int min, int max, int fallback)
        {
            if (!int.TryParse(raw, out int val)) return fallback;
            return Mathf.Clamp(val, min, max);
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
