using System;
using System.IO;
using System.Runtime.Serialization;
using EvoV.Diagnostics;
using EvoV.Survival;

namespace EvoV.Persistence
{
    /// <summary>
    /// Crash-safe persistence for original Story Mode cash stats while Sandbox wallet isolation is active.
    /// </summary>
    public sealed class StoryCashBackupStore
    {
        private const string ComponentName = "StoryCashBackupStore";

        private readonly string _backupPath;
        private readonly EvoVLogger _logger;

        public StoryCashBackupStore(string backupPath, EvoVLogger logger = null)
        {
            if (string.IsNullOrWhiteSpace(backupPath))
            {
                throw new ArgumentException("Backup path cannot be empty.", nameof(backupPath));
            }

            _backupPath = backupPath;
            _logger = logger;
        }

        public StoryCashBackup Load()
        {
            return Load(out _);
        }

        public StoryCashBackup Load(out bool readFailed)
        {
            return AtomicFileStorage.TryLoadJson<StoryCashBackup>(_backupPath, _logger, ComponentName, out _, out readFailed);
        }

        public void Save(StoryCashBackup backup)
        {
            if (backup == null)
            {
                throw new ArgumentNullException(nameof(backup));
            }

            AtomicFileStorage.WriteFileAtomic(_backupPath, JsonCodec.Serialize(backup));
        }

        public void Delete()
        {
            try
            {
                if (File.Exists(_backupPath))
                {
                    File.Delete(_backupPath);
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ComponentName, $"Failed to delete Story cash backup '{_backupPath}': {ex.Message}");
            }
        }
    }
}
