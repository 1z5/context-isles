using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Photo;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// Lightweight Phase C1b live Metal visual audit probe (strictly gated behind --c1b-selfcheck).
    /// Zero runtime overhead when CLI flag is absent. Uses isolated temp save & temp album directories.
    /// Captures 8 inspection PNGs + an actual CaptureCleanPhotoNow() PNG + summary.json.
    /// </summary>
    public sealed class C1bVisualAuditProbe : MonoBehaviour
    {
        private string _outDir;
        private string _tempDir;
        private readonly List<float> _frameMs = new List<float>(600);
        private bool _captureFrames;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void TryBootstrap()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args == null) return;
            bool enabled = false;
            string outDir = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--c1b-selfcheck", StringComparison.OrdinalIgnoreCase))
                {
                    enabled = true;
                }
                else if (string.Equals(args[i], "--c1b-selfcheck-out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    outDir = args[i + 1];
                }
            }

            if (!enabled) return;
            if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Path.GetTempPath(), "contextisles_c1b_audit");
            Directory.CreateDirectory(outDir);

            var go = new GameObject("C1bVisualAuditProbe");
            DontDestroyOnLoad(go);
            C1bVisualAuditProbe probe = go.AddComponent<C1bVisualAuditProbe>();
            probe._outDir = outDir;
            probe.StartCoroutine(probe.RunAudit());
        }

        private void Update()
        {
            if (_captureFrames && Time.unscaledDeltaTime > 0f && Time.unscaledDeltaTime < 0.25f)
            {
                _frameMs.Add(Time.unscaledDeltaTime * 1000f);
            }
        }

        private IEnumerator RunAudit()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_c1b_probe_" + Guid.NewGuid().ToString("N"));
            string albumDir = Path.Combine(_tempDir, "Album");
            Directory.CreateDirectory(albumDir);

            yield return WaitFrames(12);
            var expedition = FindSingle<MainIslandExpeditionController>();
            var registry = FindSingle<IslandResidentRegistry>();
            var reading = FindSingle<CampReadingInteractionDirector>();
            var photo = FindSingle<FreeObservePhotoController>();
            var rig = FindSingle<SimpleOrbitCameraRig>();
            var atmosphere = FindSingle<IslandAtmosphereController>();
            Camera cam = Camera.main;

            expedition.OverrideSavePathForTest(Path.Combine(_tempDir, "save.json"));
            photo.AlbumStorage.OverrideAlbumDirectoryForTest(albumDir);
            IslandCharacterActor ds = registry.FindById(CharacterIds.DeepSeek);
            IslandCharacterActor cl = registry.FindById(CharacterIds.Claude);

            // 1. Clean initial camp opening (wait past macOS window fade-in so sky & Animator settle).
            _captureFrames = true;
            yield return WaitSeconds(1.25f);
            yield return CaptureShot("01-camp-duo-initial.png");

            // Measure natural spontaneous trigger delay from true idle initial state.
            float idleStart = Time.realtimeSinceStartup;
            float triggerDelay = -1f;
            while (Time.realtimeSinceStartup - idleStart < 15f)
            {
                if (reading.IsPlaying) { triggerDelay = Time.realtimeSinceStartup - idleStart; break; }
                yield return null;
            }

            // Wait until PeekIn begins (DeepSeek walks naturally around hearth to Claude's side).
            float waitStart = Time.realtimeSinceStartup;
            while (reading.CurrentBeat != ReadingBeat.PeekIn && Time.realtimeSinceStartup - waitStart < 15f)
            {
                yield return null;
            }

            yield return WaitSeconds(1.2f);
            Vector3 duoMid = (ds.transform.position + cl.transform.position) * 0.5f;
            Vector3 clFwd = cl.transform.forward;
            Vector3 clRight = cl.transform.right;

            // 2. Reading PeekIn framing from open 3/4 side-front so both faces + book read clearly.
            rig.SetCinematicOverride(true);
            SetCam(cam, duoMid + clFwd * 1.45f + clRight * 1.65f + Vector3.up * 1.48f, duoMid + Vector3.up * 1.24f);
            yield return WaitFrames(4);
            yield return CaptureShot("02-reading-peek-in.png");

            // 3. ShiftAway (Claude glances sideways and shifts handheld book away).
            waitStart = Time.realtimeSinceStartup;
            while (reading.CurrentBeat != ReadingBeat.ShiftAway && Time.realtimeSinceStartup - waitStart < 10f) yield return null;
            yield return WaitSeconds(1.6f);
            duoMid = (ds.transform.position + cl.transform.position) * 0.5f;
            SetCam(cam, duoMid + clFwd * 1.65f + clRight * 1.45f + Vector3.up * 1.46f, duoMid + Vector3.up * 1.24f);
            yield return WaitFrames(4);
            yield return CaptureShot("03-reading-shift-away.png");

            // 4. SmileAndShare (Claude smiles wryly and shares book toward DeepSeek).
            waitStart = Time.realtimeSinceStartup;
            while (reading.CurrentBeat != ReadingBeat.SmileAndShare && Time.realtimeSinceStartup - waitStart < 12f) yield return null;
            yield return WaitSeconds(3.6f);
            duoMid = (ds.transform.position + cl.transform.position) * 0.5f;
            SetCam(cam, duoMid + clFwd * 1.75f + clRight * 1.25f + Vector3.up * 1.46f, duoMid + Vector3.up * 1.22f);
            yield return WaitFrames(4);
            yield return CaptureShot("04-reading-smile-share.png");

            // 5. Front 3/4 facial close-up of both girls (Claude front-3/4 + DeepSeek side, plus reverse close-up for DeepSeek's face).
            SetCam(cam, duoMid + clFwd * 1.35f + clRight * 1.15f + Vector3.up * 1.46f, duoMid + Vector3.up * 1.34f);
            yield return WaitFrames(4);
            yield return CaptureShot("05-closeup-faces-duo.png");
            SetCam(cam, duoMid - clFwd * 1.35f - clRight * 0.85f + Vector3.up * 1.44f, ds.transform.position + Vector3.up * 1.34f);
            yield return WaitFrames(4);
            yield return CaptureShot("05b-closeup-deepseek.png");

            // 6. Back/side orbit inspection (shows hair silhouettes, whale tail & rear costumes).
            SetCam(cam, duoMid - clFwd * 2.15f - clRight * 1.05f + Vector3.up * 1.56f, duoMid + Vector3.up * 1.16f);
            yield return WaitFrames(4);
            yield return CaptureShot("06-back-side-view.png");

            // 7. Free Observe + Sunset golden-hour sky framing both girls cleanly.
            rig.SetCinematicOverride(false);
            photo.Enter();
            photo.SetMoodPreview(PhotoMoodPreview.Sunset);
            photo.SetPoseForExternal(duoMid + clFwd * 2.85f + clRight * 2.05f + Vector3.up * 1.62f, duoMid + Vector3.up * 1.18f);
            yield return WaitFrames(6);
            yield return CaptureShot("07-free-observe-sunset.png");

            // 8. Free Observe + AuroraNight + actual HUD-free CaptureCleanPhotoNow() PNG.
            photo.SetMoodPreview(PhotoMoodPreview.AuroraNight);
            photo.SetPoseForExternal(duoMid + clFwd * 2.95f + clRight * 1.95f + Vector3.up * 1.66f, duoMid + Vector3.up * 1.18f);
            yield return WaitFrames(6);
            string cleanPhotoPath = photo.CaptureCleanPhotoNow("aurora_audit");
            if (File.Exists(cleanPhotoPath))
            {
                File.Copy(cleanPhotoPath, Path.Combine(_outDir, "08-aurora-clean-photo.png"), overwrite: true);
            }
            yield return WaitSeconds(0.28f); // let brief shutter flash settle to inspect clean UI + toast
            yield return CaptureShot("08-free-observe-aurora-photo.png");

            long cleanPhotoBytes = File.Exists(cleanPhotoPath) ? new FileInfo(cleanPhotoPath).Length : 0;
            bool completedReading = reading.HasCompletedOnce;
            photo.Exit();
            _captureFrames = false;

            WriteSummary(triggerDelay, cleanPhotoBytes, completedReading);
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            Application.Quit(0);
        }

        private void WriteSummary(float triggerDelay, long cleanPhotoBytes, bool completedReading)
        {
            _frameMs.Sort();
            float avgMs = _frameMs.Count > 0 ? _frameMs.Average() : 0f;
            float p95Ms = _frameMs.Count > 0 ? _frameMs[Mathf.Clamp((int)(_frameMs.Count * 0.95f), 0, _frameMs.Count - 1)] : 0f;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append($"  \"spontaneousTriggerDelaySec\": {triggerDelay:F2},\n");
            sb.Append($"  \"cleanPhotoBytes\": {cleanPhotoBytes},\n");
            sb.Append($"  \"completedReadingDuringProbe\": {(completedReading ? "true" : "false")},\n");
            sb.Append($"  \"sampleFrames\": {_frameMs.Count},\n");
            sb.Append($"  \"avgFrameMs\": {avgMs:F2},\n");
            sb.Append($"  \"p95FrameMs\": {p95Ms:F2}\n");
            sb.Append("}\n");
            File.WriteAllText(Path.Combine(_outDir, "summary.json"), sb.ToString(), Encoding.UTF8);
        }

        private IEnumerator CaptureShot(string fileName)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, fileName));
            yield return null;
        }

        private static void SetCam(Camera cam, Vector3 pos, Vector3 lookAt)
        {
            if (cam == null) return;
            cam.transform.position = pos;
            cam.transform.LookAt(lookAt);
        }

        private static IEnumerator WaitFrames(int count) { for (int i = 0; i < count; i++) yield return null; }
        private static IEnumerator WaitSeconds(float s)
        {
            float end = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private static T FindSingle<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();
    }
}
