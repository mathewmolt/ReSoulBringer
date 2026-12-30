// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Collections.Concurrent;
using System.Threading;

namespace Soulbringer.Play
{
    // Play log (not in the original): what happened while a person played, kept on the player's own computer, to help
    // find out what went wrong. docs/playlog.md.
    public interface IPlayLog
    {
        // kind: short event name ("level", "flag", "spell" ...); key: its subject (level dir, flag name, spell id);
        // detail: optional extra text. Must not throw.
        void Event(string kind, string key, string detail);
        // Called every game tick: lets a buffered sink flush on its own schedule.
        void Pump();
        void Flush();
    }

    // The process-wide sink. Null (nothing logged) unless the host installs one; tests capture events per thread.
    public static class PlayEvents
    {
        [ThreadStatic] static IPlayLog local;
        public static IPlayLog Global;

        public static IPlayLog Sink { get { return local ?? Global; } }

        // Routes this thread's events to `log` until the returned scope is disposed (tests).
        public static IDisposable Capture(IPlayLog log)
        {
            IPlayLog previous = local;
            local = log;
            return new Restore(previous);
        }

        sealed class Restore : IDisposable
        {
            readonly IPlayLog previous;
            public Restore(IPlayLog p) { previous = p; }
            public void Dispose() { local = previous; }
        }

        public static void Emit(string kind, string key = null, string detail = null)
        {
            IPlayLog s = Sink;
            if (s == null)
                return;
            try { s.Event(kind, key, detail); }
            catch (Exception) { }   // never into gameplay
        }

        public static void Pump()
        {
            IPlayLog s = Sink;
            if (s == null)
                return;
            try { s.Pump(); }
            catch (Exception) { }
        }

        // Exit: flushes and waits briefly for a background writer.
        public static void Close(int timeoutMs = 1000)
        {
            try
            {
                PlayLogWriter w = Sink as PlayLogWriter;
                if (w != null) w.Close(timeoutMs);
                else Flush();
            }
            catch (Exception) { }
        }

        public static void Flush()
        {
            IPlayLog s = Sink;
            if (s == null)
                return;
            try { s.Flush(); }
            catch (Exception) { }
        }
    }

    // Test sink: keeps every event in memory.
    public class MemoryPlayLog : IPlayLog
    {
        public List<string[]> Events = new List<string[]>();
        public void Event(string kind, string key, string detail) { Events.Add(new[] { kind, key, detail }); }
        public void Pump() { }
        public void Flush() { }

        public bool Has(string kind, string key = null)
        {
            foreach (string[] e in Events)
                if (e[0] == kind && (key == null || string.Equals(e[1], key, StringComparison.OrdinalIgnoreCase)))
                    return true;
            return false;
        }
    }

    // JSON-lines file sink: {"t":"2026-10-27T21:00:00","s":"<session>","e":"flag","k":"f_X","d":"..","n":2}.
    // Buffered (written at most every FlushSeconds, or at MaxBuffered lines, or on Flush), repeated identical
    // events within CoalesceSeconds are merged into one line with a count n, the file is rotated to <name>.1 at
    // MaxBytes (the older .1 moves to playlog-archive/), and any I/O error is swallowed. The disk work runs on a background thread (bounded queue).
    // (after MaxFailures the writer gives up for the session).
    public class PlayLogWriter : IPlayLog
    {
        public const string FileVariable = "SB_PLAYLOG_FILE";
        public const string SwitchVariable = "SB_PLAYLOG";
        public const string OptionKey = "playlog";
        public const string FileName = "playlog.jsonl";

        public string Path;
        public string Session;
        public double FlushSeconds = 20.0;
        public double CoalesceSeconds = 5.0;
        public int MaxBuffered = 500;
        public long MaxBytes = 4L * 1024 * 1024;
        public int MaxFailures = 5;
        public Func<DateTime> Clock = () => DateTime.Now;
        public int Failures;
        public int Writes;

        readonly List<Pending> buffer = new List<Pending>();

        class Pending
        {
            public DateTime Time, Last;
            public string Kind, Key, Detail;
            public int Count = 1;
        }

        public PlayLogWriter(string path, string session = null)
        {
            Path = path;
            Session = session ?? DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        }

        // playlog.jsonl in the PlayerFolder beside options.ini, or SB_PLAYLOG_FILE.
        public static string DefaultPath()
        {
            string env = Environment.GetEnvironmentVariable(FileVariable);
            if (!string.IsNullOrEmpty(env))
                return env;
            string options = Soulbringer.Ui.GameSettingsStore.DefaultPath();
            string dir = System.IO.Path.GetDirectoryName(options);
            return System.IO.Path.Combine(string.IsNullOrEmpty(dir) ? "." : dir, FileName);
        }

        // On unless SB_PLAYLOG=0/off/false, or options.ini has playlog=0 (env wins).
        public static bool Enabled(string optionsPath)
        {
            return Enabled(optionsPath, Environment.GetEnvironmentVariable(SwitchVariable));
        }

        public static bool Enabled(string optionsPath, string env)
        {
            if (!string.IsNullOrEmpty(env))
                return !IsOff(env);
            string v = Soulbringer.Ui.GameSettingsStore.ReadKey(optionsPath, OptionKey);
            return v == null || !IsOff(v);
        }

        static bool IsOff(string v)
        {
            v = v.Trim().ToLowerInvariant();
            return v == "0" || v == "off" || v == "false" || v == "no";
        }

        public bool Disabled { get { return Volatile.Read(ref Failures) >= MaxFailures; } }
        public int Dropped;                  // chunks dropped because the writer queue was full
        public int QueueCapacity = 32;       // pending chunks (each one flush's lines)

        readonly object gate = new object();
        BlockingCollection<string> queue;
        Thread worker;
        int pending;                         // chunks queued or being written (counted before the add, so Drain
                                             // never sees a taken chunk as done)

        public void Event(string kind, string key, string detail)
        {
            if (Disabled || string.IsNullOrEmpty(kind))
                return;
            DateTime now = Clock();
            bool full;
            lock (gate)
            {
                if (buffer.Count > 0)
                {
                    Pending last = buffer[buffer.Count - 1];
                    if (last.Kind == kind && last.Key == key && last.Detail == detail && (now - last.Last).TotalSeconds <= CoalesceSeconds)
                    {
                        last.Count++;
                        last.Last = now;
                        return;
                    }
                }
                buffer.Add(new Pending { Time = now, Last = now, Kind = kind, Key = key, Detail = detail });
                full = buffer.Count >= MaxBuffered;
            }
            if (full)
                Flush();
        }

        public void Pump()
        {
            bool due;
            lock (gate)
                due = buffer.Count > 0 && (Clock() - buffer[0].Time).TotalSeconds >= FlushSeconds;
            if (due)
                Flush();
        }

        // Formats the buffered events and hands them to the background writer; never touches the disk on the
        // calling (game) thread. A full queue drops the chunk (best effort).
        public void Flush()
        {
            string chunk;
            lock (gate)
            {
                if (buffer.Count == 0 || Disabled)
                    return;
                StringBuilder sb = new StringBuilder();
                foreach (Pending p in buffer)
                    sb.Append(Line(p)).Append('\n');
                buffer.Clear();
                chunk = sb.ToString();
                if (queue == null)
                {
                    queue = new BlockingCollection<string>(QueueCapacity);
                    worker = new Thread(Run) { IsBackground = true, Name = "playlog" };
                    worker.Start();
                }
                Interlocked.Increment(ref pending);
                if (queue.IsAddingCompleted || !queue.TryAdd(chunk))
                {
                    Interlocked.Decrement(ref pending);
                    Interlocked.Increment(ref Dropped);
                }
            }
        }

        // Waits (at most timeoutMs) until every queued chunk is written; true when idle.
        public bool Drain(int timeoutMs)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (queue != null && Volatile.Read(ref pending) != 0)
            {
                if (DateTime.UtcNow >= end)
                    return false;
                Thread.Sleep(5);
            }
            return true;
        }

        // Exit: flush, stop accepting, wait for the writer at most timeoutMs.
        public void Close(int timeoutMs)
        {
            Flush();
            Thread t;
            lock (gate)
            {
                if (queue == null)
                    return;
                queue.CompleteAdding();
                t = worker;
            }
            t.Join(timeoutMs);
        }

        void Run()
        {
            foreach (string chunk in queue.GetConsumingEnumerable())
            {
                if (!Disabled)
                    Write(chunk);
                Interlocked.Decrement(ref pending);
            }
        }

        void Write(string chunk)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                FileInfo fi = new FileInfo(Path);
                if (fi.Exists && fi.Length + chunk.Length > MaxBytes)
                {
                    // the previous .1 goes to the archive (never deleted: playtests are kept for analysis)
                    string old = Path + ".1";
                    if (File.Exists(old))
                        File.Move(old, ArchivePath(old), true);
                    File.Move(Path, old);
                }
                File.AppendAllText(Path, chunk);
                Interlocked.Increment(ref Writes);
            }
            catch (Exception)
            {
                Interlocked.Increment(ref Failures);
            }
        }

        public const string ArchiveDir = "playlog-archive";

        // <log dir>/playlog-archive/playlog-<last write time>.jsonl (a counter keeps names unique).
        string ArchivePath(string file)
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path)), ArchiveDir);
            Directory.CreateDirectory(dir);
            string stamp = File.GetLastWriteTime(file).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string name = System.IO.Path.Combine(dir, "playlog-" + stamp + ".jsonl");
            for (int i = 2; File.Exists(name); i++)
                name = System.IO.Path.Combine(dir, "playlog-" + stamp + "-" + i.ToString(CultureInfo.InvariantCulture) + ".jsonl");
            return name;
        }

        string Line(Pending p)
        {
            StringBuilder sb = new StringBuilder(96);
            sb.Append("{\"t\":\"").Append(p.Time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)).Append('"');
            sb.Append(",\"s\":").Append(Quote(Session));
            sb.Append(",\"e\":").Append(Quote(p.Kind));
            if (p.Key != null) sb.Append(",\"k\":").Append(Quote(p.Key));
            if (p.Detail != null) sb.Append(",\"d\":").Append(Quote(p.Detail));
            if (p.Count > 1) sb.Append(",\"n\":").Append(p.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
            return sb.ToString();
        }

        public static string Quote(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
