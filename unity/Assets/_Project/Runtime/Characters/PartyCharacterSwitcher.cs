using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Allows switching between party characters (1 / 2 keys in M0) on the same player root,
    /// updating CharacterController height and respawning the visual + Humanoid Animator binding.
    /// </summary>
    [RequireComponent(typeof(CharacterAvatarSpawner))]
    public sealed class PartyCharacterSwitcher : MonoBehaviour
    {
        [SerializeField] private CharacterBaseSO[] _partyMembers = Array.Empty<CharacterBaseSO>();
        [SerializeField] private int _currentIndex;

        private CharacterAvatarSpawner _spawner;
        private CharacterController _controller;
        private bool _inputPaused;
        private int _resumeSuppressFrames;
        private bool _waitForDigitRelease;

        public void SetInputPaused(bool paused)
        {
            if (_inputPaused && !paused)
            {
                _resumeSuppressFrames = 2;
                _waitForDigitRelease = true;
            }

            _inputPaused = paused;
        }

        public int CurrentIndex => _currentIndex;
        public int PartyCount => _partyMembers != null ? _partyMembers.Length : 0;
        public CharacterBaseSO CurrentCharacter =>
            (_partyMembers != null && _currentIndex >= 0 && _currentIndex < _partyMembers.Length)
                ? _partyMembers[_currentIndex]
                : (_spawner != null ? _spawner.CharacterData : null);

        public event Action<int, CharacterBaseSO> CharacterSwitched;

#if UNITY_EDITOR
        public void ConfigureForEditor(CharacterBaseSO[] partyMembers, int initialIndex = 0)
        {
            _partyMembers = partyMembers ?? Array.Empty<CharacterBaseSO>();
            _currentIndex = Mathf.Clamp(initialIndex, 0, Mathf.Max(0, _partyMembers.Length - 1));
        }
#endif

        private void Awake()
        {
            _spawner = GetComponent<CharacterAvatarSpawner>();
            _controller = GetComponent<CharacterController>();
        }

        private void Update()
        {
            if (_inputPaused) return;
            if (_resumeSuppressFrames > 0)
            {
                _resumeSuppressFrames--;
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null || _partyMembers == null || _partyMembers.Length < 2)
            {
                return;
            }

            if (_waitForDigitRelease)
            {
                if (kb.digit1Key.isPressed || kb.digit2Key.isPressed || kb.digit3Key.isPressed) return;
                _waitForDigitRelease = false;
            }

            if (kb.digit1Key.wasPressedThisFrame)
            {
                SwitchToIndex(0);
            }
            else if (kb.digit2Key.wasPressedThisFrame)
            {
                SwitchToIndex(1);
            }
        }

        public bool SwitchToIndex(int index)
        {
            if (_partyMembers == null || index < 0 || index >= _partyMembers.Length)
            {
                return false;
            }

            CharacterBaseSO target = _partyMembers[index];
            if (target == null)
            {
                return false;
            }

            if (index == _currentIndex && _spawner != null && _spawner.CharacterData == target && _spawner.SpawnedInstance != null)
            {
                return false;
            }

            _currentIndex = index;

            if (_controller != null)
            {
                float height = Mathf.Max(0.8f, target.TargetHeightMeters);
                _controller.height = height;
                _controller.center = new Vector3(0f, height * 0.5f, 0f);
            }

            if (_spawner != null)
            {
                _spawner.SetCharacterAndRespawn(target);
            }

            CharacterSwitched?.Invoke(_currentIndex, target);
            return true;
        }
    }
}
