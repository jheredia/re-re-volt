mergeInto(LibraryManager.library, {
  ReReVoltDownloadTrackLayout: function (fileNamePointer, jsonPointer) {
    var fileName = UTF8ToString(fileNamePointer);
    var json = UTF8ToString(jsonPointer);
    var blob = new Blob([json], { type: "application/json;charset=utf-8" });
    var url = URL.createObjectURL(blob);
    var link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    link.style.display = "none";
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
  },

  $rrvTrackImport: { panel: null, bytes: null, status: 0 },

  ReReVoltOpenTrackImport__deps: ['$rrvTrackImport'],
  ReReVoltOpenTrackImport: function (maximumBytes) {
    rrvTrackImport.status = -1;
    rrvTrackImport.bytes = null;
    var panel = document.createElement('div');
    panel.setAttribute('role', 'dialog');
    panel.setAttribute('aria-label', 'Import track JSON');
    panel.style.cssText = 'position:fixed;inset:0;z-index:9999;display:grid;place-items:center;background:#0d1713bb';
    var box = document.createElement('div');
    box.style.cssText = 'background:#f6eed4;color:#162522;padding:24px;font:16px system-ui;max-width:90vw;display:grid;gap:16px';
    var label = document.createElement('label');
    label.htmlFor = 'rrv-track-import-file';
    label.textContent = 'Choose a track JSON file';
    var input = document.createElement('input');
    input.id = label.htmlFor;
    input.type = 'file';
    input.accept = '.json,application/json';
    var cancel = document.createElement('button');
    cancel.textContent = 'Cancel';
    cancel.onclick = function () { rrvTrackImport.status = 0; };
    panel.addEventListener('keydown', function (event) {
      if (event.key === 'Escape') rrvTrackImport.status = 0;
    });
    input.onchange = function () {
      if (!input.files.length) return;
      var file = input.files[0];
      if (file.size <= 0 || file.size > maximumBytes) {
        rrvTrackImport.status = -2;
        return;
      }
      input.disabled = true;
      file.arrayBuffer().then(function (buffer) {
        if (rrvTrackImport.panel !== panel || rrvTrackImport.status !== -1) return;
        rrvTrackImport.bytes = new Uint8Array(buffer);
        rrvTrackImport.status = buffer.byteLength;
      }, function () {
        if (rrvTrackImport.panel === panel && rrvTrackImport.status === -1) rrvTrackImport.status = -3;
      });
    };
    box.append(label, input, cancel);
    panel.appendChild(box);
    rrvTrackImport.panel = panel;
    document.body.appendChild(panel);
    input.focus();
  },

  ReReVoltReadTrackImport__deps: ['$rrvTrackImport'],
  ReReVoltReadTrackImport: function (buffer, capacity) {
    var status = rrvTrackImport.status;
    if (status <= 0) return status;
    if (status > capacity) return -2;
    HEAPU8.set(rrvTrackImport.bytes, buffer);
    return status;
  },

  ReReVoltCloseTrackImport__deps: ['$rrvTrackImport'],
  ReReVoltCloseTrackImport: function () {
    if (rrvTrackImport.panel) rrvTrackImport.panel.remove();
    rrvTrackImport.panel = null;
    rrvTrackImport.bytes = null;
    rrvTrackImport.status = 0;
    if (Module.canvas) Module.canvas.focus();
  },

  $rrvTrackSync: { running: false, queued: false },

  ReReVoltFlushTrackDrafts__deps: ['$FS', '$rrvTrackSync'],
  ReReVoltFlushTrackDrafts: function () {
    if (Module.autoSyncPersistentDataPath) return;
    rrvTrackSync.queued = true;
    if (rrvTrackSync.running) return;
    var flush = function () {
      rrvTrackSync.running = true;
      rrvTrackSync.queued = false;
      FS.syncfs(false, function (error) {
        if (error) console.warn('Track drafts could not be saved to browser storage.', error);
        if (rrvTrackSync.queued) flush();
        else rrvTrackSync.running = false;
      });
    };
    flush();
  }
});
