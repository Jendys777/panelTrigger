(function () {
  "use strict";

  const CH_TO_EXT = "SBM_TO_EXT";
  const CH_TO_PAGE = "SBM_TO_PAGE";

  let port = null;
  let reconnectTimer = null;

  function connectPort() {
    try {
      port = chrome.runtime.connect({ name: "ytm-tab" });

      port.onMessage.addListener((msg) => {
        if (msg && msg.type === "command") {
          window.postMessage({ channel: CH_TO_PAGE, payload: msg }, "*");
        }
      });

      port.onDisconnect.addListener(() => {
        port = null;
        scheduleReconnect();
      });

      // Ask page bridge for an immediate sync
      window.postMessage({ channel: CH_TO_PAGE, payload: { action: "requestSync" } }, "*");
    } catch (_) {
      port = null;
      scheduleReconnect();
    }
  }

  function scheduleReconnect() {
    if (reconnectTimer) return;
    reconnectTimer = setTimeout(() => {
      reconnectTimer = null;
      connectPort();
    }, 2500);
  }

  window.addEventListener("message", (ev) => {
    if (ev.source !== window || !ev.data || ev.data.channel !== CH_TO_EXT) return;
    if (port) {
      try {
        port.postMessage(ev.data.payload);
      } catch (_) {
        port = null;
        scheduleReconnect();
      }
    }
  });

  // Keep MV3 service worker awake while music.youtube.com is open
  setInterval(() => {
    if (port) {
      try {
        port.postMessage({ type: "ping" });
      } catch (_) {
        port = null;
        scheduleReconnect();
      }
    } else {
      connectPort();
    }
  }, 20000);

  connectPort();
})();
