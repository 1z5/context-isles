using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ContextIsles.Runtime.Core
{
    /// <summary>
    /// Lightweight runtime scene switcher allowing F6 cycling between MainIsland / CombatSandbox / M0Playground
    /// (and `--scene=<Name>` CLI startup jump).
    /// F6 hotkey is disabled in non-development standalone builds unless `--dev-hotkeys` is explicitly passed;
    /// disabled completely during `--m0-benchmark` or `--m2-verify`.
    /// </summary>
    public sealed class DevSceneHotSwap : MonoBehaviour
    {
        private static bool _cliSceneApplied;
        private bool _disabledForAutomation;
        private bool _allowF6Hotkey;

        public bool AllowF6Hotkey => _allowF6Hotkey && !_disabledForAutomation;

        private void Awake()
        {
            _allowF6Hotkey = Application.isEditor || Debug.isDebugBuild;
            string[] args = Environment.GetCommandLineArgs();
            string requestedScene = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--m0-benchmark", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(args[i], "--m2-verify", StringComparison.OrdinalIgnoreCase))
                {
                    _disabledForAutomation = true;
                }
                else if (string.Equals(args[i], "--dev-hotkeys", StringComparison.OrdinalIgnoreCase))
                {
                    _allowF6Hotkey = true;
                }
                else if (args[i].StartsWith("--scene=", StringComparison.OrdinalIgnoreCase))
                {
                    requestedScene = args[i].Substring("--scene=".Length);
                }
            }

            if (_disabledForAutomation)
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
            if (!_allowF6Hotkey || _disabledForAutomation) return;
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
