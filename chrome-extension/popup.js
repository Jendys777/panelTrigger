function refreshStatus() {
  chrome.runtime.sendMessage({ type: "getStatus" }, (res) => {
    if (!res) return;
    const appEl = document.getElementById("appStatus");
    const tabEl = document.getElementById("tabStatus");
    const portEl = document.getElementById("portInput");

    if (res.wsConnected) {
      appEl.textContent = "Připojeno";
      appEl.className = "badge ok";
    } else {
      appEl.textContent = "Nepřipojeno";
      appEl.className = "badge err";
    }

    if (res.ytmTabs > 0) {
      tabEl.textContent = "Aktivní (" + res.ytmTabs + ")";
      tabEl.className = "badge ok";
    } else {
      tabEl.textContent = "Neotevřeno";
      tabEl.className = "badge warn";
    }

    if (document.activeElement !== portEl) {
      portEl.value = res.wsPort;
    }
  });
}

document.getElementById("savePortBtn").addEventListener("click", () => {
  const val = Number(document.getElementById("portInput").value);
  chrome.runtime.sendMessage({ type: "setPort", port: val }, () => refreshStatus());
});

document.getElementById("reconnectBtn").addEventListener("click", () => {
  chrome.runtime.sendMessage({ type: "reconnect" }, () => {
    setTimeout(refreshStatus, 400);
  });
});

document.getElementById("openYtmBtn").addEventListener("click", () => {
  chrome.tabs.create({ url: "https://music.youtube.com" });
});

refreshStatus();
setInterval(refreshStatus, 1500);
