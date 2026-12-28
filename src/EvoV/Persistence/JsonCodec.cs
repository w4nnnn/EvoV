using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using EvoV.Diagnostics;

namespace EvoV.Persistence
{
    /// <summary>
    /// Zero-dependency UTF-8 JSON serializer backed by DataContractJsonSerializer.
    /// </summary>
    public static class JsonCodec
    {
        internal static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static readonly DataContractJsonSerializerSettings SerializerSettings =
            new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            };

        private static readonly ConcurrentDictionary<Type, DataContractJsonSerializer> SerializerCache =
            new ConcurrentDictionary<Type, DataContractJsonSerializer>();

        private static DataContractJsonSerializer GetSerializer(Type type)
        {
            return SerializerCache.GetOrAdd(type, t => new DataContractJsonSerializer(t, SerializerSettings));
        }

        public static string Serialize<T>(T value)
        {
            DataContractJsonSerializer serializer = GetSerializer(typeof(T));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                return Utf8NoBom.GetString(stream.ToArray());
            }
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default(T);
            }

            byte[] bytes = Utf8NoBom.GetBytes(json);
            DataContractJsonSerializer serializer = GetSerializer(typeof(T));
            using (var stream = new MemoryStream(bytes))
            {
                object obj = serializer.ReadObject(stream);
                return obj is T typed ? typed : default(T);
            }
        }
    }

    internal static class AtomicFileStorage
    {
        public static void WriteFileAtomic(string path, string content)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = path + ".tmp";
            try
            {
                File.WriteAllText(tempPath, content ?? string.Empty, JsonCodec.Utf8NoBom);

                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tempPath, path, null, ignoreMetadataErrors: true);
                        return;
                    }
                    catch
                    {
                        // Fall back cleanly on Wine/Proton or restricted filesystems.
                    }
                }

                File.Copy(tempPath, path, overwrite: true);
                File.Delete(tempPath);
            }
            finally
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    // Best-effort temp file cleanup.
                }
            }
        }

        public static T TryLoadJson<T>(string path, EvoVLogger logger, string component, out bool wasCorrupt)
            where T : class
        {
            return TryLoadJson<T>(path, logger, component, out wasCorrupt, out _);
        }

        public static T TryLoadJson<T>(
            string path,
            EvoVLogger logger,
            string component,
            out bool wasCorrupt,
            out bool readFailed)
            where T : class
        {
            wasCorrupt = false;
            readFailed = false;
            if (!File.Exists(path))
            {
                return null;
            }

            // Read failures (file locks, I/O, permissions) must not quarantine or overwrite valid files.
            string json;
            try
            {
                json = File.ReadAllText(path, JsonCodec.Utf8NoBom);
            }
            catch (Exception ex)
            {
                readFailed = true;
                logger?.Warn(component, $"Failed to read '{path}': {ex.Message}");
                return null;
            }

            try
            {
                T loaded = JsonCodec.Deserialize<T>(json);
                if (loaded != null)
                {
                    return loaded;
                }

                QuarantineCorruptFile(path, logger, component, "Deserialized object was null or empty.");
                wasCorrupt = true;
                return null;
            }
            catch (Exception ex)
            {
                QuarantineCorruptFile(path, logger, component, ex.Message);
                wasCorrupt = true;
                return null;
            }
        }

        private static void QuarantineCorruptFile(string path, EvoVLogger logger, string component, string reason)
        {
            string timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
            string corruptPath = path + ".corrupt." + timestamp;

            try
            {
                if (File.Exists(corruptPath))
                {
                    corruptPath = path + ".corrupt." + timestamp + "." + Guid.NewGuid().ToString("N").Substring(0, 6);
                }

                if (File.Exists(path))
                {
                    File.Move(path, corruptPath);
                }

                logger?.Warn(component, string.Format("Quarantined corrupt file '{0}' to '{1}': {2}", path, corruptPath, reason));
            }
            catch (Exception ex)
            {
                logger?.Warn(component, string.Format("Failed to quarantine corrupt file '{0}': {1}", path, ex.Message));
            }
        }
    }
}
