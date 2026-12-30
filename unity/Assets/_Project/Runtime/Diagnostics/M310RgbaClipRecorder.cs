using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// Raw RGBA32 frame recorder + shared-clock per-frame timestamps (`.frame_times.json`) and
    /// audio-event timeline (`.audio_events.json`) used exclusively by CLI `--m310-capture-dir`.
    /// Video frames and audio cues share the exact same `_startUnscaledTime` origin with zero global rescaling,
    /// eliminating variable-framerate A/V drift during MP4 resampling.
    /// </summary>
    internal sealed class M310RgbaClipRecorder : IDisposable
    {
        private readonly struct AudioEventRecord
        {
            public readonly double TimeSec;
            public readonly string Clip;
            public readonly float Volume;

            public AudioEventRecord(double timeSec, string clip, float volume)
            {
                TimeSec = timeSec;
                Clip = clip;
                Volume = volume;
            }
        }

        private readonly struct DeferredStillRecord
        {
            public readonly string PngPath;
            public readonly int Width;
            public readonly int Height;
            public readonly byte[] RgbaBytes;

            public DeferredStillRecord(string pngPath, int width, int height, byte[] rgbaBytes)
            {
                PngPath = pngPath;
                Width = width;
                Height = height;
                RgbaBytes = rgbaBytes;
            }
        }

        private const int DefaultRealtimeOutputFps = 30;

        private readonly string _rgbaPath;
        private readonly string _metaPath;
        private readonly string _frameTimesPath;
        private readonly string _frameTimesFileName;
        private readonly string _audioEventsPath;
        private readonly string _audioEventsFileName;
        private readonly int _captureEveryNFrames;
        private readonly int _explicitFps;
        private readonly ConcurrentQueue<byte[]> _queue = new ConcurrentQueue<byte[]>();
        private readonly List<double> _frameTimes = new List<double>(1024);
        private readonly List<AudioEventRecord> _audioEvents = new List<AudioEventRecord>(64);
        private readonly List<DeferredStillRecord> _deferredStills = new List<DeferredStillRecord>(8);
        private readonly object _audioLock = new object();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);

        private Thread _writerThread;
        private volatile bool _stopRequested;
        private string _queuedStillPath;
        private int _width;
        private int _height;
        private int _frames;
        private double _startUnscaledTime;
        private double _endUnscaledTime;
        private bool _active;

        public bool IsRecording => _active;
        public int RecordedFrames => _frames;
        public int CaptureEveryNFrames => _captureEveryNFrames;
        public int ExplicitFps => _explicitFps;
        public int Width => _width;
        public int Height => _height;
        public int FinalFps { get; private set; }
        public int AudioEventCount { get { lock (_audioLock) { return _audioEvents.Count; } } }
        public string AudioEventsPath => _audioEventsPath;
        public string FrameTimesPath => _frameTimesPath;

        public M310RgbaClipRecorder(
            string outputDir,
            string clipName,
            int captureEveryNFrames = 1,
            int explicitFps = 0)
        {
            Directory.CreateDirectory(outputDir);
            _captureEveryNFrames = Mathf.Max(1, captureEveryNFrames);
            _explicitFps = Mathf.Max(0, explicitFps);
            _rgbaPath = Path.Combine(outputDir, clipName + ".rgba");
            _metaPath = Path.Combine(outputDir, clipName + ".meta.json");
            _frameTimesFileName = clipName + ".frame_times.json";
            _frameTimesPath = Path.Combine(outputDir, _frameTimesFileName);
            _audioEventsFileName = clipName + ".audio_events.json";
            _audioEventsPath = Path.Combine(outputDir, _audioEventsFileName);
            if (File.Exists(_rgbaPath)) File.Delete(_rgbaPath);
        }

        public void Start()
        {
            if (_active) return;
            _active = true;
            _stopRequested = false;
            _frames = 0;
            FinalFps = 0;
            _queuedStillPath = null;
            _frameTimes.Clear();
            _deferredStills.Clear();
            lock (_audioLock) _audioEvents.Clear();
            _startUnscaledTime = Time.unscaledTimeAsDouble;
            _writerThread = new Thread(WriteLoop) { IsBackground = true, Name = "M310RgbaWriter" };
            _writerThread.Start();
        }

        /// <summary>
        /// Queues a zero-hitch PNG still export from the next captured RGBA frame buffer.
        /// PNG encoding is deferred until <see cref="StopAndFlush"/> so real-time A/V cadence never stalls.
        /// </summary>
        public void QueueStillForNextFrame(string pngPath)
        {
            if (!_active || string.IsNullOrEmpty(pngPath)) return;
            _queuedStillPath = pngPath;
        }

        public void RecordAudioEvent(string clipName, float volume)
        {
            if (!_active || string.IsNullOrEmpty(clipName)) return;
            double timeSec = _explicitFps > 0
                ? (_frames / (double)_explicitFps)
                : Math.Max(0.0, Time.unscaledTimeAsDouble - _startUnscaledTime);
            lock (_audioLock)
            {
                _audioEvents.Add(new AudioEventRecord(timeSec, clipName, Mathf.Clamp(volume, 0f, 2f)));
            }
        }

        public void CaptureEndOfFrame(string optionalStillPngPath = null)
        {
            if (!_active) return;
            double captureTimeSec = _explicitFps > 0
                ? (_frames / (double)_explicitFps)
                : Math.Max(0.0, Time.unscaledTimeAsDouble - _startUnscaledTime);

            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) return;

            try
            {
                if (!string.IsNullOrEmpty(optionalStillPngPath))
                {
                    File.WriteAllBytes(optionalStillPngPath, tex.EncodeToPNG());
                }

                if (_frames == 0)
                {
                    _width = tex.width;
                    _height = tex.height;
                }
                else if (tex.width != _width || tex.height != _height)
                {
                    return;
                }

                Color32[] pixels = tex.GetPixels32();
                byte[] buffer = new byte[pixels.Length * 4];
                GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    Marshal.Copy(handle.AddrOfPinnedObject(), buffer, 0, buffer.Length);
                }
                finally
                {
                    handle.Free();
                }

                _queue.Enqueue(buffer);
                if (!string.IsNullOrEmpty(_queuedStillPath))
                {
                    _deferredStills.Add(new DeferredStillRecord(_queuedStillPath, _width, _height, buffer));
                    _queuedStillPath = null;
                }
                _frameTimes.Add(captureTimeSec);
                _frames++;
                _signal.Set();
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
            }
        }

        public void StopAndFlush()
        {
            if (!_active) return;
            _active = false;
            _endUnscaledTime = Time.unscaledTimeAsDouble;
            _stopRequested = true;
            _signal.Set();
            if (_writerThread != null && _writerThread.IsAlive)
            {
                _writerThread.Join();
            }

            int outputFps = _explicitFps > 0 ? _explicitFps : DefaultRealtimeOutputFps;
            double elapsed = _explicitFps > 0
                ? (_frames / (double)_explicitFps)
                : Math.Max(0.05, _endUnscaledTime - _startUnscaledTime);

            FinalFps = outputFps;
            FlushDeferredStills();
            WriteFrameTimesJson();
            WriteAudioEventsJson();

            var sb = new StringBuilder(320);
            sb.Append("{\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"width\": {0},\n", _width);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"height\": {0},\n", _height);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"frames\": {0},\n", _frames);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"elapsedSeconds\": {0:F4},\n", elapsed);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fps\": {0},\n", outputFps);
            sb.Append("  \"flipY\": 1,\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"frameTimesFile\": \"{0}\",\n", EscapeJson(_frameTimesFileName));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"audioEventsFile\": \"{0}\",\n", EscapeJson(_audioEventsFileName));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"audioEventCount\": {0}\n", AudioEventCount);
            sb.Append("}\n");
            File.WriteAllText(_metaPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[ContextIsles M310Capture] Saved clip '{_rgbaPath}' ({_frames} raw frames, {_width}x{_height}, elapsed={elapsed:F3}s, targetFps={outputFps}, audioCues={AudioEventCount})");
        }

        private void FlushDeferredStills()
        {
            for (int i = 0; i < _deferredStills.Count; i++)
            {
                DeferredStillRecord still = _deferredStills[i];
                if (still.RgbaBytes == null || still.Width <= 0 || still.Height <= 0) continue;
                Texture2D tex = new Texture2D(still.Width, still.Height, TextureFormat.RGBA32, false);
                try
                {
                    tex.LoadRawTextureData(still.RgbaBytes);
                    tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                    File.WriteAllBytes(still.PngPath, tex.EncodeToPNG());
                    Debug.Log($"[ContextIsles M310Capture] Saved deferred still: {Path.GetFileName(still.PngPath)}");
                }
                finally
                {
                    UnityEngine.Object.Destroy(tex);
                }
            }

            _deferredStills.Clear();
        }

        private void WriteFrameTimesJson()
        {
            var sb = new StringBuilder(Mathf.Max(64, _frameTimes.Count * 12));
            sb.Append("[\n");
            for (int i = 0; i < _frameTimes.Count; i++)
            {
                sb.Append("  ").Append(_frameTimes[i].ToString("F6", CultureInfo.InvariantCulture));
                sb.Append(i < _frameTimes.Count - 1 ? ",\n" : "\n");
            }

            sb.Append("]\n");
            File.WriteAllText(_frameTimesPath, sb.ToString(), new UTF8Encoding(false));
        }

        private void WriteAudioEventsJson()
        {
            var sb = new StringBuilder(512);
            sb.Append("[\n");
            lock (_audioLock)
            {
                for (int i = 0; i < _audioEvents.Count; i++)
                {
                    AudioEventRecord ev = _audioEvents[i];
                    string timeStr = Math.Max(0.0, ev.TimeSec).ToString("F6", CultureInfo.InvariantCulture);
                    string volStr = ev.Volume.ToString("F4", CultureInfo.InvariantCulture);
                    sb.Append("  {\"timeSec\": ").Append(timeStr)
                      .Append(", \"clip\": \"").Append(EscapeJson(ev.Clip))
                      .Append("\", \"volume\": ").Append(volStr)
                      .Append(i < _audioEvents.Count - 1 ? "},\n" : "}\n");
                }
            }

            sb.Append("]\n");
            File.WriteAllText(_audioEventsPath, sb.ToString(), new UTF8Encoding(false));
        }

        private static string EscapeJson(string s)
            => string.IsNullOrEmpty(s) ? string.Empty : s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private void WriteLoop()
        {
            using (var fs = new FileStream(_rgbaPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            {
                while (true)
                {
                    bool wroteAny = false;
                    while (_queue.TryDequeue(out byte[] frame))
                    {
                        fs.Write(frame, 0, frame.Length);
                        wroteAny = true;
                    }

                    if (_stopRequested && _queue.IsEmpty) break;
                    if (!wroteAny) _signal.WaitOne(20);
                }

                fs.Flush();
            }
        }

        public void Dispose()
        {
            StopAndFlush();
            _signal.Dispose();
        }
    }
}
