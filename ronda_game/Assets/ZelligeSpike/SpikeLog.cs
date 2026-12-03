using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Zellige.Spike
{
    /// <summary>
    /// U-2 spike result log: one JSON line per observation, mirrored to the Unity log with the
    /// "[U2]" prefix (so <c>adb logcat -s Unity</c> shows it on the device) and written to a file.
    /// Also records, for S8, the thread of every SDK callback.
    /// </summary>
    public static class SpikeLog
    {
        private static readonly List<string> Lines = new List<string>();
        public static int MainThreadId { get; private set; } = -1;
        public static int CallbacksOnMainThread { get; private set; }
        public static int CallbacksOffMainThread { get; private set; }
        public static readonly List<string> Failures = new List<string>();

        public static void Begin()
        {
            Lines.Clear();
            Failures.Clear();
            CallbacksOnMainThread = 0;
            CallbacksOffMainThread = 0;
            MainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        /// <summary>S8: called first thing in every SDK callback.</summary>
        public static void Callback(string where)
        {
            if (Thread.CurrentThread.ManagedThreadId == MainThreadId) CallbacksOnMainThread++;
            else
            {
                CallbacksOffMainThread++;
                Write("thread_violation", "where", where, "threadId", Thread.CurrentThread.ManagedThreadId);
            }
        }

        public static void Check(bool condition, string what)
        {
            Write(condition ? "check_pass" : "check_FAIL", "what", what);
            if (!condition) Failures.Add(what);
        }

        /// <summary>Writes a line: kind plus alternating key/value pairs.</summary>
        public static void Write(string kind, params object[] kv)
        {
            var sb = new StringBuilder();
            sb.Append("{\"t\":\"").Append(DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture))
              .Append("\",\"kind\":\"").Append(kind).Append('"');
            for (int i = 0; i + 1 < kv.Length; i += 2)
            {
                sb.Append(",\"").Append(kv[i]).Append("\":");
                object v = kv[i + 1];
                switch (v)
                {
                    case null: sb.Append("null"); break;
                    case bool b: sb.Append(b ? "true" : "false"); break;
                    case int _: case long _: case double _: case float _:
                        sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
                    default: sb.Append('"').Append(v.ToString().Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ")).Append('"'); break;
                }
            }
            sb.Append('}');
            string line = sb.ToString();
            Lines.Add(line);
            Debug.Log("[U2] " + line);
        }

        public static string Save(string directory, string name)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name);
            File.WriteAllLines(path, Lines);
            return path;
        }
    }
}
