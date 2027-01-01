using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Extracts raw embedded JPEG/PNG image bytes directly from GLB 2.0 (.vrm) binary chunks
    /// with zero GPU dependency (100% safe under -nographics, zero gamma/blit artifacts),
    /// then imports them with compressed Standalone & WebGL TextureImporter settings.
    /// </summary>
    public static class VrmGlbTextureExtractor
    {
        private const uint GlbMagic = 0x46546C67u;      // "glTF"
        private const uint ChunkTypeJson = 0x4E4F534Au; // "JSON"
        private const uint ChunkTypeBin = 0x004E4942u;  // "BIN\0"

        [Serializable]
        private sealed class GlbRoot
        {
            public GlbImage[] images;
            public GlbBufferView[] bufferViews;
        }

        [Serializable]
        private sealed class GlbImage
        {
            public string name;
            public string mimeType;
            public int bufferView = -1;
        }

        [Serializable]
        private sealed class GlbBufferView
        {
            public int byteOffset;
            public int byteLength;
        }

        private readonly struct ExtractedImageEntry
        {
            public readonly byte[] Bytes;
            public readonly string Extension;

            public ExtractedImageEntry(byte[] bytes, string extension)
            {
                Bytes = bytes;
                Extension = extension;
            }
        }

        public static Texture2D ExtractAndImportCompressed(
            Texture2D vrmSubAsset,
            string texDir,
            bool isNormalMap,
            Dictionary<Texture, Texture2D> cache)
        {
            if (vrmSubAsset == null) return null;
            if (cache != null && cache.TryGetValue(vrmSubAsset, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            string vrmAssetPath = AssetDatabase.GetAssetPath(vrmSubAsset);
            if (string.IsNullOrEmpty(vrmAssetPath) || !vrmAssetPath.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase))
            {
                return vrmSubAsset;
            }

            string absVrmPath = Path.GetFullPath(vrmAssetPath);
            Dictionary<string, ExtractedImageEntry> imageMap = ReadGlbImages(absVrmPath);
            string requestedName = string.IsNullOrWhiteSpace(vrmSubAsset.name) ? "vrm_tex" : vrmSubAsset.name;
            if (!TryMatchImage(imageMap, requestedName, out ExtractedImageEntry entry))
            {
                throw new InvalidOperationException(
                    $"Could not match embedded VRM image '{requestedName}' inside '{vrmAssetPath}'. Available keys: {string.Join(", ", imageMap.Keys)}");
            }

            ValidateImageHeader(entry.Bytes, entry.Extension, requestedName, vrmAssetPath);

            string cleanName = SanitizeFileName(StripImageExtension(requestedName));
            string outAssetPath = $"{texDir}/{cleanName}{entry.Extension}";
            string absOutPath = Path.GetFullPath(outAssetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absOutPath));
            File.WriteAllBytes(absOutPath, entry.Bytes);

            AssetDatabase.ImportAsset(outAssetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(outAssetPath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"TextureImporter unavailable for extracted VRM texture '{outAssetPath}'.");
            }

            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !isNormalMap;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;

            TextureImporterPlatformSettings webglSettings = importer.GetPlatformTextureSettings("WebGL");
            webglSettings.name = "WebGL";
            webglSettings.overridden = true;
            webglSettings.maxTextureSize = 1024;
            webglSettings.textureCompression = TextureImporterCompression.Compressed;
            webglSettings.crunchedCompression = true;
            webglSettings.compressionQuality = 75;
            importer.SetPlatformTextureSettings(webglSettings);
            importer.SaveAndReimport();

            Texture2D imported = AssetDatabase.LoadAssetAtPath<Texture2D>(outAssetPath);
            if (imported == null)
            {
                throw new InvalidOperationException($"Failed to load imported texture '{outAssetPath}'.");
            }

            if (cache != null) cache[vrmSubAsset] = imported;
            Debug.Log($"[ContextIsles M3] Extracted raw GLB texture '{outAssetPath}' ({entry.Bytes.Length} B, normal={isNormalMap}).");
            return imported;
        }

        private static Dictionary<string, ExtractedImageEntry> ReadGlbImages(string absVrmPath)
        {
            byte[] fileBytes = File.ReadAllBytes(absVrmPath);
            if (fileBytes.Length < 20)
            {
                throw new InvalidOperationException($"Invalid GLB/VRM file (too small): '{absVrmPath}'.");
            }

            using (var ms = new MemoryStream(fileBytes, writable: false))
            using (var br = new BinaryReader(ms))
            {
                uint magic = br.ReadUInt32();
                uint version = br.ReadUInt32();
                uint totalLength = br.ReadUInt32();
                if (magic != GlbMagic || version != 2u || totalLength > fileBytes.Length)
                {
                    throw new InvalidOperationException($"Invalid GLB 2.0 header in '{absVrmPath}': magic=0x{magic:X8}, version={version}.");
                }

                string json = null;
                byte[] binChunk = null;
                while (ms.Position + 8 <= totalLength)
                {
                    uint chunkLength = br.ReadUInt32();
                    uint chunkType = br.ReadUInt32();
                    if (ms.Position + chunkLength > totalLength)
                    {
                        throw new InvalidOperationException($"Truncated GLB chunk in '{absVrmPath}'.");
                    }

                    byte[] chunkData = br.ReadBytes((int)chunkLength);
                    if (chunkType == ChunkTypeJson && json == null) json = Encoding.UTF8.GetString(chunkData);
                    else if (chunkType == ChunkTypeBin && binChunk == null) binChunk = chunkData;
                }

                if (string.IsNullOrEmpty(json) || binChunk == null)
                {
                    throw new InvalidOperationException($"Missing JSON or BIN chunk in '{absVrmPath}'.");
                }

                GlbRoot root = JsonUtility.FromJson<GlbRoot>(json);
                var result = new Dictionary<string, ExtractedImageEntry>(StringComparer.OrdinalIgnoreCase);
                if (root == null || root.images == null || root.bufferViews == null) return result;

                for (int i = 0; i < root.images.Length; i++)
                {
                    GlbImage img = root.images[i];
                    if (img == null || img.bufferView < 0 || img.bufferView >= root.bufferViews.Length) continue;

                    GlbBufferView bv = root.bufferViews[img.bufferView];
                    if (bv == null || bv.byteOffset < 0 || bv.byteLength <= 0 || bv.byteOffset + bv.byteLength > binChunk.Length)
                    {
                        throw new InvalidOperationException($"Out-of-bounds bufferView {img.bufferView} for image '{img.name}' in '{absVrmPath}'.");
                    }

                    string ext = ResolveExtension(img.mimeType, img.name);
                    var raw = new byte[bv.byteLength];
                    Buffer.BlockCopy(binChunk, bv.byteOffset, raw, 0, bv.byteLength);
                    var entry = new ExtractedImageEntry(raw, ext);

                    string rawKey = string.IsNullOrWhiteSpace(img.name) ? $"image_{i}" : img.name;
                    result[rawKey] = entry;
                    string strippedKey = StripImageExtension(rawKey);
                    if (!result.ContainsKey(strippedKey)) result[strippedKey] = entry;
                    string sanitizedKey = SanitizeFileName(strippedKey);
                    if (!result.ContainsKey(sanitizedKey)) result[sanitizedKey] = entry;
                }

                return result;
            }
        }

        private static bool TryMatchImage(Dictionary<string, ExtractedImageEntry> map, string requestedName, out ExtractedImageEntry entry)
        {
            if (map.TryGetValue(requestedName, out entry)) return true;
            string stripped = StripImageExtension(requestedName);
            if (map.TryGetValue(stripped, out entry)) return true;
            string sanitized = SanitizeFileName(stripped);
            if (map.TryGetValue(sanitized, out entry)) return true;
            entry = default;
            return false;
        }

        private static string ResolveExtension(string mimeType, string imageName)
        {
            if (string.Equals(mimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(mimeType, "image/jpg", StringComparison.OrdinalIgnoreCase))
            {
                return ".jpg";
            }

            if (string.Equals(mimeType, "image/png", StringComparison.OrdinalIgnoreCase))
            {
                return ".png";
            }

            if (!string.IsNullOrEmpty(imageName) && (imageName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || imageName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
            {
                return ".jpg";
            }

            return ".png";
        }

        private static void ValidateImageHeader(byte[] bytes, string ext, string imageName, string vrmPath)
        {
            if (string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase))
            {
                if (bytes.Length < 2 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                {
                    throw new InvalidOperationException($"Extracted JPEG '{imageName}' from '{vrmPath}' has invalid magic bytes.");
                }
            }
            else if (string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase))
            {
                if (bytes.Length < 4 || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47)
                {
                    throw new InvalidOperationException($"Extracted PNG '{imageName}' from '{vrmPath}' has invalid magic bytes.");
                }
            }
        }

        private static string StripImageExtension(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            string[] exts = { ".png", ".jpg", ".jpeg" };
            for (int i = 0; i < exts.Length; i++)
            {
                if (name.EndsWith(exts[i], StringComparison.OrdinalIgnoreCase))
                {
                    return name.Substring(0, name.Length - exts[i].Length);
                }
            }

            return name;
        }

        private static string SanitizeFileName(string raw)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            string s = string.IsNullOrEmpty(raw) ? "vrm_tex" : raw;
            for (int i = 0; i < bad.Length; i++) s = s.Replace(bad[i], '_');
            return s.Replace(' ', '_').Replace('/', '_').Replace('\\', '_');
        }
    }
}
