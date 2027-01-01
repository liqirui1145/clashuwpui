using System.Text.Json.Serialization;

namespace ClashUwpUI.Backend;

public sealed class AppSettings
{
    public int MixedPort { get; set; } = 17890;
    public int ControllerPort { get; set; } = 19090;
    public string Secret { get; set; } = "";
    public bool AllowLan { get; set; } = false;
    public string LogLevel { get; set; } = "info";
    public bool Ipv6 { get; set; } = false;
    public bool UnifiedDelay { get; set; } = true;
    public string TestUrl { get; set; } = "http://www.gstatic.com/generate_204";
    public string SystemProxyBypass { get; set; } =
        "<local>;localhost;127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;172.22.*;172.23.*;172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;172.30.*;172.31.*;192.168.*";
    public string Mode { get; set; } = "rule";
    public string SelectedGroup { get; set; } = "";
    public bool SystemProxyEnabled { get; set; } = false;
    public bool TunEnabled { get; set; } = false;
    public string TunStack { get; set; } = "gvisor";
    public bool QuickToolsHidden { get; set; } = false;
    public bool QuickToolsNoticeDismissed { get; set; } = false;
    public bool NodeCheckEnabled { get; set; } = true;
    public int NodeCheckIntervalMinutes { get; set; } = 10;
    public string NodeCheckUrl { get; set; } = "http://www.gstatic.com/generate_204";
    public int NodeCheckSnoozeMinutes { get; set; } = 30;
    public DateTime NodeCheckSnoozeUntilUtc { get; set; } = DateTime.MinValue;

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}

public sealed class ProfileInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "local";
    public string Url { get; set; } = "";
    public string File { get; set; } = "";
    public string UpdatedUtc { get; set; } = "";
    public long Size { get; set; }
}

public sealed class ProfilesDocument
{
    public string ActiveId { get; set; } = "";
    public List<ProfileInfo> Items { get; set; } = new();
}

public sealed class SystemProxyBackup
{
    public bool HasEnable { get; set; }
    public int Enable { get; set; }
    public bool HasServer { get; set; }
    public string Server { get; set; } = "";
    public bool HasOverride { get; set; }
    public string Override { get; set; } = "";
}

public sealed class LogLine
{
    public string Time { get; set; } = "";
    public string Level { get; set; } = "info";
    public string Message { get; set; } = "";
}

/// <summary>首页“IP 信息”卡片的数据（来自 ipwho.is，经 Mihomo 混合端口出站，不写入日志）。</summary>
public sealed class IpInfoSnapshot
{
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
}

[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(ProfilesDocument))]
[JsonSerializable(typeof(SystemProxyBackup))]
internal partial class BackendJsonContext : JsonSerializerContext
{
}
