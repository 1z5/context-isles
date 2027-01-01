using System;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace ContextIsles.Runtime.Photo
{
    /// <summary>
    /// Phase C1b Free Observe mode ([V]), mood preview cycling ([T]), clean HUD hiding ([H]),
    /// and HUD-free PNG photography ([P]) backed by atomic PhotoAlbumStorage.
    /// Preserves stroll companionship and exits cleanly back to the player or any [1]/[2] character.
    /// </summary>
    public sealed class FreeObservePhotoController : MonoBehaviour
    {
        private const float BaseFlySpeed = 4.5f;
        private const float FastFlySpeed = 8.5f;
        private const float SlowFlySpeed = 1.8f;
        private const float LookSensitivity = 0.14f;
        private const float MinFov = 28f;
        private const float MaxFov = 65f;
        private const float DefaultFov = 55f;
        private const float FlashDuration = 0.18f;
        private const float ToastDuration = 2.2f;

        [SerializeField] private DailyPossessionController _possession;
        [SerializeField] private DailyModeCoordinator _dailyCoordinator;
        [SerializeField] private MainIslandExpeditionController _expedition;
        [SerializeField] private SimpleOrbitCameraRig _cameraRig;
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private IslandAtmosphereController _atmosphere;
        [SerializeField] private IslandAudioDirector _audioDirector;

        private readonly PhotoAlbumStorage _albumStorage = new PhotoAlbumStorage();
        private bool _isActive;
        private bool _isHudHidden;
        private float _yaw;
        private float _pitch;
        private float _fov = DefaultFov;
        private float _baseFov = DefaultFov;
        private float _flashRemaining;
        private float _toastRemaining;
        private PhotoMoodPreview _currentMood = PhotoMoodPreview.Default;

        public bool IsActive => _isActive;
        public bool IsHudHidden => _isHudHidden;
        public PhotoMoodPreview CurrentMood => _currentMood;
        public int CapturedPhotoCount { get; private set; }
        public string LastCapturedPhotoPath { get; private set; } = string.Empty;
        public PhotoAlbumStorage AlbumStorage => _albumStorage;
        public float ShutterFlashAlpha => _flashRemaining > 0f ? (_flashRemaining / FlashDuration) * 0.72f : 0f;
        public string ToastText => _toastRemaining > 0f ? "已保存照片至相册" : string.Empty;

        public void ConfigureForSetup(
            DailyPossessionController possession,
            DailyModeCoordinator dailyCoordinator,
            MainIslandExpeditionController expedition,
            SimpleOrbitCameraRig cameraRig,
            Camera mainCamera,
            IslandAtmosphereController atmosphere,
            IslandAudioDirector audioDirector)
        {
            _possession = possession;
            _dailyCoordinator = dailyCoordinator;
            _expedition = expedition;
            _cameraRig = cameraRig;
            _mainCamera = mainCamera;
            _atmosphere = atmosphere;
            _audioDirector = audioDirector;
        }

        public static string GetMoodLabel(PhotoMoodPreview mood)
        {
            switch (mood)
            {
                case PhotoMoodPreview.SunnyAfternoon: return "晴空午后";
                case PhotoMoodPreview.Sunset: return "橘金黄昏";
                case PhotoMoodPreview.AuroraNight: return "极光夜空";
                default: return "默认天色";
            }
        }

        public void Enter()
        {
            if (_isActive) return;
            if (_dailyCoordinator != null && !_dailyCoordinator.IsDailyMode) return;
            if (_expedition != null && (_expedition.IsModDraftOpen || _expedition.IsSettlementOpen || _expedition.IsBurstCinematicPlaying)) return;
            if (_possession == null) return;

            _isActive = true;
            if (!_possession.EnterFreeObserveMode())
            {
                _isActive = false;
                return;
            }

            _isHudHidden = false;
            if (_mainCamera != null)
            {
                _baseFov = _mainCamera.fieldOfView;
                _fov = _baseFov;
                Vector3 euler = _mainCamera.transform.eulerAngles;
                _yaw = euler.y;
                _pitch = NormalizePitch(euler.x);
            }

            if (_cameraRig != null) _cameraRig.SetCinematicOverride(true);
            _audioDirector?.PlaySoftUiTick();
        }

        public void Exit() => ExitInternal(null);

        public void ExitAndPossessSlot(int slotIndex)
        {
            if (!_isActive || _possession == null || _possession.Registry == null) return;
            IslandCharacterActor target = _possession.Registry.GetAtSlot(slotIndex);
            if (target == null) return;
            ExitInternal(target.CharacterId);
        }

        public void CycleMoodPreview()
        {
            switch (_currentMood)
            {
                case PhotoMoodPreview.Default:
                case PhotoMoodPreview.AuroraNight:
                    SetMoodPreview(PhotoMoodPreview.SunnyAfternoon);
                    break;
                case PhotoMoodPreview.SunnyAfternoon:
                    SetMoodPreview(PhotoMoodPreview.Sunset);
                    break;
                case PhotoMoodPreview.Sunset:
                    SetMoodPreview(PhotoMoodPreview.AuroraNight);
                    break;
            }
        }

        public void SetMoodPreview(PhotoMoodPreview mood)
        {
            _currentMood = mood;
            _atmosphere?.SetPhotoMoodPreview(_currentMood, instant: true);
            _audioDirector?.PlaySoftUiTick();
        }

        public void SetPoseForExternal(Vector3 position, Vector3 lookAt)
        {
            if (_mainCamera == null) return;
            _mainCamera.transform.position = position;
            _mainCamera.transform.LookAt(lookAt);
            Vector3 euler = _mainCamera.transform.eulerAngles;
            _yaw = euler.y;
            _pitch = NormalizePitch(euler.x);
        }

        public void SetHudHidden(bool hidden) => _isHudHidden = hidden;

        public string CaptureCleanPhotoNow(string optionalTag = null)
        {
            string moodStr = _currentMood.ToString();
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string photoId = string.IsNullOrEmpty(optionalTag)
                ? $"ci_{stamp}_{CapturedPhotoCount + 1:D2}"
                : $"ci_{optionalTag}_{stamp}_{CapturedPhotoCount + 1:D2}";

            string savedPath;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && _mainCamera != null && Screen.width > 0 && Screen.height > 0)
            {
                savedPath = CaptureCameraTextureToPng(_mainCamera, photoId, moodStr);
            }
            else
            {
                Texture2D fallback = new Texture2D(64, 36, TextureFormat.RGB24, false);
                try
                {
                    var pixels = new Color32[64 * 36];
                    var tint = new Color32(130, 185, 232, 255);
                    for (int i = 0; i < pixels.Length; i++) pixels[i] = tint;
                    fallback.SetPixels32(pixels);
                    fallback.Apply();
                    savedPath = _albumStorage.SavePng(fallback, photoId, moodStr, "MainIsland");
                }
                finally
                {
                    Destroy(fallback);
                }
            }

            CapturedPhotoCount++;
            LastCapturedPhotoPath = savedPath;
            _flashRemaining = FlashDuration;
            _toastRemaining = ToastDuration;
            _audioDirector?.PlayShutter();
            return savedPath;
        }

        private string CaptureCameraTextureToPng(Camera cam, string photoId, string moodStr)
        {
            int w = Mathf.Max(64, Screen.width);
            int h = Mathf.Max(36, Screen.height);
            RenderTexture prevCamTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return _albumStorage.SavePng(tex, photoId, moodStr, "MainIsland");
            }
            finally
            {
                cam.targetTexture = prevCamTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
                Destroy(tex);
            }
        }

        private void ExitInternal(string overridePossessId)
        {
            if (!_isActive) return;
            _isActive = false;
            _isHudHidden = false;
            _currentMood = PhotoMoodPreview.Default;
            _atmosphere?.SetPhotoMoodPreview(PhotoMoodPreview.Default, instant: true);
            if (_mainCamera != null) _mainCamera.fieldOfView = _baseFov;
            if (_cameraRig != null) _cameraRig.SetCinematicOverride(false);
            _possession?.ExitFreeObserveMode(overridePossessId);
            _audioDirector?.PlaySoftUiTick();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_flashRemaining > 0f) _flashRemaining = Mathf.Max(0f, _flashRemaining - dt);
            if (_toastRemaining > 0f) _toastRemaining = Mathf.Max(0f, _toastRemaining - dt);

            if (_dailyCoordinator != null && !_dailyCoordinator.IsDailyMode)
            {
                if (_isActive) Exit();
                return;
            }

            if (_expedition != null && (_expedition.IsModDraftOpen || _expedition.IsSettlementOpen || _expedition.IsBurstCinematicPlaying))
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.vKey.wasPressedThisFrame)
            {
                if (_isActive) Exit();
                else Enter();
                return;
            }

            if (kb.pKey.wasPressedThisFrame)
            {
                CaptureCleanPhotoNow();
            }

            if (!_isActive) return;

            if (kb.escapeKey.wasPressedThisFrame) { Exit(); return; }
            if (kb.tKey.wasPressedThisFrame) CycleMoodPreview();
            if (kb.hKey.wasPressedThisFrame) _isHudHidden = !_isHudHidden;

            if (_possession != null && _possession.Registry != null)
            {
                int count = Mathf.Min(9, _possession.Registry.Residents.Count);
                for (int i = 0; i < count; i++)
                {
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) { ExitAndPossessSlot(i); return; }
                }
            }
        }

        private void LateUpdate()
        {
            if (!_isActive || _mainCamera == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;

            if (mouse != null)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                bool lookActive = mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed;
#else
                bool lookActive = Cursor.lockState == CursorLockMode.Locked || mouse.rightButton.isPressed || mouse.middleButton.isPressed;
#endif
                if (lookActive)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * LookSensitivity;
                    _pitch = Mathf.Clamp(_pitch - delta.y * LookSensitivity, -70f, 75f);
                }

                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    _fov = Mathf.Clamp(_fov - Mathf.Sign(scrollY) * 2.5f, MinFov, MaxFov);
                    _mainCamera.fieldOfView = _fov;
                }
            }

            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 move = Vector3.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += rot * Vector3.forward;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= rot * Vector3.forward;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += rot * Vector3.right;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= rot * Vector3.right;
                if (kb.eKey.isPressed) move += Vector3.up;
                if (kb.qKey.isPressed) move += Vector3.down;

                float speed = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                    ? FastFlySpeed
                    : ((kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) ? SlowFlySpeed : BaseFlySpeed);
                if (move.sqrMagnitude > 0.0001f)
                {
                    Vector3 deltaPos = move.normalized * (speed * dt);
                    Vector3 nextPos = _mainCamera.transform.position + deltaPos;
                    if (!Physics.SphereCast(_mainCamera.transform.position, 0.22f, deltaPos.normalized, out _, deltaPos.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    {
                        nextPos = new Vector3(
                            Mathf.Clamp(nextPos.x, -46f, 42f),
                            Mathf.Clamp(nextPos.y, 1.2f, 34f),
                            Mathf.Clamp(nextPos.z, -54f, 72f));
                        _mainCamera.transform.position = nextPos;
                    }
                }
            }

            _mainCamera.transform.rotation = rot;
        }

        private static float NormalizePitch(float xAngle)
            => xAngle > 180f ? xAngle - 360f : xAngle;
    }
}
