using System;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using ContextIsles.Runtime.Platform;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// Plain C# coordinator owned by MainIslandExpeditionController handling disk save lifecycle,
    /// schema/corrupt-file write protection, non-overwriting backups, and settlement retry state.
    /// </summary>
    internal sealed class MainIslandSaveCoordinator
    {
        private SaveData _saveData = new SaveData();
        private string _saveFilePath = string.Empty;
        private bool _writeProtected;
        private string _warningBanner = string.Empty;
        private string _lastError = string.Empty;
        private bool _hasUnsavedSettlement;
        private bool _hasUnsavedWorldChanges;

        public SaveData Data => _saveData;
        public bool IsWriteProtected => _writeProtected;
        public string WarningBanner => _warningBanner;
        public string LastError => _lastError;
        public bool HasUnsavedSettlement => _hasUnsavedSettlement;
        public bool HasPendingUnsavedProgress => _hasUnsavedSettlement || _hasUnsavedWorldChanges;
        public bool CanRetrySave => HasPendingUnsavedProgress && !_writeProtected;

        public void SetSavePathAndLoad(string path)
        {
            _saveFilePath = path ?? string.Empty;
            LoadFromDisk();
        }

        public void LoadFromDisk()
        {
            SaveLoadResult result = SaveService.LoadDetailed(_saveFilePath);
            _saveData = result.Data;
            _writeProtected = result.IsWriteProtected;
            _lastError = string.Empty;
            _hasUnsavedSettlement = false;
            _hasUnsavedWorldChanges = false;

            if (result.Status == SaveLoadStatus.UnsupportedFutureVersion)
            {
                _warningBanner = $"检测到更高版本存档 (v{result.FoundSchemaVersion})，已开启写保护避免覆盖原档";
            }
            else if (result.Status == SaveLoadStatus.CorruptedJson)
            {
                _warningBanner = "检测到损坏存档文件，已保留原文件并开启写保护";
            }
            else
            {
                _warningBanner = string.Empty;
            }
        }

        public bool TryPersist(out string error)
        {
            if (_writeProtected)
            {
                error = string.IsNullOrEmpty(_warningBanner) ? "存档当前处于写保护状态" : _warningBanner;
                return false;
            }

            try
            {
                SaveService.SaveAtomic(_saveFilePath, _saveData);
                WebGLPlatformBridge.SyncPersistentStorage();
                error = string.Empty;
                _lastError = string.Empty;
                _hasUnsavedSettlement = false;
                _hasUnsavedWorldChanges = false;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool TryPersistWorldChange(out string error)
        {
            if (TryPersist(out error)) return true;
            _lastError = error;
            _hasUnsavedWorldChanges = true;
            return false;
        }

        public bool TrySettleAndPersist(ExpeditionSettlement settlement, out string error, int skillCastCount = 0)
        {
            SaveService.TrySettleExpedition(_saveData, settlement, skillCastCount);
            if (TryPersist(out error)) return true;

            _lastError = error;
            _hasUnsavedSettlement = true;
            return false;
        }

        public bool RetryPersistSettlement(out string error)
        {
            if (TryPersist(out error)) return true;

            _lastError = error;
            if (!_hasUnsavedWorldChanges) _hasUnsavedSettlement = true;
            return false;
        }

        public bool BackupAndReset(out string error)
        {
            try
            {
                SaveService.BackupFile(_saveFilePath);
                _writeProtected = false;
                _warningBanner = string.Empty;
                _lastError = string.Empty;
                _hasUnsavedSettlement = false;
                _hasUnsavedWorldChanges = false;
                if (!TryPersist(out error))
                {
                    _lastError = error;
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                _lastError = error;
                return false;
            }
        }
    }
}
