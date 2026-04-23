using UnityEditor;
using UnityEngine;

namespace UnityEditorBridge
{
    /// <summary>
    /// Settings panel under Edit ▸ Project Settings ▸ Editor Bridge.
    /// Stores port, bind address, and optional bearer token in EditorPrefs
    /// (per-machine, not per-project — keeps secrets out of source control).
    /// </summary>
    internal static class EditorBridgeSettings
    {
        private const string PrefKeyPort  = "UnityEditorBridge.Port";
        private const string PrefKeyToken = "UnityEditorBridge.AuthToken";
        private const string PrefKeyBind  = "UnityEditorBridge.BindAddress";

        [SettingsProvider]
        public static SettingsProvider CreateProvider()
        {
            return new SettingsProvider("Project/Editor Bridge", SettingsScope.Project)
            {
                label = "Editor Bridge",
                guiHandler = _ =>
                {
                    EditorGUILayout.HelpBox(
                        "HTTP bridge for external tools (AI agents, scripts) to drive the running Unity Editor.\n" +
                        "Settings stored per-machine in EditorPrefs.\n" +
                        "Restart the Editor for port/bind changes to take effect.",
                        MessageType.Info);

                    EditorGUILayout.Space();

                    int port = EditorPrefs.GetInt(PrefKeyPort, 7787);
                    int newPort = EditorGUILayout.IntField("Port", port);
                    if (newPort != port) EditorPrefs.SetInt(PrefKeyPort, newPort);

                    string bind = EditorPrefs.GetString(PrefKeyBind, "localhost");
                    string newBind = EditorGUILayout.TextField("Bind address", bind);
                    if (newBind != bind) EditorPrefs.SetString(PrefKeyBind, newBind);
                    EditorGUILayout.HelpBox(
                        "localhost (default) — only this machine can connect.\n" +
                        "0.0.0.0 — bind to all interfaces (LAN exposure). Set a bearer token below if you do this.",
                        MessageType.None);

                    EditorGUILayout.Space();

                    string token = EditorPrefs.GetString(PrefKeyToken, "");
                    string newToken = EditorGUILayout.PasswordField("Bearer token (optional)", token);
                    if (newToken != token) EditorPrefs.SetString(PrefKeyToken, newToken);
                    EditorGUILayout.HelpBox(
                        "Empty = no auth (fine for localhost-only).\n" +
                        "Required when bind is non-localhost — clients must send Authorization: Bearer <token>.",
                        MessageType.None);

                    EditorGUILayout.Space();

                    if (GUILayout.Button("Generate random token"))
                    {
                        string generated = System.Guid.NewGuid().ToString("N");
                        EditorPrefs.SetString(PrefKeyToken, generated);
                        Debug.Log($"[EditorBridge] Generated token: {generated}");
                    }

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Current bridge URL", $"http://{newBind}:{newPort}/");
                },
                keywords = new System.Collections.Generic.HashSet<string> { "bridge", "http", "ai", "agent", "rpc", "automation" }
            };
        }
    }
}
