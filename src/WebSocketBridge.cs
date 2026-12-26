using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace SnowblindMusic
{
    public class WebSocketBridge : IDisposable
    {
        private readonly object _lock = new object();
        private readonly List<ClientSession> _clients = new List<ClientSession>();
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _port;

        public TrackState CurrentState { get; private set; }
        public List<PlaylistInfo> Playlists { get; private set; }
        public List<QueueItemInfo> Queue { get; private set; }
        public string ActivePlaylistDetailsId { get; private set; }
        public List<PlaylistTrackInfo> ActivePlaylistTracks { get; private set; }

        public bool IsConnected
        {
            get
            {
                lock (_lock) { return _clients.Count > 0; }
            }
        }

        public event Action<bool> ConnectionChanged;
        public event Action<TrackState> StateUpdated;
        public event Action<List<PlaylistInfo>> PlaylistsUpdated;
        public event Action<List<QueueItemInfo>> QueueUpdated;
        public event Action<string, List<PlaylistTrackInfo>> PlaylistTracksUpdated;

        private class ClientSession
        {
            public TcpClient Tcp;
            public NetworkStream Stream;
            public readonly object SendLock = new object();
        }

        public WebSocketBridge()
        {
            CurrentState = new TrackState();
            Playlists = new List<PlaylistInfo>();
            Queue = new List<QueueItemInfo>();
            ActivePlaylistTracks = new List<PlaylistTrackInfo>();
        }

        public void Start(int port)
        {
            Stop();
            _port = port;
            _running = true;

            try
            {
                _listener = new TcpListener(IPAddress.Loopback, _port);
                _listener.Start();
                _acceptThread = new Thread(AcceptLoop);
                _acceptThread.IsBackground = true;
                _acceptThread.Start();
            }
            catch
            {
                _running = false;
            }
        }

        public void Stop()
        {
            _running = false;
            try
            {
                if (_listener != null)
                {
                    _listener.Stop();
                    _listener = null;
                }
            }
            catch { }

            lock (_lock)
            {
                foreach (ClientSession c in _clients)
                {
                    try { c.Tcp.Close(); } catch { }
                }
                _clients.Clear();
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    client.NoDelay = true;
                    Thread t = new Thread(HandleClient);
                    t.IsBackground = true;
                    t.Start(client);
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(200);
                }
            }
        }

        private void HandleClient(object obj)
        {
            TcpClient tcp = (TcpClient)obj;
            ClientSession session = null;
            try
            {
                NetworkStream stream = tcp.GetStream();
                if (!PerformHandshake(stream))
                {
                    tcp.Close();
                    return;
                }

                session = new ClientSession();
                session.Tcp = tcp;
                session.Stream = stream;

                bool becameConnected = false;
                lock (_lock)
                {
                    becameConnected = (_clients.Count == 0);
                    _clients.Add(session);
                }

                CurrentState.Connected = true;
                if (becameConnected && ConnectionChanged != null)
                {
                    ConnectionChanged(true);
                }

                // Request immediate refresh from newly connected extension
                SendToClient(session, "{\"type\":\"command\",\"action\":\"requestSync\"}");

                ReadLoop(session);
            }
            catch
            {
            }
            finally
            {
                if (session != null)
                {
                    bool becameDisconnected = false;
                    lock (_lock)
                    {
                        _clients.Remove(session);
                        becameDisconnected = (_clients.Count == 0);
                    }
                    if (becameDisconnected)
                    {
                        CurrentState.Connected = false;
                        CurrentState.HasTab = false;
                        CurrentState.IsPlaying = false;
                        if (ConnectionChanged != null) ConnectionChanged(false);
                        if (StateUpdated != null) StateUpdated(CurrentState);
                    }
                }
                try { tcp.Close(); } catch { }
            }
        }

        private bool PerformHandshake(NetworkStream stream)
        {
            StringBuilder sb = new StringBuilder();
            byte[] buf = new byte[1];
            int total = 0;
            stream.ReadTimeout = 5000;

            while (total < 16384)
            {
                int read = stream.Read(buf, 0, 1);
                if (read <= 0) return false;
                sb.Append((char)buf[0]);
                total++;
                if (sb.Length >= 4 &&
                    sb[sb.Length - 4] == '\r' &&
                    sb[sb.Length - 3] == '\n' &&
                    sb[sb.Length - 2] == '\r' &&
                    sb[sb.Length - 1] == '\n')
                {
                    break;
                }
            }

            stream.ReadTimeout = Timeout.Infinite;
            string req = sb.ToString();

            Match m = Regex.Match(req, @"Sec-WebSocket-Key:\s*(.+)", RegexOptions.IgnoreCase);
            if (!m.Success)
            {
                // Simple HTTP health check fallback
                if (req.StartsWith("GET "))
                {
                    string body = "{\"status\":\"ok\",\"app\":\"SnowblindMusic\"}";
                    string resp = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nAccess-Control-Allow-Origin: *\r\nContent-Length: " +
                                  Encoding.UTF8.GetByteCount(body) + "\r\nConnection: close\r\n\r\n" + body;
                    byte[] rb = Encoding.UTF8.GetBytes(resp);
                    stream.Write(rb, 0, rb.Length);
                }
                return false;
            }

            string key = m.Groups[1].Value.Trim();
            string acceptSource = key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
            byte[] hash;
            using (SHA1 sha1 = SHA1.Create())
            {
                hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(acceptSource));
            }
            string acceptKey = Convert.ToBase64String(hash);

            string response =
                "HTTP/1.1 101 Switching Protocols\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                "Sec-WebSocket-Accept: " + acceptKey + "\r\n\r\n";

            byte[] respBytes = Encoding.UTF8.GetBytes(response);
            stream.Write(respBytes, 0, respBytes.Length);
            stream.Flush();
            return true;
        }

        private static bool ReadExact(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0) return false;
                offset += read;
            }
            return true;
        }

        private void ReadLoop(ClientSession session)
        {
            NetworkStream stream = session.Stream;
            MemoryStream messageBuffer = new MemoryStream();
            byte[] header = new byte[2];

            while (_running)
            {
                if (!ReadExact(stream, header, 2)) break;

                bool fin = (header[0] & 0x80) != 0;
                int opcode = header[0] & 0x0F;
                bool masked = (header[1] & 0x80) != 0;
                long payloadLen = header[1] & 0x7F;

                if (payloadLen == 126)
                {
                    byte[] ext = new byte[2];
                    if (!ReadExact(stream, ext, 2)) break;
                    payloadLen = (ext[0] << 8) | ext[1];
                }
                else if (payloadLen == 127)
                {
                    byte[] ext = new byte[8];
                    if (!ReadExact(stream, ext, 8)) break;
                    payloadLen = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        payloadLen = (payloadLen << 8) | ext[i];
                    }
                }

                // Cap payload at 8 MB for safety
                if (payloadLen < 0 || payloadLen > 8 * 1024 * 1024) break;

                byte[] maskKey = new byte[4];
                if (masked)
                {
                    if (!ReadExact(stream, maskKey, 4)) break;
                }

                byte[] payload = new byte[payloadLen];
                if (payloadLen > 0)
                {
                    if (!ReadExact(stream, payload, (int)payloadLen)) break;
                    if (masked)
                    {
                        for (int i = 0; i < payload.Length; i++)
                        {
                            payload[i] = (byte)(payload[i] ^ maskKey[i % 4]);
                        }
                    }
                }

                if (opcode == 0x8) // Close
                {
                    SendRawFrame(session, 0x8, new byte[0]);
                    break;
                }
                else if (opcode == 0x9) // Ping -> Pong
                {
                    SendRawFrame(session, 0xA, payload);
                }
                else if (opcode == 0xA) // Pong
                {
                    continue;
                }
                else if (opcode == 0x1 || opcode == 0x0) // Text or continuation
                {
                    if (opcode == 0x1) messageBuffer.SetLength(0);
                    messageBuffer.Write(payload, 0, payload.Length);
                    if (fin)
                    {
                        string text = Encoding.UTF8.GetString(messageBuffer.ToArray());
                        messageBuffer.SetLength(0);
                        ProcessIncomingMessage(text);
                    }
                }
            }
        }

        private void SendRawFrame(ClientSession session, byte opcode, byte[] payload)
        {
            if (payload == null) payload = new byte[0];
            try
            {
                lock (session.SendLock)
                {
                    List<byte> frame = new List<byte>(10 + payload.Length);
                    frame.Add((byte)(0x80 | (opcode & 0x0F)));

                    if (payload.Length <= 125)
                    {
                        frame.Add((byte)payload.Length);
                    }
                    else if (payload.Length <= 65535)
                    {
                        frame.Add(126);
                        frame.Add((byte)((payload.Length >> 8) & 0xFF));
                        frame.Add((byte)(payload.Length & 0xFF));
                    }
                    else
                    {
                        frame.Add(127);
                        ulong len = (ulong)payload.Length;
                        for (int i = 7; i >= 0; i--)
                        {
                            frame.Add((byte)((len >> (8 * i)) & 0xFF));
                        }
                    }

                    frame.AddRange(payload);
                    byte[] bytes = frame.ToArray();
                    session.Stream.Write(bytes, 0, bytes.Length);
                    session.Stream.Flush();
                }
            }
            catch
            {
            }
        }

        private void SendToClient(ClientSession session, string json)
        {
            byte[] payload = Encoding.UTF8.GetBytes(json);
            SendRawFrame(session, 0x1, payload);
        }

        public void SendCommand(string action, Dictionary<string, object> extra = null)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["type"] = "command";
            msg["action"] = action;
            if (extra != null)
            {
                foreach (KeyValuePair<string, object> kv in extra)
                {
                    msg[kv.Key] = kv.Value;
                }
            }

            JavaScriptSerializer ser = new JavaScriptSerializer();
            string json = ser.Serialize(msg);

            List<ClientSession> snapshot;
            lock (_lock)
            {
                snapshot = new List<ClientSession>(_clients);
            }
            foreach (ClientSession s in snapshot)
            {
                SendToClient(s, json);
            }
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object val;
            if (d != null && d.TryGetValue(key, out val) && val != null)
            {
                return val.ToString();
            }
            return "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            object val;
            if (d != null && d.TryGetValue(key, out val) && val != null)
            {
                if (val is bool) return (bool)val;
                bool b;
                if (bool.TryParse(val.ToString(), out b)) return b;
            }
            return false;
        }

        private static double GetDouble(Dictionary<string, object> d, string key)
        {
            object val;
            if (d != null && d.TryGetValue(key, out val) && val != null)
            {
                double r;
                if (double.TryParse(val.ToString(), System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out r))
                {
                    return r;
                }
            }
            return 0;
        }

        private static int GetInt(Dictionary<string, object> d, string key)
        {
            return (int)Math.Round(GetDouble(d, key));
        }

        private void ProcessIncomingMessage(string json)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 8 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return;

                string type = GetStr(root, "type");

                if (type == "state")
                {
                    Dictionary<string, object> data = root.ContainsKey("data")
                        ? root["data"] as Dictionary<string, object>
                        : root;

                    TrackState st = new TrackState();
                    st.Connected = true;
                    st.HasTab = GetBool(data, "hasTab");
                    st.IsPlaying = GetBool(data, "isPlaying");
                    st.Title = GetStr(data, "title");
                    st.Artist = GetStr(data, "artist");
                    st.Album = GetStr(data, "album");
                    st.ArtworkUrl = GetStr(data, "artworkUrl");
                    st.CurrentTime = GetDouble(data, "currentTime");
                    st.Duration = GetDouble(data, "duration");
                    st.Volume = GetInt(data, "volume");
                    st.IsMuted = GetBool(data, "isMuted");
                    st.IsLiked = GetBool(data, "isLiked");
                    st.VideoId = GetStr(data, "videoId");
                    st.PlaylistId = GetStr(data, "playlistId");

                    CurrentState = st;
                    if (StateUpdated != null) StateUpdated(st);
                }
                else if (type == "playlists")
                {
                    List<PlaylistInfo> list = new List<PlaylistInfo>();
                    object rawItems;
                    if (root.TryGetValue("items", out rawItems) && rawItems is System.Collections.IEnumerable)
                    {
                        foreach (object itemObj in (System.Collections.IEnumerable)rawItems)
                        {
                            Dictionary<string, object> d = itemObj as Dictionary<string, object>;
                            if (d == null) continue;
                            PlaylistInfo p = new PlaylistInfo();
                            p.Id = GetStr(d, "id");
                            p.Title = GetStr(d, "title");
                            p.Subtitle = GetStr(d, "subtitle");
                            p.ThumbnailUrl = GetStr(d, "thumbnailUrl");
                            if (!string.IsNullOrEmpty(p.Id) && !string.IsNullOrEmpty(p.Title))
                            {
                                list.Add(p);
                            }
                        }
                    }
                    Playlists = list;
                    if (PlaylistsUpdated != null) PlaylistsUpdated(list);
                }
                else if (type == "queue")
                {
                    List<QueueItemInfo> list = new List<QueueItemInfo>();
                    object rawItems;
                    if (root.TryGetValue("items", out rawItems) && rawItems is System.Collections.IEnumerable)
                    {
                        foreach (object itemObj in (System.Collections.IEnumerable)rawItems)
                        {
                            Dictionary<string, object> d = itemObj as Dictionary<string, object>;
                            if (d == null) continue;
                            QueueItemInfo q = new QueueItemInfo();
                            q.Index = GetInt(d, "index");
                            q.Title = GetStr(d, "title");
                            q.Artist = GetStr(d, "artist");
                            q.Duration = GetStr(d, "duration");
                            q.ThumbnailUrl = GetStr(d, "thumbnailUrl");
                            q.IsPlaying = GetBool(d, "isPlaying");
                            if (!string.IsNullOrEmpty(q.Title))
                            {
                                list.Add(q);
                            }
                        }
                    }
                    Queue = list;
                    if (QueueUpdated != null) QueueUpdated(list);
                }
                else if (type == "playlistTracks")
                {
                    string plId = GetStr(root, "playlistId");
                    List<PlaylistTrackInfo> list = new List<PlaylistTrackInfo>();
                    object rawItems;
                    if (root.TryGetValue("items", out rawItems) && rawItems is System.Collections.IEnumerable)
                    {
                        int idx = 0;
                        foreach (object itemObj in (System.Collections.IEnumerable)rawItems)
                        {
                            Dictionary<string, object> d = itemObj as Dictionary<string, object>;
                            if (d == null) continue;
                            PlaylistTrackInfo t = new PlaylistTrackInfo();
                            t.VideoId = GetStr(d, "videoId");
                            t.PlaylistId = string.IsNullOrEmpty(GetStr(d, "playlistId")) ? plId : GetStr(d, "playlistId");
                            t.Title = GetStr(d, "title");
                            t.Artist = GetStr(d, "artist");
                            t.Duration = GetStr(d, "duration");
                            t.ThumbnailUrl = GetStr(d, "thumbnailUrl");
                            t.Index = idx++;
                            if (!string.IsNullOrEmpty(t.Title))
                            {
                                list.Add(t);
                            }
                        }
                    }
                    ActivePlaylistDetailsId = plId;
                    ActivePlaylistTracks = list;
                    if (PlaylistTracksUpdated != null) PlaylistTracksUpdated(plId, list);
                }
            }
            catch
            {
            }
        }
    }
}
