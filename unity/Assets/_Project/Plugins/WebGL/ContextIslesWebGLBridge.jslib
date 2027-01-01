mergeInto(LibraryManager.library, {
  ContextIsles_SyncIndexedDB: function () {
    try {
      if (typeof FS !== 'undefined' && typeof FS.syncfs === 'function') {
        FS.syncfs(false, function (err) {
          if (err) {
            console.warn('[ContextIsles] IDBFS sync warning:', err);
          }
        });
      }
    } catch (e) {
      console.warn('[ContextIsles] IDBFS sync exception:', e);
    }
  },

  ContextIsles_DownloadPng: function (fileNamePtr, dataPtr, dataLength) {
    try {
      var fileName = UTF8ToString(fileNamePtr);
      var bytes = new Uint8Array(HEAPU8.buffer, dataPtr, dataLength);
      var copy = new Uint8Array(bytes);
      var blob = new Blob([copy], { type: 'image/png' });
      var url = URL.createObjectURL(blob);
      var a = document.createElement('a');
      a.href = url;
      a.download = fileName || 'contextisles_photo.png';
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      setTimeout(function () {
        URL.revokeObjectURL(url);
      }, 1000);
    } catch (e) {
      console.warn('[ContextIsles] PNG download failed:', e);
    }
  }
});
