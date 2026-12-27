using UnityEngine;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// Gentle bobbing & rotation for levitating crystals, holo-rings, and floating sky islets.
    /// Must live in its own file matching class name so Unity serializes MonoBehaviour references in standalone builds.
    /// </summary>
    public sealed class FloatingAccentMotion : MonoBehaviour
    {
        [SerializeField] private float _spinSpeedDeg = 42f;
        [SerializeField] private float _bobAmplitude = 0.16f;
        [SerializeField] private float _bobFrequency = 1.6f;

        private Vector3 _originLocalPos;
        private float _phase;

        public void Configure(float spinDeg, float bobAmp, float bobFreq)
        {
            _spinSpeedDeg = spinDeg;
            _bobAmplitude = bobAmp;
            _bobFrequency = bobFreq;
        }

        private void Start()
        {
            _originLocalPos = transform.localPosition;
            _phase = transform.position.x * 0.37f + transform.position.z * 0.23f;
        }

        private void Update()
        {
            float t = Time.time;
            if (Mathf.Abs(_spinSpeedDeg) > 0.01f)
            {
                transform.Rotate(0f, _spinSpeedDeg * Time.deltaTime, 0f, Space.Self);
            }

            if (_bobAmplitude > 0.001f)
            {
                Vector3 p = _originLocalPos;
                p.y += Mathf.Sin(t * _bobFrequency + _phase) * _bobAmplitude;
                transform.localPosition = p;
            }
        }
    }
}
