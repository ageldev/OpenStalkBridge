using System;
using System.Collections.Concurrent;
using System.IO;

namespace OpenStalkBridge
{
    /// <summary>Thread-safe log. UI drains <see cref="Pending"/>; also mirrors to a rolling file.</summary>
    public static class Log
    {
        public static readonly ConcurrentQueue<string> Pending = new ConcurrentQueue<string>();
        private static readonly object FileLock = new object();
        private static string? _file;

        public static void Write(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg;
            Pending.Enqueue(line);
            try
            {
                lock (FileLock)
                {
                    if (_file == null)
                    {
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenStalkBridge");
                        Directory.CreateDirectory(dir);
                        _file = Path.Combine(dir, "openstalk.log");
                        if (File.Exists(_file) && new FileInfo(_file).Length > 2_000_000)
                            File.Delete(_file);
                    }
                    // FileShare.ReadWrite: never collide with an editor/viewer that has the log open
                    using var fs = new FileStream(_file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    using var sw = new StreamWriter(fs);
                    sw.WriteLine(line);
                }
            }
            catch
            {
                // logging must never break the bridge
            }
        }
    }
}
