using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Diagnostics;

namespace EvoV.Persistence
{
    /// <summary>
    /// Shared per-profile JSON sidecar store (<c>characters/&lt;profileId&gt;&lt;suffix&gt;</c>)
    /// with profile ID sanitization, atomic writes, corrupt-file quarantine, and safe deletion.
    /// </summary>
    internal sealed class ProfileSidecarStore<T> where T : class, new()
    {
        private readonly string _profilesDir;
        private readonly string _suffix;
        private readonly string _componentName;
        private readonly EvoVLogger _logger;
        private readonly bool _throwOnEmptyDir;
        private readonly bool _rethrowSaveErrors;
        private readonly bool _deleteBackupFile;
        private readonly HashSet<string> _readFailedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public ProfileSidecarStore(
            string profilesDir,
            string suffix,
            string componentName,
            EvoVLogger logger = null,
            bool throwOnEmptyDir = false,
            bool rethrowSaveErrors = false,
            bool deleteBackupFile = false)
        {
            if (throwOnEmptyDir && string.IsNullOrWhiteSpace(profilesDir))
            {
                throw new ArgumentException("Profiles directory cannot be empty.", nameof(profilesDir));
            }

            _profilesDir = profilesDir ?? string.Empty;
            _suffix = suffix ?? ".json";
            _componentName = string.IsNullOrWhiteSpace(componentName) ? "SidecarStore" : componentName;
            _logger = logger;
            _throwOnEmptyDir = throwOnEmptyDir;
            _rethrowSaveErrors = rethrowSaveErrors;
            _deleteBackupFile = deleteBackupFile;
        }

        public string GetPath(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return null;
            }

            string safe = ProfileStore.SanitizeProfileId(profileId);
            if (string.IsNullOrWhiteSpace(safe))
            {
                return null;
            }

            return Path.Combine(_profilesDir, safe + _suffix);
        }

        public T Load(string profileId, Action<T> normalize = null)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                if (!string.IsNullOrEmpty(path))
                {
                    _readFailedPaths.Remove(path);
                }

                T empty = new T();
                normalize?.Invoke(empty);
                return empty;
            }

            T loaded = AtomicFileStorage.TryLoadJson<T>(path, _logger, _componentName, out _, out bool readFailed);
            if (readFailed)
            {
                _readFailedPaths.Add(path);
                _logger?.Warn(_componentName, $"Read failed for sidecar '{path}'; blocking future saves until a clean load to prevent overwriting valid data.");
            }
            else
            {
                _readFailedPaths.Remove(path);
            }

            T result = loaded ?? new T();
            normalize?.Invoke(result);
            return result;
        }

        public void Save(string profileId, T data)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || data == null)
            {
                return;
            }

            if (_readFailedPaths.Contains(path))
            {
                _logger?.Warn(_componentName, $"Skipping save for sidecar '{path}' because the last load failed transiently.");
                return;
            }

            try
            {
                if (!string.IsNullOrEmpty(_profilesDir))
                {
                    Directory.CreateDirectory(_profilesDir);
                }

                AtomicFileStorage.WriteFileAtomic(path, JsonCodec.Serialize(data));
            }
            catch (Exception ex)
            {
                if (_rethrowSaveErrors)
                {
                    throw;
                }

                _logger?.Warn(_componentName, $"Failed to save sidecar '{_suffix}' for '{profileId}': {ex.Message}");
            }
        }

        public bool Delete(string profileId)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            _readFailedPaths.Remove(path);
            bool deleted = false;
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    deleted = true;
                }

                if (_deleteBackupFile)
                {
                    string backupPath = path + ".bak";
                    if (File.Exists(backupPath))
                    {
                        File.Delete(backupPath);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(_componentName, $"Failed to delete sidecar '{_suffix}' for '{profileId}': {ex.Message}");
            }

            return deleted;
        }
    }
}
