using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace EvoV.Diagnostics
{
    public enum LogLevel
    {
        Debug = 0,
        Info = 1,
        Warn = 2,
        Error = 3
    }

    public sealed class LogEntry
    {
        public LogEntry(DateTime timestampUtc, LogLevel level, string component, string message)
        {
            TimestampUtc = timestampUtc;
            Level = level;
            Component = component ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public DateTime TimestampUtc { get; }

        public LogLevel Level { get; }

        public string Component { get; }

        public string Message { get; }
    }

    /// <summary>
    /// Thread-safe, rotating file logger with a bounded in-memory ring buffer for the diagnostics overlay.
    /// </summary>
    public sealed class EvoVLogger
    {
        private const int MaxRingBufferEntries = 50;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly string _logFilePath;
        private readonly string _prevLogFilePath;
        private readonly string _logDirectory;
        private readonly Func<bool> _debugEnabledProvider;
        private readonly long _defaultMaxFileSizeBytes;
        private readonly Func<int> _maxFileSizeKbProvider;
        private readonly object _syncRoot = new object();
        private readonly Queue<LogEntry> _recentEntries = new Queue<LogEntry>(MaxRingBufferEntries);
        private bool _directoryEnsured;
        private long _currentFileBytes = -1;

        public EvoVLogger(
            string logFilePath,
            Func<bool> debugEnabledProvider = null,
            int maxFileSizeKb = 1024,
            Func<int> maxFileSizeKbProvider = null)
        {
            if (string.IsNullOrWhiteSpace(logFilePath))
            {
                throw new ArgumentException("Log file path cannot be empty.", nameof(logFilePath));
            }

            _logFilePath = logFilePath;
            _logDirectory = Path.GetDirectoryName(logFilePath) ?? string.Empty;
            string fileNameWithoutExt = Path.GetFileNameWithoutExtension(logFilePath);
            string extension = Path.GetExtension(logFilePath);
            _prevLogFilePath = Path.Combine(_logDirectory, fileNameWithoutExt + ".prev" + extension);

            _debugEnabledProvider = debugEnabledProvider;
            _defaultMaxFileSizeBytes = Math.Max(1, maxFileSizeKb) * 1024L;
            _maxFileSizeKbProvider = maxFileSizeKbProvider;
        }

        public void Debug(string component, string message)
        {
            if (!IsDebugEnabled())
            {
                return;
            }

            WriteEntry(LogLevel.Debug, component, message, null);
        }

        public void Info(string component, string message)
        {
            WriteEntry(LogLevel.Info, component, message, null);
        }

        public void Warn(string component, string message)
        {
            WriteEntry(LogLevel.Warn, component, message, null);
        }

        public void Error(string component, string message, Exception ex = null)
        {
            WriteEntry(LogLevel.Error, component, message, ex);
        }

        public IReadOnlyList<LogEntry> GetRecentEntries(int maxCount = 20)
        {
            if (maxCount <= 0)
            {
                return Array.Empty<LogEntry>();
            }

            lock (_syncRoot)
            {
                int count = _recentEntries.Count;
                if (count == 0)
                {
                    return Array.Empty<LogEntry>();
                }

                int take = Math.Min(maxCount, count);
                var all = _recentEntries.ToArray();
                var slice = new LogEntry[take];
                Array.Copy(all, count - take, slice, 0, take);
                return Array.AsReadOnly(slice);
            }
        }

        public string FormatDiagnosticsHeader()
        {
            int bufferedCount;
            lock (_syncRoot)
            {
                bufferedCount = _recentEntries.Count;
            }

            return string.Format(
                "EvoV Diagnostics | UTC={0:O} | CLR={1} | 64Bit={2} | OS={3} | Log={4} | BufferedEntries={5}",
                DateTime.UtcNow,
                Environment.Version,
                Environment.Is64BitProcess,
                Environment.OSVersion,
                _logFilePath,
                bufferedCount);
        }

        private bool IsDebugEnabled()
        {
            if (_debugEnabledProvider == null)
            {
                return false;
            }

            try
            {
                return _debugEnabledProvider();
            }
            catch
            {
                return false;
            }
        }

        private void WriteEntry(LogLevel level, string component, string message, Exception ex)
        {
            string safeComponent = string.IsNullOrWhiteSpace(component) ? "Core" : component;
            string safeMessage = message ?? string.Empty;
            if (ex != null)
            {
                safeMessage = string.IsNullOrEmpty(safeMessage)
                    ? ex.ToString()
                    : safeMessage + " | " + ex;
            }

            DateTime nowUtc = DateTime.UtcNow;
            var entry = new LogEntry(nowUtc, level, safeComponent, safeMessage);

            lock (_syncRoot)
            {
                if (_recentEntries.Count >= MaxRingBufferEntries)
                {
                    _recentEntries.Dequeue();
                }

                _recentEntries.Enqueue(entry);

                try
                {
                    if (!_directoryEnsured)
                    {
                        if (!string.IsNullOrEmpty(_logDirectory))
                        {
                            Directory.CreateDirectory(_logDirectory);
                        }

                        _directoryEnsured = true;
                    }

                    RotateIfNeeded();

                    string line = string.Format(
                        "[{0:yyyy-MM-dd HH:mm:ss.fff}Z] [{1}] [{2}] {3}{4}",
                        nowUtc,
                        level.ToString().ToUpperInvariant(),
                        safeComponent,
                        safeMessage,
                        Environment.NewLine);

                    File.AppendAllText(_logFilePath, line, Utf8NoBom);
                    _currentFileBytes += Utf8NoBom.GetByteCount(line);
                }
                catch
                {
                    // Swallow I/O exceptions so logging never crashes the game.
                }
            }
        }

        private long GetMaxFileSizeBytes()
        {
            if (_maxFileSizeKbProvider == null)
            {
                return _defaultMaxFileSizeBytes;
            }

            try
            {
                return Math.Max(1, _maxFileSizeKbProvider()) * 1024L;
            }
            catch
            {
                return _defaultMaxFileSizeBytes;
            }
        }

        private void RotateIfNeeded()
        {
            if (_currentFileBytes < 0)
            {
                _currentFileBytes = File.Exists(_logFilePath) ? new FileInfo(_logFilePath).Length : 0L;
            }

            if (_currentFileBytes < GetMaxFileSizeBytes())
            {
                return;
            }

            if (File.Exists(_logFilePath))
            {
                File.Copy(_logFilePath, _prevLogFilePath, overwrite: true);
                File.Delete(_logFilePath);
            }

            _currentFileBytes = 0L;
        }
    }
}
