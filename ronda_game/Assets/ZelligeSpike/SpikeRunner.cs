using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Zellige.Spike
{
    /// <summary>
    /// U-2 spike entry point, the only component of U2Spike.unity. Same code in the Editor and on the device.
    /// Reads <see cref="SpikeConfig"/> from &lt;dataDir&gt;/config.json (Editor: &lt;project&gt;/Temp/u2spike,
    /// device: persistentDataPath/u2spike); without one, the Editor waits for a button and the device runs the
    /// default scenarios. Writes results to &lt;dataDir&gt;/out and to the Unity log ("[U2]" prefix).
    /// </summary>
    public sealed class SpikeRunner : MonoBehaviour
    {
        [Tooltip("Raw server frames recorded by the spike (S4); assigned by the spike scene builder.")]
        [SerializeField] private TextAsset[] fixtures = Array.Empty<TextAsset>();

        private string status = "idle";
        private bool running;

        public static string DataDir => Application.isEditor
            ? Path.Combine(Directory.GetCurrentDirectory(), "Temp", "u2spike")
            : Path.Combine(Application.persistentDataPath, "u2spike");

        private void Start()
        {
            Application.runInBackground = true;
            string configPath = Path.Combine(DataDir, "config.json");
            if (File.Exists(configPath))
            {
                var cfg = JsonUtility.FromJson<SpikeConfig>(File.ReadAllText(configPath));
                _ = Run(cfg);
            }
            else if (!Application.isEditor)
            {
                _ = Run(new SpikeConfig());
            }
        }

        public async Task Run(SpikeConfig cfg)
        {
            if (running) return;
            running = true;
            string outDir = Path.Combine(DataDir, "out");
            SpikeLog.Begin();
            SpikeLog.Write("run_start", "platform", Application.platform.ToString(), "unity", Application.unityVersion,
                "scripting", IsIl2Cpp() ? "IL2CPP" : "Mono", "server", cfg.serverUrl, "scenarios", string.Join(",", cfg.scenarios),
                "reconnectionEnabled", cfg.reconnectionEnabled);
            var scenarios = new SpikeScenarios(cfg, outDir);
            foreach (string name in cfg.scenarios)
            {
                status = "running " + name;
                SpikeLog.Write("scenario_start", "name", name);
                try
                {
                    switch (name)
                    {
                        case "identity": await scenarios.Identity(); break;
                        case "errors": await scenarios.ErrorCodes(); break;
                        case "fixtures": SpikeScenarios.FixtureDigests(fixtures.Select(f => (f.name, f.bytes))); break;
                        case "match": await scenarios.RoomSession(SpikeScenarios.Behaviour.Play, "match"); break;
                        case "ready_never": await scenarios.RoomSession(SpikeScenarios.Behaviour.NeverReady, "ready_never"); break;
                        case "send_unknown": await scenarios.RoomSession(SpikeScenarios.Behaviour.SendUnknown, "send_unknown"); break;
                        case "stay_waiting": await scenarios.RoomSession(SpikeScenarios.Behaviour.StayWaiting, "stay_waiting"); break;
                        default: SpikeLog.Check(false, "unknown scenario " + name); break;
                    }
                }
                catch (Exception e)
                {
                    SpikeLog.Check(false, name + " threw " + e.GetType().Name + ": " + e.Message);
                    Debug.LogException(e);
                }
                SpikeLog.Write("scenario_end", "name", name);
            }
            SpikeLog.Write("thread_summary", "onMain", SpikeLog.CallbacksOnMainThread, "offMain", SpikeLog.CallbacksOffMainThread);
            SpikeLog.Check(SpikeLog.CallbacksOffMainThread == 0 && SpikeLog.CallbacksOnMainThread > 0 || !cfg.scenarios.Any(s => s != "fixtures" && s != "identity" && s != "errors"),
                "every SDK callback ran on the Unity main thread");
            string verdict = SpikeLog.Failures.Count == 0 ? "PASS" : "FAIL(" + SpikeLog.Failures.Count + ")";
            SpikeLog.Write("run_end", "verdict", verdict, "failures", string.Join(" | ", SpikeLog.Failures));
            string file = SpikeLog.Save(outDir, "result-" + string.Join("+", cfg.scenarios) + "-" + DateTime.UtcNow.ToString("HHmmss") + ".jsonl");
            Debug.Log("[U2] DONE " + verdict + " " + file);
            status = "done: " + verdict;
            running = false;
        }

        private static bool IsIl2Cpp()
        {
#if ENABLE_IL2CPP
            return true;
#else
            return false;
#endif
        }

        private void OnGUI()
        {
            GUI.matrix = Matrix4x4.Scale(Vector3.one * Mathf.Max(1f, Screen.height / 540f));
            GUILayout.Label("Zellige U-2 SDK spike — " + status);
            if (running) return;
            foreach (string s in new[] { "identity", "errors", "fixtures", "match", "ready_never", "send_unknown", "stay_waiting" })
            {
                if (GUILayout.Button(s, GUILayout.Width(220))) _ = Run(new SpikeConfig { scenarios = new[] { s } });
            }
        }
    }
}
