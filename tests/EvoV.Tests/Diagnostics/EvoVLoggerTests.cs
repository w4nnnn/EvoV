using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Diagnostics;
using Xunit;

namespace EvoV.Tests.Diagnostics
{
    public sealed class EvoVLoggerTests
    {
        [Fact]
        public void Logger_RotatesLogFileWhenMaxSizeExceeded()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_logger_test_" + Guid.NewGuid().ToString("N"));
            string logPath = Path.Combine(tempDir, "evov.log");
            string prevPath = Path.Combine(tempDir, "evov.prev.log");

            try
            {
                // 1 KB max file size so rotation triggers after a handful of entries
                var logger = new EvoVLogger(logPath, debugEnabledProvider: () => false, maxFileSizeKb: 1);
                string payload = new string('A', 240);

                for (int i = 0; i < 6; i++)
                {
                    logger.Info("Test", $"entry-{i}-{payload}");
                }

                Assert.True(File.Exists(logPath));
                Assert.True(File.Exists(prevPath));

                string prevContent = File.ReadAllText(prevPath);
                string curContent = File.ReadAllText(logPath);
                Assert.Contains("entry-0-", prevContent);
                Assert.Contains("entry-5-", curContent);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void Logger_RespectsDebugToggleAndCapsRingBuffer()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_logger_buf_" + Guid.NewGuid().ToString("N"));
            string logPath = Path.Combine(tempDir, "evov.log");

            try
            {
                bool debugEnabled = false;
                var logger = new EvoVLogger(logPath, debugEnabledProvider: () => debugEnabled, maxFileSizeKb: 64);

                logger.Debug("Core", "hidden-debug");
                Assert.Empty(logger.GetRecentEntries(10));

                debugEnabled = true;
                for (int i = 0; i < 60; i++)
                {
                    logger.Debug("Core", $"msg-{i}");
                }

                IReadOnlyList<LogEntry> recent = logger.GetRecentEntries(100);
                Assert.Equal(50, recent.Count);
                Assert.Equal("msg-10", recent[0].Message);
                Assert.Equal("msg-59", recent[49].Message);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }
    }
}
