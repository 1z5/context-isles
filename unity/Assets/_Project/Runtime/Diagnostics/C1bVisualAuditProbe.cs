using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Photo;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// Lightweight Phase C1b live Metal real-orbit-camera audit probe (strictly gated behind --c1b-selfcheck).
    /// Captures shots 01..05 using the TRUE default third-person orbit camera (zero camera override!),
    /// then enters Free Observe MID-INTERACTION to prove reading continues uninterrupted and DeepSeek never self-waves.
    /// </summary>
    public sealed class C1bVisualAuditProbe : MonoBehaviour
    {
        private string _outDir;
        private string _tempDir;
        private readonly List<float> _frameMs = new List<float>(900);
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
                if (string.Equals(args[i], "--c1b-selfcheck", StringComparison.OrdinalIgnoreCase)) enabled = true;
                else if (string.Equals(args[i], "--c1b-selfcheck-out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) outDir = args[i + 1];
            }

            if (!enabled) return;
            Application.runInBackground = true;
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

            expedition.OverrideSavePathForTest(Path.Combine(_tempDir, "save.json"));
            photo.AlbumStorage.OverrideAlbumDirectoryForTest(albumDir);
            IslandCharacterActor ds = registry.FindById(CharacterIds.DeepSeek);
            IslandCharacterActor cl = registry.FindById(CharacterIds.Claude);

            // 1. Clean initial camp opening (TRUE default orbit camera, wait past macOS window fade-in).
            _captureFrames = true;
            yield return WaitSeconds(1.25f);
            yield return CaptureShot("01-camp-duo-initial.png");

            float idleStart = Time.realtimeSinceStartup;
            float triggerDelay = -1f;
            while (Time.realtimeSinceStartup - idleStart < 15f)
            {
                if (reading.IsPlaying) { triggerDelay = Time.realtimeSinceStartup - idleStart; break; }
                yield return null;
            }

            // 2. PeekIn (TRUE real orbit camera gently drifting via Option A soft framing!).
            yield return WaitForBeat(reading, ReadingBeat.PeekIn, 15f);
            yield return WaitSeconds(1.8f);
            yield return CaptureShot("02-realcam-peek-in.png");

            // 3. ShiftAway (TRUE real orbit camera).
            yield return WaitForBeat(reading, ReadingBeat.ShiftAway, 10f);
            yield return WaitSeconds(1.8f);
            yield return CaptureShot("03-realcam-shift-away.png");

            // 4. LeanCloser (TRUE real orbit camera).
            yield return WaitForBeat(reading, ReadingBeat.LeanCloser, 10f);
            yield return WaitSeconds(1.8f);
            yield return CaptureShot("04-realcam-lean-closer.png");

            // 5. SmileAndShare (TRUE real orbit camera).
            yield return WaitForBeat(reading, ReadingBeat.SmileAndShare, 12f);
            yield return WaitSeconds(1.6f);
            yield return CaptureShot("05-realcam-smile-share.png");

            // Enter Free Observe MID-INTERACTION — proves Bug #1 fix (interaction keeps playing!).
            photo.Enter();
            yield return WaitFrames(4);
            bool readingStillPlayingAfterV = reading.IsPlaying;

            // 6. Free Observe + Sunset mood while interaction keeps playing cleanly.
            Vector3 duoMid = (ds.transform.position + cl.transform.position) * 0.5f;
            Vector3 clFwd = cl.transform.forward;
            Vector3 clRight = cl.transform.right;
            photo.SetMoodPreview(PhotoMoodPreview.Sunset);
            photo.SetPoseForExternal(duoMid + clFwd * 2.55f + clRight * 1.95f + Vector3.up * 1.56f, duoMid + Vector3.up * 1.20f);
            yield return WaitFrames(6);
            yield return CaptureShot("06-free-observe-sunset.png");

            // Let reading interaction complete cleanly inside Free Observe, then verify zero self-wave!
            float waitEnd = Time.realtimeSinceStartup + 14f;
            while (!reading.HasCompletedOnce && Time.realtimeSinceStartup < waitEnd) yield return null;
            bool completedInObserve = reading.HasCompletedOnce;
            bool selfWaved = false;
            float checkEnd = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < checkEnd)
            {
                if (ds.PerformanceDirector != null && ds.PerformanceDirector.IsWaveActive) selfWaved = true;
                yield return null;
            }

            // 7. Free Observe + AuroraNight + actual HUD-free CaptureCleanPhotoNow() PNG.
            photo.SetMoodPreview(PhotoMoodPreview.AuroraNight);
            photo.SetPoseForExternal(duoMid + clFwd * 2.65f + clRight * 1.85f + Vector3.up * 1.60f, duoMid + Vector3.up * 1.20f);
            yield return WaitFrames(6);
            string cleanPhotoPath = photo.CaptureCleanPhotoNow("aurora_audit");
            if (File.Exists(cleanPhotoPath)) File.Copy(cleanPhotoPath, Path.Combine(_outDir, "08-aurora-clean-photo.png"), overwrite: true);
            yield return WaitSeconds(0.28f);
            yield return CaptureShot("07-free-observe-aurora-photo.png");

            long cleanPhotoBytes = File.Exists(cleanPhotoPath) ? new FileInfo(cleanPhotoPath).Length : 0;
            photo.Exit();
            _captureFrames = false;

            WriteSummary(triggerDelay, cleanPhotoBytes, readingStillPlayingAfterV, completedInObserve, selfWaved);
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            Application.Quit(0);
        }

        private void WriteSummary(float triggerDelay, long cleanPhotoBytes, bool stayedPlayingAfterV, bool completedInObserve, bool selfWaved)
        {
            _frameMs.Sort();
            float avgMs = _frameMs.Count > 0 ? _frameMs.Average() : 0f;
            float p95Ms = _frameMs.Count > 0 ? _frameMs[Mathf.Clamp((int)(_frameMs.Count * 0.95f), 0, _frameMs.Count - 1)] : 0f;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append($"  \"spontaneousTriggerDelaySec\": {triggerDelay:F2},\n");
            sb.Append($"  \"readingStillPlayingAfterV\": {(stayedPlayingAfterV ? "true" : "false")},\n");
            sb.Append($"  \"completedReadingDuringProbe\": {(completedInObserve ? "true" : "false")},\n");
            sb.Append($"  \"deepSeekSelfWavedInObserve\": {(selfWaved ? "true" : "false")},\n");
            sb.Append($"  \"cleanPhotoBytes\": {cleanPhotoBytes},\n");
            sb.Append($"  \"sampleFrames\": {_frameMs.Count},\n");
            sb.Append($"  \"avgFrameMs\": {avgMs:F2},\n");
            sb.Append($"  \"p95FrameMs\": {p95Ms:F2}\n");
            sb.Append("}\n");
            File.WriteAllText(Path.Combine(_outDir, "summary.json"), sb.ToString(), Encoding.UTF8);
        }

        private static IEnumerator WaitForBeat(CampReadingInteractionDirector director, ReadingBeat target, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (director.CurrentBeat != target && Time.realtimeSinceStartup < end) yield return null;
        }

        private IEnumerator CaptureShot(string fileName)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, fileName));
            yield return null;
        }

        private static IEnumerator WaitFrames(int count) { for (int i = 0; i < count; i++) yield return null; }
        private static IEnumerator WaitSeconds(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) yield return null; }
        private static T FindSingle<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();
    }
}
