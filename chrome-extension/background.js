const DEFAULT_PORT = 28910;

let ws = null;
let wsPort = DEFAULT_PORT;
let wsConnected = false;
let reconnectTimer = null;

// Active YouTube Music tab ports: Map<tabId, { port, isPlaying, lastSeen }>
const ytmPorts = new Map();
let cachedPlaylists = [];

function loadSettingsAndConnect() {
  chrome.storage.local.get(["wsPort", "cachedPlaylists"], (res) => {
    if (res && typeof res.wsPort === "number" && res.wsPort >= 1024 && res.wsPort <= 65535) {
      wsPort = res.wsPort;
    }
    if (res && Array.isArray(res.cachedPlaylists)) {
      cachedPlaylists = res.cachedPlaylists;
    }
    connectWebSocket();
  });
}

function sendWs(obj) {
  if (ws && ws.readyState === WebSocket.OPEN) {
    try {
      ws.send(JSON.stringify(obj));
    } catch (_) {}
  }
}

function getActiveYtmEntry() {
  let chosen = null;
  for (const entry of ytmPorts.values()) {
    if (!chosen) {
      chosen = entry;
    } else if (entry.isPlaying && !chosen.isPlaying) {
      chosen = entry;
    } else if (entry.isPlaying === chosen.isPlaying && entry.lastSeen > chosen.lastSeen) {
      chosen = entry;
    }
  }
  return chosen;
}

function broadcastNoTabState() {
  sendWs({
    type: "state",
    data: {
      hasTab: false,
      isPlaying: false,
      title: "",
      artist: "",
      album: "",
      artworkUrl: "",
      currentTime: 0,
      duration: 0,
      volume: 100,
      isMuted: false,
      isLiked: false
    }
  });
  if (cachedPlaylists.length > 0) {
    sendWs({ type: "playlists", items: cachedPlaylists });
  }
}

function connectWebSocket() {
  if (reconnectTimer) {
    clearTimeout(reconnectTimer);
    reconnectTimer = null;
  }

  if (ws) {
    try {
      ws.onclose = null;
      ws.onerror = null;
      ws.close();
    } catch (_) {}
    ws = null;
  }

  try {
    ws = new WebSocket("ws://127.0.0.1:" + wsPort);
  } catch (_) {
    scheduleReconnect();
    return;
  }

  ws.onopen = () => {
    wsConnected = true;
    const active = getActiveYtmEntry();
    if (active) {
      try {
        active.port.postMessage({ type: "command", action: "requestSync" });
      } catch (_) {}
    } else {
      broadcastNoTabState();
    }
  };

  ws.onmessage = (ev) => {
    try {
      const msg = JSON.parse(ev.data);
      if (!msg || msg.type !== "command") return;

      const active = getActiveYtmEntry();
      if (active) {
        active.port.postMessage(msg);
      } else if ((msg.action === "playPlaylist" || msg.action === "shufflePlaylist") && msg.playlistId) {
        const mode = msg.action === "shufflePlaylist" ? "shuffle" : "play";
        chrome.tabs.create({
          url: "https://music.youtube.com/playlist?list=" + encodeURIComponent(msg.playlistId) + "&sbm_autoplay=" + mode
        });
      } else if (msg.action === "playTrack" && msg.videoId) {
        let url = "https://music.youtube.com/watch?v=" + encodeURIComponent(msg.videoId);
        if (msg.playlistId) url += "&list=" + encodeURIComponent(msg.playlistId);
        chrome.tabs.create({ url: url });
      } else if (msg.action === "requestSync") {
        broadcastNoTabState();
      }
    } catch (_) {}
  };

  ws.onerror = () => {
    wsConnected = false;
  };

  ws.onclose = () => {
    wsConnected = false;
    ws = null;
    scheduleReconnect();
  };
}

function scheduleReconnect() {
  if (reconnectTimer) return;
  reconnectTimer = setTimeout(() => {
    reconnectTimer = null;
    connectWebSocket();
  }, 2500);
}

chrome.runtime.onConnect.addListener((port) => {
  if (port.name !== "ytm-tab") return;
  const tabId = port.sender && port.sender.tab ? port.sender.tab.id : Math.random();
  const entry = { port: port, isPlaying: false, lastSeen: Date.now() };
  ytmPorts.set(tabId, entry);

  if (!wsConnected) {
    connectWebSocket();
  }

  port.onMessage.addListener((msg) => {
    entry.lastSeen = Date.now();
    if (!msg || msg.type === "ping") return;

    if (msg.type === "state" && msg.data) {
      entry.isPlaying = !!msg.data.isPlaying;
      const active = getActiveYtmEntry();
      if (active === entry) {
        sendWs(msg);
      }
    } else if (msg.type === "playlists" && Array.isArray(msg.items)) {
      if (msg.items.length > 0) {
        cachedPlaylists = msg.items;
        chrome.storage.local.set({ cachedPlaylists: msg.items });
      }
      sendWs(msg);
    } else {
      sendWs(msg);
    }
  });

  port.onDisconnect.addListener(() => {
    ytmPorts.delete(tabId);
    if (ytmPorts.size === 0) {
      broadcastNoTabState();
    }
  });
});

chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  if (!msg) return;
  if (msg.type === "getStatus") {
    sendResponse({
      wsConnected: wsConnected,
      wsPort: wsPort,
      ytmTabs: ytmPorts.size
    });
    return true;
  }
  if (msg.type === "setPort") {
    const p = Number(msg.port);
    if (p >= 1024 && p <= 65535) {
      wsPort = p;
      chrome.storage.local.set({ wsPort: wsPort });
      connectWebSocket();
    }
    sendResponse({ ok: true, wsPort: wsPort });
    return true;
  }
  if (msg.type === "reconnect") {
    connectWebSocket();
    sendResponse({ ok: true });
    return true;
  }
});

loadSettingsAndConnect();
