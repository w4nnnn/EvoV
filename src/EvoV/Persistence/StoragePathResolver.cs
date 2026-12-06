using System;
using System.IO;

namespace EvoV.Persistence
{
    /// <summary>
    /// Resolves the runtime EvoV data directory inside the actual SHVDNE scripts folder rather than shadow-copy cache.
    /// </summary>
    public static class StoragePathResolver
    {
        private const string DataFolderName = "EvoV";

        public static string ResolveStorageRoot(string baseDirectory, string assemblyLocation)
        {
            if (!string.IsNullOrWhiteSpace(baseDirectory))
            {
                string trimmedBase = baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.IsNullOrEmpty(trimmedBase))
                {
                    return Path.Combine(baseDirectory, DataFolderName);
                }
            }

            string assemblyDir = !string.IsNullOrWhiteSpace(assemblyLocation)
                ? Path.GetDirectoryName(assemblyLocation)
                : null;

            string fallbackRoot = !string.IsNullOrEmpty(assemblyDir)
                ? assemblyDir
                : "scripts";

            return Path.Combine(fallbackRoot, DataFolderName);
        }
    }
}
