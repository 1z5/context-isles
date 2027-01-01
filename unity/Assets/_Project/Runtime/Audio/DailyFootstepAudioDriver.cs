using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Companion;
using UnityEngine;

namespace ContextIsles.Runtime.Audio
{
    /// <summary>
    /// Lightweight stride-based footstep cue driver for daily-mode residents.
    /// Picks stone footsteps on CampPlateau/ramp and grass footsteps on Meadow; silent in batchmode.
    /// </summary>
    public sealed class DailyFootstepAudioDriver : MonoBehaviour
    {
        private const float BaseStrideMeters = 0.95f;
        private const float MinMoveThreshold = 0.005f;
        private const float CompanionVolumeScale = 0.55f;

        [SerializeField] private IslandAudioDirector _audioDirector;
        [SerializeField] private DailyModeCoordinator _dailyCoordinator;
        [SerializeField] private IslandCharacterActor _actor;
        [SerializeField] private CharacterController _controller;

        private Vector3 _lastPos;
        private float _accumDistance;
        private bool _initialized;

        public void ConfigureForSetup(
            IslandAudioDirector audioDirector,
            DailyModeCoordinator dailyCoordinator,
            IslandCharacterActor actor)
        {
            _audioDirector = audioDirector;
            _dailyCoordinator = dailyCoordinator;
            _actor = actor;
            _controller = actor != null ? actor.GetComponent<CharacterController>() : GetComponent<CharacterController>();
        }

        private void Start()
        {
            if (_actor == null) _actor = GetComponent<IslandCharacterActor>();
            if (_controller == null) _controller = GetComponent<CharacterController>();
            _lastPos = transform.position;
            _initialized = true;
        }

        private void Update()
        {
            if (!_initialized || Application.isBatchMode || _audioDirector == null) return;
            if (_dailyCoordinator != null && !_dailyCoordinator.IsDailyMode)
            {
                _lastPos = transform.position;
                _accumDistance = 0f;
                return;
            }

            Vector3 pos = transform.position;
            float flatDelta = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(_lastPos.x, _lastPos.z));
            _lastPos = pos;

            bool grounded = _controller == null || _controller.isGrounded;
            float normSpeed = _actor != null && _actor.Mover != null ? _actor.Mover.NormalizedSpeed : 0f;
            if (!grounded || normSpeed < 0.08f || flatDelta < MinMoveThreshold || flatDelta > 1.5f)
            {
                return;
            }

            _accumDistance += flatDelta;
            float stride = normSpeed < 0.55f ? BaseStrideMeters * 0.85f : BaseStrideMeters;
            if (_accumDistance < stride) return;

            _accumDistance -= stride;
            bool onStone = pos.y > 3.5f || pos.z < -18f;
            bool isPossessed = _actor != null && _actor.BehaviorMode == CompanionBehaviorMode.PlayerControlled;
            _audioDirector.PlayFootstep(onGrass: !onStone, volumeScale: isPossessed ? 1.0f : CompanionVolumeScale);
        }
    }
}
