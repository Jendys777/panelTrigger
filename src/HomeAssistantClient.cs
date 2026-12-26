using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SnowblindMusic
{
    public class HaEntityState
    {
        public string EntityId { get; set; }
        public string Domain { get; set; }
        public string FriendlyName { get; set; }
        public string RawState { get; set; }
        public string DisplayValue { get; set; }
        public string Unit { get; set; }
        public bool IsOn { get; set; }
        public bool IsToggleable { get; set; }
        public bool IsTriggerable { get; set; }

        public HaEntityState()
        {
            EntityId = "";
            Domain = "";
            FriendlyName = "";
            RawState = "";
            DisplayValue = "";
            Unit = "";
        }
    }

    public class HaSnapshot
    {
        public bool Configured { get; set; }
        public bool Connected { get; set; }
        public string ErrorMessage { get; set; }
        public List<HaEntityState> Entities { get; set; }

        public HaSnapshot()
        {
            ErrorMessage = "";
            Entities = new List<HaEntityState>();
        }
    }

    public class HomeAssistantClient : IDisposable
    {
        private readonly HttpClient _http;
        private Timer _pollTimer;
        private volatile bool _enabled;
        private int _polling;
        private string _url = "";
        private string _token = "";
        private List<string> _selectedEntities = new List<string>();

        public HaSnapshot Current { get; private set; }
        public event Action<HaSnapshot> Updated;

        private static readonly HashSet<string> ToggleDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "light", "switch", "input_boolean", "fan", "automation"
        };

        private static readonly HashSet<string> TriggerDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "scene", "script", "button", "input_button"
        };

        public HomeAssistantClient()
        {
            _http = new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(5);
            Current = new HaSnapshot();
        }

        public void Configure(bool enabled, string url, string token, List<string> selectedEntities)
        {
            _enabled = enabled;
            _url = (url ?? "").Trim().TrimEnd('/');
            _token = (token ?? "").Trim();
            _selectedEntities = selectedEntities != null ? new List<string>(selectedEntities) : new List<string>();

            if (_enabled)
            {
                if (_pollTimer == null)
                {
                    _pollTimer = new Timer(PollCallback, null, 200, 5000);
                }
                else
                {
                    _pollTimer.Change(150, 5000);
                }
            }
            else if (_pollTimer != null)
            {
                _pollTimer.Dispose();
                _pollTimer = null;
            }
        }

        public void RefreshNow()
        {
            if (_enabled && _pollTimer != null)
            {
                _pollTimer.Change(50, 5000);
            }
        }

        private void PollCallback(object state)
        {
            if (!_enabled) return;
            if (Interlocked.Exchange(ref _polling, 1) != 0) return;
            try
            {
                HaSnapshot snap = PollSync();
                Current = snap;
                if (Updated != null) Updated(snap);
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        private HaSnapshot PollSync()
        {
            HaSnapshot snap = new HaSnapshot();
            if (string.IsNullOrEmpty(_url) || string.IsNullOrEmpty(_token))
            {
                snap.Configured = false;
                snap.Connected = false;
                snap.ErrorMessage = "Zadej URL a token v Nastavení → Home Assistant";
                return snap;
            }

            snap.Configured = true;
            if (_selectedEntities == null || _selectedEntities.Count == 0)
            {
                snap.Connected = true;
                snap.ErrorMessage = "Vyber entity v Nastavení → Home Assistant";
                return snap;
            }

            try
            {
                List<HaEntityState> all = FetchAllStatesSync(_url, _token);
                Dictionary<string, HaEntityState> map = new Dictionary<string, HaEntityState>(StringComparer.OrdinalIgnoreCase);
                foreach (HaEntityState e in all) map[e.EntityId] = e;

                foreach (string id in _selectedEntities)
                {
                    HaEntityState found;
                    if (map.TryGetValue(id, out found))
                    {
                        snap.Entities.Add(found);
                    }
                }
                snap.Connected = true;
            }
            catch (Exception ex)
            {
                snap.Connected = false;
                snap.ErrorMessage = "Chyba spojení s HA: " + ex.Message;
            }
            return snap;
        }

        public static List<HaEntityState> FetchAllStatesSync(string baseUrl, string token)
        {
            string url = (baseUrl ?? "").Trim().TrimEnd('/') + "/api/states";
            using (HttpClient client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(6);
                HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", (token ?? "").Trim());
                HttpResponseMessage resp = client.SendAsync(req).GetAwaiter().GetResult();
                if (!resp.IsSuccessStatusCode)
                {
                    throw new Exception("HTTP " + (int)resp.StatusCode);
                }
                string json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                return ParseStatesJson(json);
            }
        }

        public void TriggerEntity(HaEntityState entity)
        {
            if (entity == null || string.IsNullOrEmpty(_url) || string.IsNullOrEmpty(_token)) return;
            if (!entity.IsToggleable && !entity.IsTriggerable) return;

            string domain = entity.Domain;
            string service = entity.IsToggleable ? "toggle" : ((domain == "button" || domain == "input_button") ? "press" : "turn_on");
            string endpoint = _url + "/api/services/" + domain + "/" + service;
            string body = "{\"entity_id\":\"" + entity.EntityId.Replace("\"", "") + "\"}";

            Task.Run(delegate
            {
                try
                {
                    HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
                    req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    _http.SendAsync(req).GetAwaiter().GetResult();
                    Thread.Sleep(250);
                    RefreshNow();
                }
                catch { }
            });
        }

        private static List<HaEntityState> ParseStatesJson(string json)
        {
            List<HaEntityState> list = new List<HaEntityState>();
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 16 * 1024 * 1024;
            object parsed = ser.DeserializeObject(json);
            System.Collections.IEnumerable arr = parsed as System.Collections.IEnumerable;
            if (arr == null) return list;

            foreach (object itemObj in arr)
            {
                Dictionary<string, object> d = itemObj as Dictionary<string, object>;
                if (d == null) continue;

                string entityId = GetStr(d, "entity_id");
                if (string.IsNullOrEmpty(entityId)) continue;

                int dot = entityId.IndexOf('.');
                string domain = dot > 0 ? entityId.Substring(0, dot).ToLowerInvariant() : "";
                string rawState = GetStr(d, "state");

                Dictionary<string, object> attrs = d.ContainsKey("attributes")
                    ? d["attributes"] as Dictionary<string, object>
                    : null;

                string friendly = GetStr(attrs, "friendly_name");
                if (string.IsNullOrEmpty(friendly)) friendly = entityId;
                string unit = GetStr(attrs, "unit_of_measurement");

                HaEntityState st = new HaEntityState();
                st.EntityId = entityId;
                st.Domain = domain;
                st.FriendlyName = friendly;
                st.RawState = rawState;
                st.Unit = unit;
                st.IsToggleable = ToggleDomains.Contains(domain);
                st.IsTriggerable = TriggerDomains.Contains(domain);
                st.IsOn = string.Equals(rawState, "on", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(rawState, "open", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(rawState, "heat", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(rawState, "playing", StringComparison.OrdinalIgnoreCase);
                st.DisplayValue = FormatState(rawState, unit, attrs, domain);

                list.Add(st);
            }

            list.Sort(delegate(HaEntityState a, HaEntityState b)
            {
                return string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static string FormatState(string raw, string unit, Dictionary<string, object> attrs, string domain)
        {
            if (string.IsNullOrEmpty(raw)) return "—";
            string low = raw.ToLowerInvariant();

            if (domain == "climate" && attrs != null)
            {
                string cur = GetStr(attrs, "current_temperature");
                string target = GetStr(attrs, "temperature");
                if (!string.IsNullOrEmpty(cur))
                {
                    return !string.IsNullOrEmpty(target) ? (cur + " °C → " + target + " °C") : (cur + " °C");
                }
            }

            if (low == "on") return "Zapnuto";
            if (low == "off") return "Vypnuto";
            if (low == "unavailable") return "Nedostupné";
            if (low == "unknown") return "Neznámé";
            if (low == "home") return "Doma";
            if (low == "not_home") return "Pryč";
            if (low == "open") return "Otevřeno";
            if (low == "closed") return "Zavřeno";

            if (!string.IsNullOrEmpty(unit))
            {
                return raw + " " + unit;
            }
            return raw;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }

        public void Dispose()
        {
            Configure(false, "", "", null);
            try { _http.Dispose(); } catch { }
        }
    }
}
