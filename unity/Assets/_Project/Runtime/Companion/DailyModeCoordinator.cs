using System;
using System.Collections.Generic;
using ContextIsles.Runtime.Characters;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Coordinates clean daily-world state vs optional Compute Tide combat handoff on MainIsland:
    /// - Keeps ComputeShards inactive and suppresses auto combat-return banners in daily mode.
    /// - Snapshots and restores daily resident positions, facing, reading pose, possession, and stroll state.
    /// - Blocks modal-confirm [F] presses from bleeding through to same-frame world interactions.
    /// </summary>
    public sealed class DailyModeCoordinator : MonoBehaviour
    {
        private readonly List<DailyResidentSnapshot> _savedSnapshots = new List<DailyResidentSnapshot>(4);

        private bool _isDailyMode = true;
        private string _savedPossessedCharacterId;
        private bool _savedStrollActive;
        private string _savedStrollingPartnerId;
        private int _modalDismissedFrame = -1;
        private bool _waitForInteractRelease;
        private bool _hasPendingRestore;

        // Loose callbacks wired by Task 2/3 components (keeps Task 1 independently compilable).
        private Func<IReadOnlyList<DailyResidentSnapshot>> _snapshotProvider;
        private Func<string> _possessedIdProvider;
        private Func<bool> _strollActiveProvider;
        private Func<string> _strollingPartnerIdProvider;
        private Action<bool> _dailyVisibilitySetter;
        private Action<IReadOnlyList<DailyResidentSnapshot>, string, bool, string> _restoreHandler;

        public bool IsDailyMode => _isDailyMode;
        public bool AreShardsActive => !_isDailyMode;
        public bool SuppressAutoCombatReturnBanner => true;
        public bool HasPendingRestore => _hasPendingRestore;
        public string SavedPossessedCharacterId => _savedPossessedCharacterId;
        public bool SavedStrollActive => _savedStrollActive;
        public string SavedStrollingPartnerId => _savedStrollingPartnerId;

        public event Action<bool> DailyModeChanged;

        public void BindDailyResidentHooks(
            Func<IReadOnlyList<DailyResidentSnapshot>> snapshotProvider,
            Func<string> possessedIdProvider,
            Func<bool> strollActiveProvider,
            Func<string> strollingPartnerIdProvider,
            Action<bool> dailyVisibilitySetter,
            Action<IReadOnlyList<DailyResidentSnapshot>, string, bool, string> restoreHandler)
        {
            _snapshotProvider = snapshotProvider;
            _possessedIdProvider = possessedIdProvider;
            _strollActiveProvider = strollActiveProvider;
            _strollingPartnerIdProvider = strollingPartnerIdProvider;
            _dailyVisibilitySetter = dailyVisibilitySetter;
            _restoreHandler = restoreHandler;
        }

        public void EnterDailyMode()
        {
            _isDailyMode = true;
            _hasPendingRestore = false;
            _savedSnapshots.Clear();
            _dailyVisibilitySetter?.Invoke(true);
            DailyModeChanged?.Invoke(true);
        }

        public void PrepareTideTransition(
            out string activeCharacterId,
            out Vector3 activePosition,
            out Quaternion activeRotation)
        {
            activeCharacterId = string.Empty;
            activePosition = Vector3.zero;
            activeRotation = Quaternion.identity;

            _savedSnapshots.Clear();
            if (_snapshotProvider != null)
            {
                IReadOnlyList<DailyResidentSnapshot> live = _snapshotProvider();
                if (live != null)
                {
                    for (int i = 0; i < live.Count; i++)
                    {
                        _savedSnapshots.Add(live[i]);
                    }
                }
            }

            _savedPossessedCharacterId = _possessedIdProvider != null ? _possessedIdProvider() : string.Empty;
            _savedStrollActive = _strollActiveProvider != null && _strollActiveProvider();
            _savedStrollingPartnerId = _strollingPartnerIdProvider != null ? _strollingPartnerIdProvider() : string.Empty;

            for (int i = 0; i < _savedSnapshots.Count; i++)
            {
                DailyResidentSnapshot snap = _savedSnapshots[i];
                if (string.Equals(snap.CharacterId, _savedPossessedCharacterId, StringComparison.Ordinal)
                    || (string.IsNullOrEmpty(activeCharacterId) && snap.Mode == CompanionBehaviorMode.PlayerControlled))
                {
                    activeCharacterId = snap.CharacterId;
                    activePosition = snap.Position;
                    activeRotation = snap.Rotation;
                    break;
                }
            }

            if (string.IsNullOrEmpty(activeCharacterId) && _savedSnapshots.Count > 0)
            {
                DailyResidentSnapshot first = _savedSnapshots[0];
                activeCharacterId = first.CharacterId;
                activePosition = first.Position;
                activeRotation = first.Rotation;
            }

            _hasPendingRestore = _savedSnapshots.Count > 0;
            _isDailyMode = false;
            _dailyVisibilitySetter?.Invoke(false);
            DailyModeChanged?.Invoke(false);
        }

        public void RestoreAfterTideReturn()
        {
            _isDailyMode = true;
            _dailyVisibilitySetter?.Invoke(true);

            if (_hasPendingRestore)
            {
                _restoreHandler?.Invoke(
                    _savedSnapshots,
                    _savedPossessedCharacterId,
                    _savedStrollActive,
                    _savedStrollingPartnerId);
            }

            _hasPendingRestore = false;
            DailyModeChanged?.Invoke(true);
        }

        public IReadOnlyList<DailyResidentSnapshot> CaptureSnapshot()
        {
            if (_snapshotProvider != null)
            {
                IReadOnlyList<DailyResidentSnapshot> live = _snapshotProvider();
                if (live != null) return live;
            }

            return _savedSnapshots;
        }

        public void MarkModalDismissedThisFrame(bool interactKeyCurrentlyHeld)
        {
            _modalDismissedFrame = Time.frameCount;
            _waitForInteractRelease = interactKeyCurrentlyHeld;
        }

        public bool ConsumeWorldInteractAllowed(bool interactKeyCurrentlyPressed)
        {
            if (Time.frameCount == _modalDismissedFrame)
            {
                if (interactKeyCurrentlyPressed) _waitForInteractRelease = true;
                return false;
            }

            if (_waitForInteractRelease)
            {
                if (interactKeyCurrentlyPressed) return false;
                _waitForInteractRelease = false;
                return false;
            }

            return true;
        }

        public bool IsInteractReleasePending => _waitForInteractRelease;
    }
}
