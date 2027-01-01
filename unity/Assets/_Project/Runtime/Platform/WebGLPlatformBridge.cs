#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace ContextIsles.Runtime.Platform
{
    /// <summary>
    /// Thin cross-platform wrapper around ContextIslesWebGLBridge.jslib for IndexedDB
    /// persistence flushing and browser PNG photo downloads. Safe no-op on desktop/Editor.
    /// </summary>
    public static class WebGLPlatformBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void ContextIsles_SyncIndexedDB();

        [DllImport("__Internal")]
        private static extern void ContextIsles_DownloadPng(string fileName, byte[] data, int dataLength);
#endif

        public static void SyncPersistentStorage()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ContextIsles_SyncIndexedDB();
#endif
        }

        public static void DownloadPng(string fileName, byte[] pngBytes)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (pngBytes == null || pngBytes.Length == 0) return;
            ContextIsles_DownloadPng(string.IsNullOrEmpty(fileName) ? "contextisles_photo.png" : fileName, pngBytes, pngBytes.Length);
#endif
        }
    }
}
