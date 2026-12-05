using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace EvoV.Core
{
    /// <summary>
    /// Snapshot of runtime timing and error diagnostics for a single <see cref="IEvoVModule"/>.
    /// </summary>
    public sealed class ModuleDiagnostics
    {
        public ModuleDiagnostics(string name, int errorCount, string lastError, long lastDurationMs)
        {
            Name = name ?? string.Empty;
            ErrorCount = errorCount;
            LastError = lastError ?? string.Empty;
            LastDurationMs = lastDurationMs;
        }

        public string Name { get; }
        public int ErrorCount { get; }
        public string LastError { get; }
        public long LastDurationMs { get; }
    }

    /// <summary>
    /// Deterministic interval-based module scheduler with per-module exception isolation and timing diagnostics.
    /// </summary>
    public sealed class TickScheduler
    {
        private sealed class ModuleEntry
        {
            public ModuleEntry(IEvoVModule module)
            {
                Module = module;
            }

            public IEvoVModule Module { get; }
            public bool HasRun { get; set; }
            public long LastRunMs { get; set; }
            public int ErrorCount { get; set; }
            public string LastError { get; set; } = string.Empty;
            public long LastDurationMs { get; set; }
        }

        private readonly List<ModuleEntry> _entries = new List<ModuleEntry>();
        private readonly Action<string, Exception> _onError;
        private readonly Stopwatch _stopwatch = new Stopwatch();

        public TickScheduler(Action<string, Exception> onError = null)
        {
            _onError = onError;
        }

        /// <summary>
        /// Registers a module to receive sandbox lifecycle notifications and scheduled updates.
        /// </summary>
        public void Register(IEvoVModule module)
        {
            if (module == null)
            {
                throw new ArgumentNullException(nameof(module));
            }

            _entries.Add(new ModuleEntry(module));
        }

        /// <summary>
        /// Notifies all registered modules that sandbox mode has started, isolating any exceptions.
        /// </summary>
        public void NotifySandboxEnter()
        {
            InvokeLifecycle(m => m.OnSandboxEnter(), resetSchedule: true);
        }

        /// <summary>
        /// Notifies all registered modules that sandbox mode is exiting, isolating any exceptions.
        /// </summary>
        public void NotifySandboxExit()
        {
            InvokeLifecycle(m => m.OnSandboxExit(), resetSchedule: true);
        }

        /// <summary>
        /// Advances all modules whose configured <see cref="IEvoVModule.IntervalMs"/> has elapsed as of <paramref name="nowMs"/>.
        /// </summary>
        public void Tick(long nowMs)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                ModuleEntry entry = _entries[i];
                if (!ShouldRun(entry, nowMs))
                {
                    continue;
                }

                // Mark schedule state before execution so a throwing module still respects its interval.
                entry.HasRun = true;
                entry.LastRunMs = nowMs;

                _stopwatch.Restart();
                try
                {
                    entry.Module.Update(nowMs);
                }
                catch (Exception ex)
                {
                    RecordError(entry, ex);
                }
                finally
                {
                    _stopwatch.Stop();
                    entry.LastDurationMs = _stopwatch.ElapsedMilliseconds;
                }
            }
        }

        /// <summary>
        /// Returns a snapshot of diagnostics for all registered modules in registration order.
        /// </summary>
        public IReadOnlyList<ModuleDiagnostics> GetDiagnostics()
        {
            var result = new List<ModuleDiagnostics>(_entries.Count);
            for (int i = 0; i < _entries.Count; i++)
            {
                ModuleEntry entry = _entries[i];
                result.Add(new ModuleDiagnostics(
                    GetModuleName(entry.Module),
                    entry.ErrorCount,
                    entry.LastError,
                    entry.LastDurationMs));
            }

            return result;
        }

        private static bool ShouldRun(ModuleEntry entry, long nowMs)
        {
            int intervalMs = entry.Module.IntervalMs;
            if (intervalMs <= 0 || !entry.HasRun)
            {
                return true;
            }

            // Treat clock wrap/reset as elapsed so modules cannot freeze if nowMs moves backwards.
            if (nowMs < entry.LastRunMs)
            {
                return true;
            }

            return nowMs - entry.LastRunMs >= intervalMs;
        }

        private void InvokeLifecycle(Action<IEvoVModule> callback, bool resetSchedule)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                ModuleEntry entry = _entries[i];
                if (resetSchedule)
                {
                    entry.HasRun = false;
                }

                try
                {
                    callback(entry.Module);
                }
                catch (Exception ex)
                {
                    RecordError(entry, ex);
                }
            }
        }

        private void RecordError(ModuleEntry entry, Exception ex)
        {
            string name = GetModuleName(entry.Module);
            entry.ErrorCount++;
            entry.LastError = string.IsNullOrEmpty(ex.Message) ? ex.GetType().Name : ex.Message;
            _onError?.Invoke(name, ex);
        }

        private static string GetModuleName(IEvoVModule module)
        {
            return module.Name ?? string.Empty;
        }
    }
}
