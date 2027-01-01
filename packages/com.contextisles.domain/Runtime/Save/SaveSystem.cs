using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ContextIsles.Domain.Progression;

namespace ContextIsles.Domain.Save
{
    /// <summary>
    /// Versioned deterministic save schema (docs/04 §四.3): human-readable save.json storing
    /// crystals, permanent world-growth milestones, unique shard IDs, and settled expedition IDs.
    /// </summary>
    public sealed class SaveData
    {
        public const int CurrentSchemaVersion = 1;
        public const int UnknownSkillCastCount = -1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public int TotalCrystals { get; set; }
        public int TotalExpeditions { get; set; }
        public int TotalClears { get; set; }
        public bool BridgeRepaired { get; set; }
        public bool BossMonumentUnlocked { get; set; }
        public string LastOutcome { get; set; } = string.Empty;
        public int LastMaxSingleHit { get; set; }
        public int LastGoldenHandoffCount { get; set; }
        public int LastGoldInterruptCount { get; set; }
        public int LastTotalHandoffCount { get; set; }
        public int LastRunSkillCastCount { get; set; } = UnknownSkillCastCount;
        public string LastTopModId { get; set; } = string.Empty;
        public int LastTopModTriggerCount { get; set; }
        public int LastCrystalsAwarded { get; set; }
        public float LastClearSeconds { get; set; }
        public List<string> SettledExpeditionIds { get; set; } = new List<string>();
        public List<string> CollectedShardIds { get; set; } = new List<string>();
    }

    public enum SaveLoadStatus
    {
        CreatedNew = 0,
        LoadedOk = 1,
        UnsupportedFutureVersion = 2,
        CorruptedJson = 3,
        ReadError = 4
    }

    public sealed class SaveLoadResult
    {
        public SaveData Data { get; set; } = new SaveData();
        public SaveLoadStatus Status { get; set; } = SaveLoadStatus.CreatedNew;
        public int FoundSchemaVersion { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
        public bool IsWriteProtected =>
            Status == SaveLoadStatus.UnsupportedFutureVersion || Status == SaveLoadStatus.CorruptedJson;
    }

    /// <summary>
    /// Idempotent settlement + atomic JSON persistence (.tmp -> replace) with zero UnityEngine
    /// or external JSON package dependencies, identical across netstandard2.1 and .NET 11.
    /// </summary>
    public static class SaveService
    {
        public const int ShardCrystalReward = 15;

        public static bool TrySettleExpedition(
            SaveData data,
            ExpeditionSettlement settlement,
            int skillCastCount = SaveData.UnknownSkillCastCount)
        {
            if (data == null || settlement == null || string.IsNullOrWhiteSpace(settlement.ExpeditionId))
            {
                return false;
            }

            EnsureLists(data);
            for (int i = 0; i < data.SettledExpeditionIds.Count; i++)
            {
                if (string.Equals(data.SettledExpeditionIds[i], settlement.ExpeditionId, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            data.SettledExpeditionIds.Add(settlement.ExpeditionId);
            data.TotalExpeditions++;
            data.TotalCrystals += Math.Max(0, settlement.AwardedCrystals);
            if (settlement.Outcome == ExpeditionOutcome.Victory) data.TotalClears++;
            if (settlement.UnlockedBridge) data.BridgeRepaired = true;
            if (settlement.UnlockedBossMonument) data.BossMonumentUnlocked = true;

            data.LastOutcome = settlement.Outcome.ToString();
            data.LastMaxSingleHit = settlement.MaxSingleHit;
            data.LastGoldenHandoffCount = settlement.GoldenHandoffCount;
            data.LastGoldInterruptCount = settlement.GoldInterruptCount;
            data.LastTotalHandoffCount = settlement.TotalHandoffCount;
            data.LastRunSkillCastCount = skillCastCount < 0 ? SaveData.UnknownSkillCastCount : skillCastCount;
            data.LastTopModId = settlement.TopModId ?? string.Empty;
            data.LastTopModTriggerCount = settlement.TopModTriggerCount;
            data.LastCrystalsAwarded = settlement.AwardedCrystals;
            data.LastClearSeconds = settlement.ElapsedSeconds;
            return true;
        }

        public static bool TryCollectShard(SaveData data, string shardId)
        {
            if (data == null || string.IsNullOrWhiteSpace(shardId)) return false;

            EnsureLists(data);
            for (int i = 0; i < data.CollectedShardIds.Count; i++)
            {
                if (string.Equals(data.CollectedShardIds[i], shardId, StringComparison.Ordinal)) return false;
            }

            data.CollectedShardIds.Add(shardId);
            data.TotalCrystals += ShardCrystalReward;
            return true;
        }

        public static void SaveAtomic(string filePath, SaveData data)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Save path cannot be empty.", nameof(filePath));
            if (data == null) throw new ArgumentNullException(nameof(data));

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string tmpPath = filePath + ".tmp";
            string json = SerializeJson(data);
            File.WriteAllText(tmpPath, json, new UTF8Encoding(false));

            ReplaceFileSafe(tmpPath, filePath);
        }

        public static void ReplaceFileSafe(
            string tmpPath,
            string targetPath,
            Action<string, string> primaryReplace = null,
            Action<string, string> moveFile = null)
        {
            Action<string, string> replace = primaryReplace ?? ((src, dst) => File.Replace(src, dst, null));
            Action<string, string> move = moveFile ?? File.Move;

            if (!File.Exists(targetPath))
            {
                move(tmpPath, targetPath);
                return;
            }

            try
            {
                replace(tmpPath, targetPath);
            }
            catch (Exception)
            {
                // Zero-loss fallback for Emscripten / WebGL IDBFS where File.Replace can fail:
                // move existing target to .prev, move tmp into place, and restore .prev on failure.
                string prevPath = targetPath + ".prev";
                if (File.Exists(prevPath)) File.Delete(prevPath);
                move(targetPath, prevPath);
                try
                {
                    move(tmpPath, targetPath);
                }
                catch
                {
                    try
                    {
                        if (!File.Exists(targetPath) && File.Exists(prevPath)) File.Move(prevPath, targetPath);
                    }
                    catch
                    {
                        // Preserve .prev backup on disk if emergency restore also fails.
                    }

                    throw;
                }

                try { if (File.Exists(prevPath)) File.Delete(prevPath); } catch { }
            }
        }

        public static SaveData LoadOrCreate(string filePath) => LoadDetailed(filePath).Data;

        public static SaveLoadResult LoadDetailed(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return new SaveLoadResult { Data = new SaveData(), Status = SaveLoadStatus.CreatedNew };
            }

            string json;
            try
            {
                json = File.ReadAllText(filePath, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                return new SaveLoadResult
                {
                    Data = new SaveData(),
                    Status = SaveLoadStatus.ReadError,
                    ErrorMessage = ex.Message
                };
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                return new SaveLoadResult
                {
                    Data = new SaveData(),
                    Status = SaveLoadStatus.CorruptedJson,
                    ErrorMessage = "Save file is empty."
                };
            }

            try
            {
                var parser = new SimpleJsonReader(json);
                Dictionary<string, object> root = parser.ReadObject();
                if (root == null)
                {
                    return new SaveLoadResult
                    {
                        Data = new SaveData(),
                        Status = SaveLoadStatus.CorruptedJson,
                        ErrorMessage = "Root JSON value is not an object."
                    };
                }

                parser.EnsureEndOfInput();
                int version = ReadInt(root, "schema_version", -1);
                if (version > SaveData.CurrentSchemaVersion)
                {
                    return new SaveLoadResult
                    {
                        Data = new SaveData(),
                        Status = SaveLoadStatus.UnsupportedFutureVersion,
                        FoundSchemaVersion = version,
                        ErrorMessage = $"Unsupported save schema version {version} (current {SaveData.CurrentSchemaVersion})."
                    };
                }

                if (version < 1)
                {
                    return new SaveLoadResult
                    {
                        Data = new SaveData(),
                        Status = SaveLoadStatus.CorruptedJson,
                        FoundSchemaVersion = version,
                        ErrorMessage = $"Invalid save schema version {version}."
                    };
                }

                return new SaveLoadResult
                {
                    Data = ParseValidRoot(root, version),
                    Status = SaveLoadStatus.LoadedOk,
                    FoundSchemaVersion = version
                };
            }
            catch (Exception ex)
            {
                return new SaveLoadResult
                {
                    Data = new SaveData(),
                    Status = SaveLoadStatus.CorruptedJson,
                    ErrorMessage = ex.Message
                };
            }
        }

        public static string BackupFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return null;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string backupPath = $"{filePath}.bak.{stamp}";
            int suffix = 1;
            while (File.Exists(backupPath))
            {
                backupPath = $"{filePath}.bak.{stamp}_{suffix++}";
            }

            File.Copy(filePath, backupPath, overwrite: false);
            return backupPath;
        }

        public static string SerializeJson(SaveData data)
        {
            EnsureLists(data);
            var sb = new StringBuilder(512);
            sb.Append("{\n");
            AppendInt(sb, "schema_version", data.SchemaVersion, true);
            AppendInt(sb, "total_crystals", data.TotalCrystals, true);
            AppendInt(sb, "total_expeditions", data.TotalExpeditions, true);
            AppendInt(sb, "total_clears", data.TotalClears, true);
            AppendBool(sb, "bridge_repaired", data.BridgeRepaired, true);
            AppendBool(sb, "boss_monument_unlocked", data.BossMonumentUnlocked, true);
            AppendString(sb, "last_outcome", data.LastOutcome ?? string.Empty, true);
            AppendInt(sb, "last_max_single_hit", data.LastMaxSingleHit, true);
            AppendInt(sb, "last_golden_handoff_count", data.LastGoldenHandoffCount, true);
            AppendInt(sb, "last_gold_interrupt_count", data.LastGoldInterruptCount, true);
            AppendInt(sb, "last_total_handoff_count", data.LastTotalHandoffCount, true);
            AppendInt(sb, "last_run_skill_cast_count", data.LastRunSkillCastCount < 0 ? SaveData.UnknownSkillCastCount : data.LastRunSkillCastCount, true);
            AppendString(sb, "last_top_mod_id", data.LastTopModId ?? string.Empty, true);
            AppendInt(sb, "last_top_mod_trigger_count", data.LastTopModTriggerCount, true);
            AppendInt(sb, "last_crystals_awarded", data.LastCrystalsAwarded, true);
            AppendFloat(sb, "last_clear_seconds", data.LastClearSeconds, true);
            AppendStringArray(sb, "settled_expedition_ids", data.SettledExpeditionIds, true);
            AppendStringArray(sb, "collected_shard_ids", data.CollectedShardIds, false);
            sb.Append("}\n");
            return sb.ToString();
        }

        public static SaveData DeserializeJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new SaveData();

            var parser = new SimpleJsonReader(json);
            Dictionary<string, object> root = parser.ReadObject();
            if (root == null) return new SaveData();
            parser.EnsureEndOfInput();

            int version = ReadInt(root, "schema_version", -1);
            if (version < 1 || version > SaveData.CurrentSchemaVersion)
            {
                return new SaveData();
            }

            return ParseValidRoot(root, version);
        }

        private static SaveData ParseValidRoot(Dictionary<string, object> root, int version)
        {
            int rawSkillCasts = ReadInt(root, "last_run_skill_cast_count", SaveData.UnknownSkillCastCount);
            return new SaveData
            {
                SchemaVersion = version,
                TotalCrystals = Math.Max(0, ReadInt(root, "total_crystals", 0)),
                TotalExpeditions = Math.Max(0, ReadInt(root, "total_expeditions", 0)),
                TotalClears = Math.Max(0, ReadInt(root, "total_clears", 0)),
                BridgeRepaired = ReadBool(root, "bridge_repaired", false),
                BossMonumentUnlocked = ReadBool(root, "boss_monument_unlocked", false),
                LastOutcome = ReadString(root, "last_outcome", string.Empty),
                LastMaxSingleHit = Math.Max(0, ReadInt(root, "last_max_single_hit", 0)),
                LastGoldenHandoffCount = Math.Max(0, ReadInt(root, "last_golden_handoff_count", 0)),
                LastGoldInterruptCount = Math.Max(0, ReadInt(root, "last_gold_interrupt_count", 0)),
                LastTotalHandoffCount = Math.Max(0, ReadInt(root, "last_total_handoff_count", 0)),
                LastRunSkillCastCount = rawSkillCasts < 0 ? SaveData.UnknownSkillCastCount : rawSkillCasts,
                LastTopModId = ReadString(root, "last_top_mod_id", string.Empty),
                LastTopModTriggerCount = Math.Max(0, ReadInt(root, "last_top_mod_trigger_count", 0)),
                LastCrystalsAwarded = Math.Max(0, ReadInt(root, "last_crystals_awarded", 0)),
                LastClearSeconds = Math.Max(0f, ReadFloat(root, "last_clear_seconds", 0f)),
                SettledExpeditionIds = ReadStringList(root, "settled_expedition_ids"),
                CollectedShardIds = ReadStringList(root, "collected_shard_ids")
            };
        }

        private static void EnsureLists(SaveData data)
        {
            if (data.SettledExpeditionIds == null) data.SettledExpeditionIds = new List<string>();
            if (data.CollectedShardIds == null) data.CollectedShardIds = new List<string>();
        }

        private static void AppendInt(StringBuilder sb, string key, int value, bool comma)
            => sb.Append("  \"").Append(key).Append("\": ").Append(value.ToString(CultureInfo.InvariantCulture)).Append(comma ? ",\n" : "\n");

        private static void AppendFloat(StringBuilder sb, string key, float value, bool comma)
            => sb.Append("  \"").Append(key).Append("\": ").Append(value.ToString("0.###", CultureInfo.InvariantCulture)).Append(comma ? ",\n" : "\n");

        private static void AppendBool(StringBuilder sb, string key, bool value, bool comma)
            => sb.Append("  \"").Append(key).Append("\": ").Append(value ? "true" : "false").Append(comma ? ",\n" : "\n");

        private static void AppendString(StringBuilder sb, string key, string value, bool comma)
        {
            sb.Append("  \"").Append(key).Append("\": \"");
            AppendEscaped(sb, value);
            sb.Append(comma ? "\",\n" : "\"\n");
        }

        private static void AppendStringArray(StringBuilder sb, string key, List<string> values, bool comma)
        {
            sb.Append("  \"").Append(key).Append("\": [");
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"');
                AppendEscaped(sb, values[i] ?? string.Empty);
                sb.Append('"');
            }
            sb.Append(comma ? "],\n" : "]\n");
        }

        private static void AppendEscaped(StringBuilder sb, string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else sb.Append(c);
            }
        }

        private static int ReadInt(Dictionary<string, object> obj, string key, int fallback)
            => obj.TryGetValue(key, out object v) && v is double d ? (int)Math.Round(d) : fallback;

        private static float ReadFloat(Dictionary<string, object> obj, string key, float fallback)
            => obj.TryGetValue(key, out object v) && v is double d ? (float)d : fallback;

        private static bool ReadBool(Dictionary<string, object> obj, string key, bool fallback)
            => obj.TryGetValue(key, out object v) && v is bool b ? b : fallback;

        private static string ReadString(Dictionary<string, object> obj, string key, string fallback)
            => obj.TryGetValue(key, out object v) && v is string s ? s : fallback;

        private static List<string> ReadStringList(Dictionary<string, object> obj, string key)
        {
            var list = new List<string>();
            if (obj.TryGetValue(key, out object v) && v is List<object> arr)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    if (arr[i] is string s) list.Add(s);
                }
            }

            return list;
        }

        private sealed class SimpleJsonReader
        {
            private readonly string _src;
            private int _pos;

            public SimpleJsonReader(string src) => _src = src;

            public void EnsureEndOfInput()
            {
                SkipWs();
                if (_pos != _src.Length) throw new FormatException("Unexpected trailing tokens in JSON.");
            }

            public Dictionary<string, object> ReadObject()
            {
                SkipWs();
                if (_pos >= _src.Length || _src[_pos] != '{') throw new FormatException("Expected '{' at JSON root.");
                _pos++;
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == '}') { _pos++; return map; }

                while (_pos < _src.Length)
                {
                    SkipWs();
                    string key = ReadQuotedString();
                    SkipWs();
                    if (_pos >= _src.Length || _src[_pos] != ':') throw new FormatException("Expected ':' in JSON.");
                    _pos++;
                    object val = ReadValue();
                    map[key] = val;
                    SkipWs();
                    if (_pos < _src.Length && _src[_pos] == ',') { _pos++; continue; }
                    if (_pos < _src.Length && _src[_pos] == '}') { _pos++; return map; }
                    throw new FormatException("Expected ',' or '}' in JSON.");
                }

                throw new FormatException("Unterminated JSON object.");
            }

            private object ReadValue()
            {
                SkipWs();
                if (_pos >= _src.Length) throw new FormatException("Unexpected end of JSON.");
                char c = _src[_pos];
                if (c == '"') return ReadQuotedString();
                if (c == '{') return ReadObject();
                if (c == '[') return ReadArray();
                if (c == 't' && MatchLiteral("true")) return true;
                if (c == 'f' && MatchLiteral("false")) return false;
                if (c == 'n' && MatchLiteral("null")) return null;
                return ReadNumber();
            }

            private List<object> ReadArray()
            {
                _pos++;
                var arr = new List<object>();
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ']') { _pos++; return arr; }

                while (_pos < _src.Length)
                {
                    arr.Add(ReadValue());
                    SkipWs();
                    if (_pos < _src.Length && _src[_pos] == ',') { _pos++; continue; }
                    if (_pos < _src.Length && _src[_pos] == ']') { _pos++; return arr; }
                    throw new FormatException("Expected ',' or ']' in JSON array.");
                }

                throw new FormatException("Unterminated JSON array.");
            }

            private string ReadQuotedString()
            {
                if (_pos >= _src.Length || _src[_pos] != '"') throw new FormatException("Expected '\"'.");
                _pos++;
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && _pos < _src.Length)
                    {
                        char esc = _src[_pos++];
                        if (esc == 'n') sb.Append('\n');
                        else if (esc == 'r') sb.Append('\r');
                        else if (esc == 't') sb.Append('\t');
                        else sb.Append(esc);
                    }
                    else sb.Append(c);
                }

                throw new FormatException("Unterminated JSON string.");
            }

            private double ReadNumber()
            {
                int start = _pos;
                while (_pos < _src.Length && "0123456789+-.eE".IndexOf(_src[_pos]) >= 0) _pos++;
                string token = _src.Substring(start, _pos - start);
                return double.Parse(token, CultureInfo.InvariantCulture);
            }

            private bool MatchLiteral(string lit)
            {
                if (_pos + lit.Length > _src.Length) return false;
                for (int i = 0; i < lit.Length; i++)
                {
                    if (_src[_pos + i] != lit[i]) return false;
                }

                _pos += lit.Length;
                return true;
            }

            private void SkipWs()
            {
                while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos])) _pos++;
            }
        }
    }
}
