(function () {
  "use strict";

  const CH_TO_EXT = "SBM_TO_EXT";
  const CH_TO_PAGE = "SBM_TO_PAGE";

  let lastQueueJson = "";
  let cachedPlaylists = [];
  let playlistFetchInProgress = false;

  function sendToExt(payload) {
    window.postMessage({ channel: CH_TO_EXT, payload: payload }, "*");
  }

  function getCookie(name) {
    const parts = document.cookie.split(";");
    for (let i = 0; i < parts.length; i++) {
      const p = parts[i].trim();
      if (p.startsWith(name + "=")) {
        return p.substring(name.length + 1);
      }
    }
    return "";
  }

  async function sha1Hex(text) {
    const data = new TextEncoder().encode(text);
    const hashBuffer = await crypto.subtle.digest("SHA-1", data);
    const hashArray = Array.from(new Uint8Array(hashBuffer));
    return hashArray.map((b) => b.toString(16).padStart(2, "0")).join("");
  }

  async function buildInnertubeHeaders() {
    const origin = "https://music.youtube.com";
    const sapisid = getCookie("SAPISID") || getCookie("__Secure-3PAPISID") || getCookie("__Secure-1PAPISID");
    const headers = {
      "Content-Type": "application/json",
      "X-Origin": origin
    };
    try {
      if (window.ytcfg && typeof window.ytcfg.get === "function") {
        const authUser = window.ytcfg.get("SESSION_INDEX");
        if (authUser !== undefined && authUser !== null) {
          headers["X-Goog-AuthUser"] = String(authUser);
        }
        const visitor = window.ytcfg.get("VISITOR_DATA");
        if (visitor) headers["X-Goog-Visitor-Id"] = String(visitor);
      }
    } catch (_) {}

    if (sapisid) {
      const ts = Math.floor(Date.now() / 1000);
      const hash = await sha1Hex(ts + " " + sapisid + " " + origin);
      headers["Authorization"] = "SAPISIDHASH " + ts + "_" + hash;
    }
    return headers;
  }

  async function callBrowseApi(browseId) {
    if (!window.ytcfg || typeof window.ytcfg.get !== "function") return null;
    const context = window.ytcfg.get("INNERTUBE_CONTEXT");
    if (!context) return null;

    const apiKey = window.ytcfg.get("INNERTUBE_API_KEY");
    const url = apiKey
      ? "/youtubei/v1/browse?key=" + encodeURIComponent(apiKey) + "&prettyPrint=false"
      : "/youtubei/v1/browse?prettyPrint=false";

    const headers = await buildInnertubeHeaders();
    const res = await fetch(url, {
      method: "POST",
      credentials: "include",
      headers: headers,
      body: JSON.stringify({
        context: context,
        browseId: browseId
      })
    });
    if (!res.ok) return null;
    return await res.json();
  }

  function extractText(obj) {
    if (!obj) return "";
    if (typeof obj === "string") return obj;
    if (obj.simpleText) return obj.simpleText;
    if (Array.isArray(obj.runs)) {
      return obj.runs.map((r) => (r && r.text ? r.text : "")).join("");
    }
    return "";
  }

  function extractBestThumb(thumbObj) {
    try {
      const list =
        (thumbObj && thumbObj.musicThumbnailRenderer && thumbObj.musicThumbnailRenderer.thumbnail && thumbObj.musicThumbnailRenderer.thumbnail.thumbnails) ||
        (thumbObj && thumbObj.thumbnails) ||
        [];
      if (list.length > 0) {
        return list[list.length - 1].url || list[0].url || "";
      }
    } catch (_) {}
    return "";
  }

  function normalizePlaylistId(rawId) {
    if (!rawId) return "";
    let id = String(rawId).trim();
    if (id.startsWith("VL")) id = id.substring(2);
    return id;
  }

  function collectPlaylistsFromTree(node, outMap) {
    if (!node || typeof node !== "object") return;
    if (Array.isArray(node)) {
      for (let i = 0; i < node.length; i++) collectPlaylistsFromTree(node[i], outMap);
      return;
    }

    if (node.musicTwoRowItemRenderer) {
      const r = node.musicTwoRowItemRenderer;
      const navBrowse = r.navigationEndpoint && r.navigationEndpoint.browseEndpoint && r.navigationEndpoint.browseEndpoint.browseId;
      const playPl =
        r.thumbnailOverlay &&
        r.thumbnailOverlay.musicItemThumbnailOverlayRenderer &&
        r.thumbnailOverlay.musicItemThumbnailOverlayRenderer.content &&
        r.thumbnailOverlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer &&
        r.thumbnailOverlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer.playNavigationEndpoint &&
        r.thumbnailOverlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer.playNavigationEndpoint.watchPlaylistEndpoint &&
        r.thumbnailOverlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer.playNavigationEndpoint.watchPlaylistEndpoint.playlistId;

      const rawId = playPl || navBrowse || "";
      if (rawId && (rawId.startsWith("VL") || rawId === "LM" || rawId.startsWith("PL") || rawId.startsWith("RDCLAK") || rawId.startsWith("OLAK"))) {
        const id = normalizePlaylistId(rawId);
        const title = extractText(r.title).trim();
        const subtitle = extractText(r.subtitle).trim();
        const thumb = extractBestThumb(r.thumbnailRenderer);
        if (id && title && !outMap.has(id)) {
          outMap.set(id, { id: id, title: title, subtitle: subtitle, thumbnailUrl: thumb });
        }
      }
    }

    if (node.musicResponsiveListItemRenderer) {
      const r = node.musicResponsiveListItemRenderer;
      const navBrowse = r.navigationEndpoint && r.navigationEndpoint.browseEndpoint && r.navigationEndpoint.browseEndpoint.browseId;
      if (navBrowse && (navBrowse.startsWith("VL") || navBrowse === "LM")) {
        const id = normalizePlaylistId(navBrowse);
        const cols = r.flexColumns || [];
        const title = cols[0] && cols[0].musicResponsiveListItemFlexColumnRenderer ? extractText(cols[0].musicResponsiveListItemFlexColumnRenderer.text).trim() : "";
        const subtitle = cols[1] && cols[1].musicResponsiveListItemFlexColumnRenderer ? extractText(cols[1].musicResponsiveListItemFlexColumnRenderer.text).trim() : "";
        const thumb = extractBestThumb(r.thumbnail);
        if (id && title && !outMap.has(id)) {
          outMap.set(id, { id: id, title: title, subtitle: subtitle, thumbnailUrl: thumb });
        }
      }
    }

    const keys = Object.keys(node);
    for (let i = 0; i < keys.length; i++) {
      collectPlaylistsFromTree(node[keys[i]], outMap);
    }
  }

  function scrapeSidebarPlaylists(outMap) {
    try {
      const entries = document.querySelectorAll("ytmusic-guide-entry-renderer");
      entries.forEach((el) => {
        try {
          const data = el.data || (el.__data && el.__data.data);
          let rawId = "";
          let title = "";
          let subtitle = "";

          if (data) {
            rawId =
              (data.navigationEndpoint && data.navigationEndpoint.browseEndpoint && data.navigationEndpoint.browseEndpoint.browseId) ||
              (data.playButton && data.playButton.musicPlayButtonRenderer && data.playButton.musicPlayButtonRenderer.playNavigationEndpoint && data.playButton.musicPlayButtonRenderer.playNavigationEndpoint.watchPlaylistEndpoint && data.playButton.musicPlayButtonRenderer.playNavigationEndpoint.watchPlaylistEndpoint.playlistId) ||
              "";
            title = extractText(data.formattedTitle).trim();
            subtitle = extractText(data.formattedSubtitle).trim();
          }

          if (!title) {
            const tEl = el.querySelector(".title, yt-formatted-string.title");
            if (tEl) title = (tEl.textContent || "").trim();
          }
          if (!subtitle) {
            const sEl = el.querySelector(".subtitle, yt-formatted-string.subtitle");
            if (sEl) subtitle = (sEl.textContent || "").trim();
          }

          if (rawId && (rawId.startsWith("VL") || rawId === "LM" || rawId.startsWith("PL") || rawId.startsWith("RDCLAK"))) {
            const id = normalizePlaylistId(rawId);
            if (id && title && !outMap.has(id)) {
              outMap.set(id, { id: id, title: title, subtitle: subtitle, thumbnailUrl: "" });
            }
          }
        } catch (_) {}
      });
    } catch (_) {}
  }

  async function refreshPlaylists() {
    if (playlistFetchInProgress) return;
    playlistFetchInProgress = true;
    try {
      const map = new Map();

      // 1) Innertube API (full library playlists with thumbnails)
      try {
        const json = await callBrowseApi("FEmusic_liked_playlists");
        if (json) collectPlaylistsFromTree(json, map);
      } catch (_) {}

      // 2) Sidebar DOM fallback / supplement
      scrapeSidebarPlaylists(map);

      // Ensure Liked Music (LM) is always easily accessible
      if (!map.has("LM")) {
        map.set("LM", { id: "LM", title: "Oblíbená hudba (Liked Music)", subtitle: "Automatický playlist", thumbnailUrl: "" });
      }

      cachedPlaylists = Array.from(map.values());
      sendToExt({ type: "playlists", items: cachedPlaylists });
    } finally {
      playlistFetchInProgress = false;
    }
  }

  function collectTracksFromTree(node, playlistId, outList) {
    if (!node || typeof node !== "object") return;
    if (Array.isArray(node)) {
      for (let i = 0; i < node.length; i++) collectTracksFromTree(node[i], playlistId, outList);
      return;
    }

    if (node.musicResponsiveListItemRenderer) {
      const r = node.musicResponsiveListItemRenderer;
      const vid =
        (r.playlistItemData && r.playlistItemData.videoId) ||
        (r.overlay &&
          r.overlay.musicItemThumbnailOverlayRenderer &&
          r.overlay.musicItemThumbnailOverlayRenderer.content &&
          r.overlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer &&
          r.overlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer.playNavigationEndpoint &&
          r.overlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer.playNavigationEndpoint.watchEndpoint &&
          r.overlay.musicItemThumbnailOverlayRenderer.content.musicPlayButtonRenderer.playNavigationEndpoint.watchEndpoint.videoId) ||
        "";

      if (vid) {
        const cols = r.flexColumns || [];
        const title = cols[0] && cols[0].musicResponsiveListItemFlexColumnRenderer ? extractText(cols[0].musicResponsiveListItemFlexColumnRenderer.text).trim() : "";
        const artist = cols[1] && cols[1].musicResponsiveListItemFlexColumnRenderer ? extractText(cols[1].musicResponsiveListItemFlexColumnRenderer.text).trim() : "";
        let duration = "";
        if (Array.isArray(r.fixedColumns) && r.fixedColumns[0] && r.fixedColumns[0].musicResponsiveListItemFixedColumnRenderer) {
          duration = extractText(r.fixedColumns[0].musicResponsiveListItemFixedColumnRenderer.text).trim();
        }
        const thumb = extractBestThumb(r.thumbnail);
        if (title) {
          outList.push({
            videoId: vid,
            playlistId: playlistId,
            title: title,
            artist: artist,
            duration: duration,
            thumbnailUrl: thumb
          });
        }
      }
    }

    const keys = Object.keys(node);
    for (let i = 0; i < keys.length; i++) {
      collectTracksFromTree(node[keys[i]], playlistId, outList);
    }
  }

  async function fetchPlaylistTracks(playlistId) {
    const cleanId = normalizePlaylistId(playlistId);
    const browseId = cleanId.startsWith("VL") ? cleanId : "VL" + cleanId;
    const tracks = [];
    try {
      const json = await callBrowseApi(browseId);
      if (json) collectTracksFromTree(json, cleanId, tracks);
    } catch (_) {}

    sendToExt({
      type: "playlistTracks",
      playlistId: cleanId,
      items: tracks.slice(0, 150)
    });
  }

  function readPlayerState() {
    const video = document.querySelector("video");
    const bar = document.querySelector("ytmusic-player-bar");

    let title = "";
    let artist = "";
    let album = "";
    let artworkUrl = "";

    if (navigator.mediaSession && navigator.mediaSession.metadata) {
      const m = navigator.mediaSession.metadata;
      title = m.title || "";
      artist = m.artist || "";
      album = m.album || "";
      if (Array.isArray(m.artwork) && m.artwork.length > 0) {
        artworkUrl = m.artwork[m.artwork.length - 1].src || "";
      }
    }

    if (bar) {
      if (!title) {
        const tEl = bar.querySelector(".title.ytmusic-player-bar, yt-formatted-string.title");
        if (tEl) title = (tEl.textContent || "").trim();
      }
      if (!artist) {
        const bEl = bar.querySelector(".byline.ytmusic-player-bar, yt-formatted-string.byline");
        if (bEl) artist = (bEl.textContent || "").trim();
      }
      if (!artworkUrl) {
        const img = bar.querySelector("img.image.ytmusic-player-bar, .thumbnail-image-wrapper img");
        if (img && img.src) artworkUrl = img.src;
      }
    }

    if (artworkUrl) {
      artworkUrl = artworkUrl.replace(/=w\d+-h\d+/i, "=w300-h300");
    }

    let isLiked = false;
    try {
      const likeBtn = document.querySelector("ytmusic-player-bar ytmusic-like-button-renderer #button-shape-like button, ytmusic-player-bar .like button");
      if (likeBtn) {
        isLiked = likeBtn.getAttribute("aria-pressed") === "true";
      }
    } catch (_) {}

    let volume = 100;
    let isMuted = false;
    let currentTime = 0;
    let duration = 0;
    let isPlaying = false;

    if (video) {
      isPlaying = !video.paused && !video.ended && video.readyState > 1;
      currentTime = isFinite(video.currentTime) ? video.currentTime : 0;
      duration = isFinite(video.duration) ? video.duration : 0;
      volume = Math.round((video.volume || 0) * 100);
      isMuted = !!video.muted;
    }

    // Read slider if video volume differs
    try {
      const vSlider = document.querySelector("#volume-slider");
      if (vSlider && typeof vSlider.value === "number") {
        volume = Math.round(vSlider.value);
      }
    } catch (_) {}

    let videoId = "";
    let playlistId = "";
    try {
      const u = new URL(window.location.href);
      videoId = u.searchParams.get("v") || "";
      playlistId = u.searchParams.get("list") || "";
    } catch (_) {}

    return {
      hasTab: true,
      isPlaying: isPlaying,
      title: title,
      artist: artist,
      album: album,
      artworkUrl: artworkUrl,
      currentTime: currentTime,
      duration: duration,
      volume: volume,
      isMuted: isMuted,
      isLiked: isLiked,
      videoId: videoId,
      playlistId: playlistId
    };
  }

  function readQueue() {
    const items = [];
    try {
      const nodes = document.querySelectorAll("ytmusic-player-queue #contents ytmusic-player-queue-item");
      nodes.forEach((el, idx) => {
        const titleEl = el.querySelector(".song-title");
        const artistEl = el.querySelector(".byline");
        const durEl = el.querySelector(".duration");
        const title = titleEl ? (titleEl.textContent || "").trim() : "";
        if (!title) return;
        items.push({
          index: idx,
          title: title,
          artist: artistEl ? (artistEl.textContent || "").trim() : "",
          duration: durEl ? (durEl.textContent || "").trim() : "",
          isPlaying: el.hasAttribute("selected")
        });
      });
    } catch (_) {}
    return items;
  }

  function dispatchYtNavigate(endpoint) {
    const app = document.querySelector("ytmusic-app");
    if (!app) return false;
    try {
      app.dispatchEvent(
        new CustomEvent("yt-navigate", {
          bubbles: true,
          composed: true,
          detail: { endpoint: endpoint }
        })
      );
      return true;
    } catch (_) {
      return false;
    }
  }

  function playPlaylist(playlistId, shuffle) {
    const id = normalizePlaylistId(playlistId);
    if (!id) return;

    const endpoint = {
      watchPlaylistEndpoint: {
        playlistId: id
      }
    };
    if (shuffle) {
      endpoint.watchPlaylistEndpoint.params = "wAEB8gECKAE%3D";
    }

    const ok = dispatchYtNavigate(endpoint);
    if (!ok) {
      // Fallback: try sidebar button or navigate to playlist page
      try {
        sessionStorage.setItem("sbm_autoplay", shuffle ? "shuffle" : "play");
      } catch (_) {}
      window.location.href = "https://music.youtube.com/playlist?list=" + encodeURIComponent(id);
    }
  }

  function playTrack(videoId, playlistId) {
    if (!videoId) return;
    const ep = {
      watchEndpoint: {
        videoId: videoId
      }
    };
    if (playlistId) {
      ep.watchEndpoint.playlistId = normalizePlaylistId(playlistId);
    }
    if (!dispatchYtNavigate(ep)) {
      let url = "https://music.youtube.com/watch?v=" + encodeURIComponent(videoId);
      if (playlistId) url += "&list=" + encodeURIComponent(normalizePlaylistId(playlistId));
      window.location.href = url;
    }
  }

  function setPlayerVolume(vol) {
    const clamped = Math.max(0, Math.min(100, Number(vol) || 0));
    const video = document.querySelector("video");
    const slider = document.querySelector("#volume-slider");

    if (video) {
      if (clamped > 0 && video.muted) {
        const muteBtn = document.querySelector("ytmusic-player-bar .volume");
        if (muteBtn) muteBtn.click();
        video.muted = false;
      }
      video.volume = clamped / 100;
    }
    if (slider) {
      slider.value = clamped;
      slider.dispatchEvent(new Event("input", { bubbles: true }));
      slider.dispatchEvent(new Event("change", { bubbles: true }));
      slider.dispatchEvent(new CustomEvent("immediate-value-changed", { detail: { value: clamped }, bubbles: true }));
    }
  }

  function executeCommand(cmd) {
    if (!cmd || !cmd.action) return;
    const action = cmd.action;

    if (action === "requestSync") {
      sendToExt({ type: "state", data: readPlayerState() });
      sendToExt({ type: "queue", items: readQueue() });
      if (cachedPlaylists.length > 0) {
        sendToExt({ type: "playlists", items: cachedPlaylists });
      } else {
        refreshPlaylists();
      }
      return;
    }

    if (action === "playPause") {
      const btn = document.querySelector("#play-pause-button");
      if (btn) btn.click();
      else {
        const v = document.querySelector("video");
        if (v) v.paused ? v.play() : v.pause();
      }
    } else if (action === "next") {
      const btn = document.querySelector(".next-button");
      if (btn) btn.click();
    } else if (action === "prev") {
      const btn = document.querySelector(".previous-button");
      if (btn) btn.click();
    } else if (action === "seek") {
      const sec = Number(cmd.seconds);
      const v = document.querySelector("video");
      if (v && isFinite(sec)) {
        v.currentTime = Math.max(0, Math.min(v.duration || sec, sec));
      }
    } else if (action === "setVolume") {
      setPlayerVolume(cmd.volume);
    } else if (action === "toggleMute") {
      const btn = document.querySelector("ytmusic-player-bar .volume");
      if (btn) btn.click();
      else {
        const v = document.querySelector("video");
        if (v) v.muted = !v.muted;
      }
    } else if (action === "toggleLike") {
      const btn = document.querySelector("ytmusic-player-bar ytmusic-like-button-renderer #button-shape-like button, ytmusic-player-bar .like button");
      if (btn) btn.click();
    } else if (action === "refreshPlaylists") {
      refreshPlaylists();
    } else if (action === "getPlaylistTracks") {
      fetchPlaylistTracks(cmd.playlistId);
    } else if (action === "playPlaylist") {
      playPlaylist(cmd.playlistId, false);
    } else if (action === "shufflePlaylist") {
      playPlaylist(cmd.playlistId, true);
    } else if (action === "playTrack") {
      playTrack(cmd.videoId, cmd.playlistId);
    } else if (action === "playQueueIndex") {
      const idx = Number(cmd.index);
      const nodes = document.querySelectorAll("ytmusic-player-queue #contents ytmusic-player-queue-item");
      if (nodes[idx]) {
        const playBtn = nodes[idx].querySelector("ytmusic-play-button-renderer, .left-items, .song-title");
        if (playBtn) playBtn.click();
        else nodes[idx].click();
      }
    }

    setTimeout(() => {
      sendToExt({ type: "state", data: readPlayerState() });
    }, 150);
  }

  // Handle auto-play flag if opened via background.js when no YTM tab existed
  function checkAutoPlayFlag() {
    let mode = "";
    try {
      const u = new URL(window.location.href);
      mode = u.searchParams.get("sbm_autoplay") || sessionStorage.getItem("sbm_autoplay") || "";
      if (mode) sessionStorage.removeItem("sbm_autoplay");
    } catch (_) {}

    if (mode && window.location.pathname.startsWith("/playlist")) {
      const u = new URL(window.location.href);
      const listId = u.searchParams.get("list");
      if (listId) {
        setTimeout(() => playPlaylist(listId, mode === "shuffle"), 1200);
      }
    }
  }

  window.addEventListener("message", (ev) => {
    if (ev.source !== window || !ev.data || ev.data.channel !== CH_TO_PAGE) return;
    executeCommand(ev.data.payload);
  });

  // Periodic state + queue broadcast
  setInterval(() => {
    sendToExt({ type: "state", data: readPlayerState() });
    const q = readQueue();
    const qJson = JSON.stringify(q);
    if (qJson !== lastQueueJson) {
      lastQueueJson = qJson;
      sendToExt({ type: "queue", items: q });
    }
  }, 850);

  // Initial playlist sync after YTM finishes hydrating
  setTimeout(() => {
    refreshPlaylists();
    checkAutoPlayFlag();
  }, 2200);
})();
