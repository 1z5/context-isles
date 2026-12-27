using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ContextIsles.Runtime.Core
{
    /// <summary>
    /// Lightweight runtime scene switcher allowing F6 toggle between M0Playground and CombatSandbox
    /// (and `--scene=<Name>` CLI startup jump). Disabled automatically during `--m0-benchmark`.
    /// </summary>
    public sealed class DevSceneHotSwap : MonoBehaviour
    {
        private static bool _cliSceneApplied;
        private bool _disabledForBenchmark;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            string requestedScene = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--m0-benchmark", StringComparison.OrdinalIgnoreCase))
                {
                    _disabledForBenchmark = true;
                }
                else if (args[i].StartsWith("--scene=", StringComparison.OrdinalIgnoreCase))
                {
                    requestedScene = args[i].Substring("--scene=".Length);
                }
            }

            if (_disabledForBenchmark)
            {
                enabled = false;
                return;
            }

            if (!_cliSceneApplied && !string.IsNullOrEmpty(requestedScene))
            {
                _cliSceneApplied = true;
                string activeName = SceneManager.GetActiveScene().name;
                if (!string.Equals(activeName, requestedScene, StringComparison.OrdinalIgnoreCase))
                {
                    SceneManager.LoadScene(requestedScene);
                }
            }
        }

        private void Update()
        {
            if (_disabledForBenchmark) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f6Key.wasPressedThisFrame)
            {
                string active = SceneManager.GetActiveScene().name;
                string target;
                if (string.Equals(active, "MainIsland", StringComparison.Ordinal)) target = "CombatSandbox";
                else if (string.Equals(active, "CombatSandbox", StringComparison.Ordinal)) target = "M0Playground";
                else target = "MainIsland";
                SceneManager.LoadScene(target);
            }
        }
    }
}
