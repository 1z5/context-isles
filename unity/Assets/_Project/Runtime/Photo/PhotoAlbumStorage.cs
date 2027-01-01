using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ContextIsles.Runtime.Platform;
using UnityEngine;

namespace ContextIsles.Runtime.Photo
{
    /// <summary>
    /// Atomic PNG photo album storage under Application.persistentDataPath/Album/.
    /// Writes a lightweight dependency-free album_index.json so C2/C3 journals can index C1b photos
    /// honestly without fabricating story context.
    /// </summary>
    public sealed class PhotoAlbumStorage
    {
        private const string IndexFileName = "album_index.json";
        private string _overrideDirectory;

        public sealed class AlbumIndexEntry
        {
            public string PhotoId;
            public string FileName;
            public string TakenUtcIso;
            public string Mood;
            public string SceneTag;
        }

        public void OverrideAlbumDirectoryForTest(string directoryPath) => _overrideDirectory = directoryPath;

        public string ResolveAlbumDirectory()
        {
            if (!string.IsNullOrEmpty(_overrideDirectory)) return _overrideDirectory;
            return Path.Combine(Application.persistentDataPath, "Album");
        }

        public string ResolveIndexPath() => Path.Combine(ResolveAlbumDirectory(), IndexFileName);

        public string SavePng(Texture2D texture, string photoId, string moodTag = "Default", string sceneTag = "MainIsland")
        {
            if (texture == null) throw new ArgumentNullException(nameof(texture));
            string dir = ResolveAlbumDirectory();
            Directory.CreateDirectory(dir);

            string safeId = SanitizeToken(photoId, $"photo_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}");
            string fileName = safeId + ".png";
            string fullPath = Path.Combine(dir, fileName);
            string tmpPath = fullPath + ".tmp";

            byte[] pngBytes = texture.EncodeToPNG();
            if (pngBytes == null || pngBytes.Length == 0)
            {
                throw new InvalidOperationException("Failed to encode screenshot texture to PNG.");
            }

            File.WriteAllBytes(tmpPath, pngBytes);
            ReplaceFileAtomic(tmpPath, fullPath);

            var entry = new AlbumIndexEntry
            {
                PhotoId = safeId,
                FileName = fileName,
                TakenUtcIso = DateTime.UtcNow.ToString("o"),
                Mood = SanitizeToken(moodTag, "Default"),
                SceneTag = SanitizeToken(sceneTag, "MainIsland")
            };
            AppendIndexEntryAtomic(entry);
            WebGLPlatformBridge.DownloadPng(fileName, pngBytes);
            WebGLPlatformBridge.SyncPersistentStorage();
            return fullPath;
        }

        public List<string> ListIndexedPhotoIds()
        {
            var ids = new List<string>();
            string path = ResolveIndexPath();
            if (!File.Exists(path)) return ids;

            string json = File.ReadAllText(path, Encoding.UTF8);
            const string key = "\"photo_id\":\"";
            int cursor = 0;
            while (cursor < json.Length)
            {
                int idx = json.IndexOf(key, cursor, StringComparison.Ordinal);
                if (idx < 0) break;
                int start = idx + key.Length;
                int end = json.IndexOf('"', start);
                if (end < 0) break;
                ids.Add(json.Substring(start, end - start));
                cursor = end + 1;
            }

            return ids;
        }

        private void AppendIndexEntryAtomic(AlbumIndexEntry newEntry)
        {
            string indexPath = ResolveIndexPath();
            string existing = File.Exists(indexPath) ? File.ReadAllText(indexPath, Encoding.UTF8).Trim() : string.Empty;
            string serialized =
                "{\"photo_id\":\"" + EscapeJson(newEntry.PhotoId)
                + "\",\"file_name\":\"" + EscapeJson(newEntry.FileName)
                + "\",\"taken_utc_iso\":\"" + EscapeJson(newEntry.TakenUtcIso)
                + "\",\"mood\":\"" + EscapeJson(newEntry.Mood)
                + "\",\"scene_tag\":\"" + EscapeJson(newEntry.SceneTag) + "\"}";

            string updated;
            int closeBracket = existing.LastIndexOf(']');
            if (closeBracket > 0 && existing.Contains("\"photos\":["))
            {
                string prefix = existing.Substring(0, closeBracket).TrimEnd();
                bool hasItems = !prefix.EndsWith("[", StringComparison.Ordinal);
                updated = prefix + (hasItems ? "," : string.Empty) + serialized + "]}";
            }
            else
            {
                updated = "{\"version\":1,\"photos\":[" + serialized + "]}";
            }

            string tmp = indexPath + ".tmp";
            File.WriteAllText(tmp, updated, Encoding.UTF8);
            ReplaceFileAtomic(tmp, indexPath);
        }

        private static string SanitizeToken(string raw, string fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                {
                    sb.Append(c);
                }
            }

            string cleaned = sb.ToString();
            return string.IsNullOrEmpty(cleaned) ? fallback : cleaned;
        }

        private static string EscapeJson(string s)
            => string.IsNullOrEmpty(s) ? string.Empty : s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static void ReplaceFileAtomic(string tmpPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tmpPath, targetPath, null);
                }
                catch (Exception)
                {
                    // Emscripten / WebGL IDBFS and some filesystems do not support File.Replace.
                    File.Delete(targetPath);
                    File.Move(tmpPath, targetPath);
                }
            }
            else
            {
                File.Move(tmpPath, targetPath);
            }
        }
    }
}
