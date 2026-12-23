using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace NetGuard
{
    /// <summary>
    /// Small thread-safe rolling file logger.
    /// </summary>
    public sealed class Logger
    {
        private readonly object _sync = new object();
        private readonly string _path;
        private readonly long _maxBytes;
        private readonly int _keepFiles;

        public bool Echo { get; set; }

        public Logger(string path, bool echo = false, long maxBytes = 2 * 1024 * 1024, int keepFiles = 3)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentNullException("path");
            }

            _path = path;
            _maxBytes = maxBytes;
            _keepFiles = keepFiles;
            Echo = echo;

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        public void Info(string message)
        {
            Write("INFO", message);
        }

        public void Warn(string message)
        {
            Write("WARN", message);
        }

        public void Error(string message)
        {
            Write("ERROR", message);
        }

        private void Write(string level, string message)
        {
            string line = string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}",
                DateTime.Now, level, message ?? string.Empty);

            lock (_sync)
            {
                try
                {
                    RotateIfNeeded();
                    File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                    // Logging must never break the service.
                }
            }

            if (Echo)
            {
                Console.WriteLine(line);
            }
        }

        private void RotateIfNeeded()
        {
            try
            {
                var info = new FileInfo(_path);
                if (!info.Exists || info.Length < _maxBytes)
                {
                    return;
                }

                for (int index = _keepFiles - 1; index >= 1; index--)
                {
                    string source = _path + "." + index.ToString(CultureInfo.InvariantCulture);
                    string target = _path + "." + (index + 1).ToString(CultureInfo.InvariantCulture);
                    if (File.Exists(source))
                    {
                        if (File.Exists(target))
                        {
                            File.Delete(target);
                        }

                        File.Move(source, target);
                    }
                }

                string first = _path + ".1";
                if (File.Exists(first))
                {
                    File.Delete(first);
                }

                File.Move(_path, first);
            }
            catch
            {
                // ignore rotation problems
            }
        }
    }
}
