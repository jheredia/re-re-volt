mergeInto(LibraryManager.library, {
  ReReVoltOpenJoinClipboard: function (valuePointer, copy) {
    var overlay = document.createElement("div");
    overlay.style.cssText = "position:fixed;inset:0;z-index:2147483647;display:grid;place-items:center;background:#111b";
    var panel = document.createElement("form");
    panel.style.cssText = "width:min(330px,90vw);padding:20px;display:grid;gap:12px;background:#f2e7ce;color:#222;font:16px sans-serif;border:2px solid #222";
    var label = document.createElement("label");
    var input = document.createElement("input");
    input.id = "rrv-join-clipboard";
    input.type = "text";
    input.value = UTF8ToString(valuePointer);
    input.readOnly = !!copy;
    input.autocomplete = "off";
    input.spellcheck = false;
    input.style.cssText = "font:600 20px monospace;padding:8px";
    label.htmlFor = input.id;
    label.textContent = copy ? "Copy join code" : "Paste your join code here";
    var status = document.createElement("span");
    status.setAttribute("aria-live", "polite");
    var submit = document.createElement("button");
    submit.type = "submit";
    submit.textContent = copy ? "Copy" : "Use Code";
    var close = document.createElement("button");
    close.type = "button";
    close.textContent = copy ? "Done" : "Cancel";
    var state = { overlay: overlay, result: null, focus: document.activeElement };
    Module["rrvJoinClipboard"] = state;

    close.addEventListener("click", function () { state.result = ""; });
    panel.addEventListener("submit", function (event) {
      event.preventDefault();
      if (copy) {
        input.select();
        if (navigator.clipboard && navigator.clipboard.writeText) {
          navigator.clipboard.writeText(input.value).then(function () {
            status.textContent = "Copied.";
          }, function () {
            status.textContent = "Code selected. Press Ctrl+C or Cmd+C.";
          });
        } else {
          status.textContent = "Code selected. Press Ctrl+C or Cmd+C.";
        }
        return;
      }
      var code = input.value.trim().toUpperCase();
      if (!/^[A-Z0-9]{1,12}$/.test(code)) {
        status.textContent = "Paste the join code by itself.";
        return;
      }
      state.result = code;
    });
    overlay.addEventListener("keydown", function (event) {
      event.stopPropagation();
      if (event.key === "Escape") {
        event.preventDefault();
        state.result = "";
      }
    });
    overlay.addEventListener("keyup", function (event) { event.stopPropagation(); });
    panel.append(label, input, status, submit, close);
    overlay.appendChild(panel);
    var fullscreen = document.fullscreenElement;
    var show = function () {
      if (Module["rrvJoinClipboard"] !== state) return;
      var container = document.fullscreenElement || document.body;
      container.appendChild(overlay);
      input.focus();
      input.select();
    };
    if (fullscreen && fullscreen.tagName === "CANVAS" && document.exitFullscreen) {
      document.exitFullscreen().then(show, function () { state.result = ""; });
    } else show();
  },

  ReReVoltReadJoinClipboard: function (buffer, capacity) {
    var state = Module["rrvJoinClipboard"];
    if (!state || state.result === null) return -1;
    if (state.result.length >= capacity) return 0;
    for (var i = 0; i < state.result.length; i++) HEAPU8[buffer + i] = state.result.charCodeAt(i);
    return state.result.length;
  },

  ReReVoltCloseJoinClipboard: function () {
    var state = Module["rrvJoinClipboard"];
    if (!state) return;
    state.overlay.remove();
    if (state.focus && state.focus.isConnected) state.focus.focus();
    delete Module["rrvJoinClipboard"];
  }
});
