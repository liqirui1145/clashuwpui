using System;
using System.Collections.Generic;
using Windows.Data.Json;

namespace ClashUwpUI.Services
{
    public sealed class BackendState
    {
        public string Status { get; set; } = "stopped";
        public string Error { get; set; } = "";
        public string CoreVersion { get; set; } = "";
        public string Controller { get; set; } = "";
        public int CorePid { get; set; }
        public int BackendMixedPort { get; set; }
        public int UptimeSeconds { get; set; }
        public bool BackendElevated { get; set; }

        public string Mode { get; set; } = "rule";
        public bool SystemProxyEnabled { get; set; }
        public bool QuickToolsHidden { get; set; }
        public bool QuickToolsNoticeDismissed { get; set; }
        public string TunPhase { get; set; } = "";
        public string TunError { get; set; } = "";
        public bool TunEnabled { get; set; }
        public string TunStack { get; set; } = "gvisor";

        public BackendIpInfo Ip { get; } = new BackendIpInfo();
        public BackendSystemInfo System { get; } = new BackendSystemInfo();
        public BackendPurity Purity { get; } = new BackendPurity();
        public BackendUnlock Unlock { get; } = new BackendUnlock();
        public BackendNodeCheck NodeCheck { get; } = new BackendNodeCheck();

        public int MixedPort { get; set; } = 17890;
        public int ControllerPort { get; set; } = 19090;
        public bool AllowLan { get; set; }
        public string LogLevel { get; set; } = "info";
        public bool Ipv6 { get; set; }
        public bool UnifiedDelay { get; set; } = true;
        public string TestUrl { get; set; } = "http://www.gstatic.com/generate_204";
        public string SystemProxyBypass { get; set; } = "";

        public string ActiveProfileId { get; set; } = "";
        public string SelectedGroup { get; set; } = "";

        public List<BackendProfile> Profiles { get; } = new List<BackendProfile>();
        public List<BackendGroup> Groups { get; } = new List<BackendGroup>();
        public List<BackendRule> Rules { get; } = new List<BackendRule>();
        public List<BackendConnection> Connections { get; } = new List<BackendConnection>();
        public List<BackendLog> Logs { get; } = new List<BackendLog>();

        public int RuleCount { get; set; }
        public int ConnectionCount { get; set; }
        public long UploadTotal { get; set; }
        public long DownloadTotal { get; set; }
        public long UploadSpeed { get; set; }
        public long DownloadSpeed { get; set; }
        public long MemoryUsage { get; set; }

        public static bool TryParse(string json, out BackendState state)
        {
            state = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                var root = JsonObject.Parse(json);
                var result = new BackendState();

                var backend = Obj(root, "backend");
                if (backend != null)
                {
                    result.Status = Str(backend, "status", "stopped");
                    result.Error = Str(backend, "error", "");
                    result.CoreVersion = Str(backend, "core_version", "");
                    result.Controller = Str(backend, "controller", "");
                    result.CorePid = Int(backend, "pid", 0);
                    result.BackendMixedPort = Int(backend, "mixed_port", 0);
                    result.UptimeSeconds = Int(backend, "uptime_seconds", 0);
                    result.BackendElevated = Bool(backend, "elevated", false);
                }

                result.Mode = Str(root, "mode", "rule").ToLowerInvariant();
                result.SystemProxyEnabled = Bool(root, "system_proxy_enabled", false);
                result.QuickToolsHidden = Bool(root, "quick_tools_hidden", false);
                result.QuickToolsNoticeDismissed = Bool(root, "quick_tools_notice_dismissed", false);
                result.TunPhase = Str(root, "tun_phase", "");
                result.TunError = Str(root, "tun_error", "");
                result.ActiveProfileId = Str(root, "active_profile_id", "");
                result.SelectedGroup = Str(root, "selected_group", "");

                var settings = Obj(root, "settings");
                if (settings != null)
                {
                    result.MixedPort = Int(settings, "mixed_port", 17890);
                    result.ControllerPort = Int(settings, "controller_port", 19090);
                    result.AllowLan = Bool(settings, "allow_lan", false);
                    result.LogLevel = Str(settings, "log_level", "info");
                    result.Ipv6 = Bool(settings, "ipv6", false);
                    result.UnifiedDelay = Bool(settings, "unified_delay", true);
                    result.TestUrl = Str(settings, "test_url", result.TestUrl);
                    result.SystemProxyBypass = Str(settings, "system_proxy_bypass", "");
                    result.TunEnabled = Bool(settings, "tun_enabled", false);
                    result.TunStack = Str(settings, "tun_stack", "gvisor");
                }

                var ip = Obj(root, "ip_info");
                if (ip != null)
                {
                    result.Ip.State = Str(ip, "state", "idle");
                    result.Ip.Ip = Str(ip, "ip", "");
                    result.Ip.Country = Str(ip, "country", "");
                    result.Ip.CountryCode = Str(ip, "country_code", "");
                    result.Ip.Region = Str(ip, "region", "");
                    result.Ip.City = Str(ip, "city", "");
                    result.Ip.Isp = Str(ip, "isp", "");
                    result.Ip.Org = Str(ip, "org", "");
                    result.Ip.Asn = Str(ip, "asn", "");
                    result.Ip.Timezone = Str(ip, "timezone", "");
                    result.Ip.Latitude = Num(ip, "latitude", 0);
                    result.Ip.Longitude = Num(ip, "longitude", 0);
                    result.Ip.Via = Str(ip, "via", "");
                    result.Ip.Updated = Str(ip, "updated", "");
                    result.Ip.AutoRefreshIn = Int(ip, "auto_refresh_in", 0);
                    result.Ip.Error = Str(ip, "error", "");
                }

                var sys = Obj(root, "system_info");
                if (sys != null)
                {
                    result.System.OsName = Str(sys, "os_name", "");
                    result.System.OsBuild = Str(sys, "os_build", "");
                    result.System.OsArch = Str(sys, "os_arch", "");
                    result.System.Autostart = Bool(sys, "autostart", false);
                    result.System.Elevated = Bool(sys, "elevated", false);
                    result.System.AppVersion = Str(sys, "app_version", "");
                }

                var purity = Obj(root, "purity");
                if (purity != null)
                {
                    result.Purity.State = Str(purity, "state", "idle");
                    result.Purity.Checking = Bool(purity, "checking", false);
                    result.Purity.Ip = Str(purity, "ip", "");
                    result.Purity.Score = Int(purity, "score", 0);
                    result.Purity.Grade = Str(purity, "grade", "");
                    result.Purity.Summary = Str(purity, "summary", "");
                    result.Purity.CheckedAt = Str(purity, "checked_at", "");
                    result.Purity.Location = Str(purity, "location", "");
                    result.Purity.TypeName = Str(purity, "type", "");
                    result.Purity.Coverage = Str(purity, "coverage", "");
                    result.Purity.LowConfidence = Bool(purity, "low_confidence", false);
                    result.Purity.AutoRefreshIn = Int(purity, "auto_refresh_in", 0);
                    result.Purity.Error = Str(purity, "error", "");
                    foreach (var item in Arr(purity, "factors"))
                    {
                        if (!(item.ValueType == JsonValueType.Object)) continue;
                        var o = item.GetObject();
                        result.Purity.Factors.Add(new BackendPurityFactor
                        {
                            Id = Str(o, "id", ""),
                            Label = Str(o, "label", ""),
                            Detail = Str(o, "detail", ""),
                            Status = Str(o, "status", "info"),
                            Delta = Int(o, "delta", 0)
                        });
                    }
                }

                var unlock = Obj(root, "unlock");
                if (unlock != null)
                {
                    result.Unlock.State = Str(unlock, "state", "idle");
                    result.Unlock.Checking = Bool(unlock, "checking", false);
                    result.Unlock.Error = Str(unlock, "error", "");
                    foreach (var item in Arr(unlock, "items"))
                    {
                        if (!(item.ValueType == JsonValueType.Object)) continue;
                        var o = item.GetObject();
                        result.Unlock.Items.Add(new BackendUnlockItem
                        {
                            Key = Str(o, "key", ""),
                            Name = Str(o, "name", ""),
                            Status = Str(o, "status", "pending"),
                            Region = Str(o, "region", ""),
                            Detail = Str(o, "detail", ""),
                            CheckedAt = Str(o, "checked_at", "")
                        });
                    }
                }

                var nodeCheck = Obj(root, "node_check");
                if (nodeCheck != null)
                {
                    result.NodeCheck.Enabled = Bool(nodeCheck, "enabled", true);
                    result.NodeCheck.IntervalMinutes = Int(nodeCheck, "interval_minutes", 10);
                    result.NodeCheck.SnoozeMinutes = Int(nodeCheck, "snooze_minutes", 30);
                    result.NodeCheck.Url = Str(nodeCheck, "url", "http://www.gstatic.com/generate_204");
                    result.NodeCheck.State = Str(nodeCheck, "state", "idle");
                    result.NodeCheck.Message = Str(nodeCheck, "message", "");
                    result.NodeCheck.LastCheckAt = Str(nodeCheck, "last_check_at", "");
                    result.NodeCheck.Group = Str(nodeCheck, "group", "");
                    result.NodeCheck.CurrentNode = Str(nodeCheck, "current_node", "");
                    result.NodeCheck.CurrentDelay = Int(nodeCheck, "current_delay", -1);
                    result.NodeCheck.CurrentOk = Bool(nodeCheck, "current_ok", true);
                    result.NodeCheck.BestNode = Str(nodeCheck, "best_node", "");
                    result.NodeCheck.BestDelay = Int(nodeCheck, "best_delay", -1);
                }

                foreach (var item in Arr(root, "profiles"))
                {
                    if (!(item.ValueType == JsonValueType.Object)) continue;
                    var o = item.GetObject();
                    result.Profiles.Add(new BackendProfile
                    {
                        Id = Str(o, "id", ""),
                        Name = Str(o, "name", "未命名配置"),
                        Type = Str(o, "type", "local"),
                        Host = Str(o, "host", ""),
                        Updated = Str(o, "updated", ""),
                        Size = Long(o, "size", 0),
                        Selected = Bool(o, "selected", false)
                    });
                }

                foreach (var item in Arr(root, "groups"))
                {
                    if (!(item.ValueType == JsonValueType.Object)) continue;
                    var o = item.GetObject();
                    var group = new BackendGroup
                    {
                        Name = Str(o, "name", ""),
                        Type = Str(o, "type", "Group"),
                        Now = Str(o, "now", ""),
                        Selectable = Bool(o, "selectable", false)
                    };
                    foreach (var mEl in Arr(o, "members"))
                    {
                        if (!(mEl.ValueType == JsonValueType.Object)) continue;
                        var m = mEl.GetObject();
                        group.Members.Add(new BackendMember
                        {
                            Name = Str(m, "name", ""),
                            Type = Str(m, "type", "Proxy"),
                            Latency = Int(m, "latency", -1),
                            Alive = Bool(m, "alive", true),
                            Current = Bool(m, "current", false)
                        });
                    }
                    result.Groups.Add(group);
                }

                foreach (var item in Arr(root, "rules"))
                {
                    if (!(item.ValueType == JsonValueType.Object)) continue;
                    var o = item.GetObject();
                    result.Rules.Add(new BackendRule
                    {
                        Type = Str(o, "type", ""),
                        Payload = Str(o, "payload", ""),
                        Proxy = Str(o, "proxy", "")
                    });
                }

                foreach (var item in Arr(root, "connections"))
                {
                    if (!(item.ValueType == JsonValueType.Object)) continue;
                    var o = item.GetObject();
                    result.Connections.Add(new BackendConnection
                    {
                        Name = Str(o, "name", ""),
                        Subtitle = Str(o, "subtitle", ""),
                        Detail = Str(o, "detail", ""),
                        Chain = Str(o, "chain", "")
                    });
                }

                foreach (var item in Arr(root, "logs"))
                {
                    if (!(item.ValueType == JsonValueType.Object)) continue;
                    var o = item.GetObject();
                    result.Logs.Add(new BackendLog
                    {
                        Time = Str(o, "time", ""),
                        Level = Str(o, "level", "info"),
                        Message = Str(o, "message", "")
                    });
                }

                result.RuleCount = Int(root, "rule_count", result.Rules.Count);
                result.ConnectionCount = Int(root, "connection_count", result.Connections.Count);
                result.UploadTotal = Long(root, "upload_total", 0);
                result.DownloadTotal = Long(root, "download_total", 0);
                result.UploadSpeed = Long(root, "upload_speed", 0);
                result.DownloadSpeed = Long(root, "download_speed", 0);
                result.MemoryUsage = Long(root, "memory_usage", 0);
                state = result;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static JsonObject Obj(JsonObject obj, string key)
        {
            if (obj == null) return null;
            try
            {
                var value = obj.GetNamedValue(key);
                return value.ValueType == JsonValueType.Object ? value.GetObject() : null;
            }
            catch
            {
                return null;
            }
        }

        private static JsonArray Arr(JsonObject obj, string key)
        {
            if (obj == null) return new JsonArray();
            try
            {
                var value = obj.GetNamedValue(key);
                return value.ValueType == JsonValueType.Array ? value.GetArray() : new JsonArray();
            }
            catch
            {
                return new JsonArray();
            }
        }

        private static string Str(JsonObject obj, string key, string fallback)
        {
            if (obj == null) return fallback;
            try
            {
                var value = obj.GetNamedValue(key);
                return value.ValueType == JsonValueType.String ? value.GetString() : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private static bool Bool(JsonObject obj, string key, bool fallback)
        {
            if (obj == null) return fallback;
            try
            {
                var value = obj.GetNamedValue(key);
                return value.ValueType == JsonValueType.Boolean ? value.GetBoolean() : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private static int Int(JsonObject obj, string key, int fallback)
        {
            if (obj == null) return fallback;
            try
            {
                var value = obj.GetNamedValue(key);
                return value.ValueType == JsonValueType.Number ? (int)value.GetNumber() : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private static double Num(JsonObject obj, string key, double fallback)
        {
            if (obj == null) return fallback;
            try
            {
                var value = obj.GetNamedValue(key);
                return value.ValueType == JsonValueType.Number ? value.GetNumber() : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private static long Long(JsonObject obj, string key, long fallback)
        {
            if (obj == null) return fallback;
            try
            {
                var value = obj.GetNamedValue(key);
                return value.ValueType == JsonValueType.Number ? (long)value.GetNumber() : fallback;
            }
            catch
            {
                return fallback;
            }
        }
    }

    public sealed class BackendProfile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public string Host { get; set; }
        public string Updated { get; set; }
        public long Size { get; set; }
        public bool Selected { get; set; }
    }

    public sealed class BackendGroup
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public string Now { get; set; }
        public bool Selectable { get; set; }
        public List<BackendMember> Members { get; } = new List<BackendMember>();
    }

    public sealed class BackendMember
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public int Latency { get; set; }
        public bool Alive { get; set; }
        public bool Current { get; set; }
    }

    public sealed class BackendRule
    {
        public string Type { get; set; }
        public string Payload { get; set; }
        public string Proxy { get; set; }
    }

    public sealed class BackendConnection
    {
        public string Name { get; set; }
        public string Subtitle { get; set; }
        public string Detail { get; set; }
        public string Chain { get; set; }
    }

    public sealed class BackendLog
    {
        public string Time { get; set; }
        public string Level { get; set; }
        public string Message { get; set; }
    }

    public sealed class BackendIpInfo
    {
        public string State { get; set; } = "idle";
        public string Ip { get; set; } = "";
        public string Country { get; set; } = "";
        public string CountryCode { get; set; } = "";
        public string Region { get; set; } = "";
        public string City { get; set; } = "";
        public string Isp { get; set; } = "";
        public string Org { get; set; } = "";
        public string Asn { get; set; } = "";
        public string Timezone { get; set; } = "";
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public string Via { get; set; } = "";
        public string Updated { get; set; } = "";
        public int AutoRefreshIn { get; set; }
        public string Error { get; set; } = "";
    }

    public sealed class BackendSystemInfo
    {
        public string OsName { get; set; } = "";
        public string OsBuild { get; set; } = "";
        public string OsArch { get; set; } = "";
        public bool Autostart { get; set; }
        public bool Elevated { get; set; }
        public string AppVersion { get; set; } = "";
    }

    public sealed class BackendPurity
    {
        public string State { get; set; } = "idle";
        public bool Checking { get; set; }
        public string Ip { get; set; } = "";
        public int Score { get; set; }
        public string Grade { get; set; } = "";
        public string Summary { get; set; } = "";
        public string CheckedAt { get; set; } = "";
        public string Location { get; set; } = "";
        public string TypeName { get; set; } = "";
        public string Coverage { get; set; } = "";
        public bool LowConfidence { get; set; }
        public int AutoRefreshIn { get; set; }
        public string Error { get; set; } = "";
        public List<BackendPurityFactor> Factors { get; } = new List<BackendPurityFactor>();
    }

    public sealed class BackendPurityFactor
    {
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
        public string Detail { get; set; } = "";
        public string Status { get; set; } = "info";
        public int Delta { get; set; }
    }

    public sealed class BackendUnlock
    {
        public string State { get; set; } = "idle";
        public bool Checking { get; set; }
        public string Error { get; set; } = "";
        public List<BackendUnlockItem> Items { get; } = new List<BackendUnlockItem>();
    }

    public sealed class BackendUnlockItem
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string Status { get; set; } = "pending";
        public string Region { get; set; } = "";
        public string Detail { get; set; } = "";
        public string CheckedAt { get; set; } = "";
    }

    public sealed class BackendNodeCheck
    {
        public bool Enabled { get; set; } = true;
        public int IntervalMinutes { get; set; } = 10;
        public int SnoozeMinutes { get; set; } = 30;
        public string Url { get; set; } = "http://www.gstatic.com/generate_204";
        public string State { get; set; } = "idle";
        public string Message { get; set; } = "";
        public string LastCheckAt { get; set; } = "";
        public string Group { get; set; } = "";
        public string CurrentNode { get; set; } = "";
        public int CurrentDelay { get; set; } = -1;
        public bool CurrentOk { get; set; } = true;
        public string BestNode { get; set; } = "";
        public int BestDelay { get; set; } = -1;
    }
}
