using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace ClashUwpUI.Backend;

/// <summary>
/// 当前用户 WinINET 系统代理管理。开启时备份原设置，关闭或宿主退出时恢复。
/// </summary>
internal sealed class SystemProxyManager
{
    private const string InternetSettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const int InternetOptionRefresh = 37;
    private const int InternetOptionSettingsChanged = 39;

    private readonly string _backupPath;
    private readonly Action<string, string> _log;

    public SystemProxyManager(string backupPath, Action<string, string> log)
    {
        _backupPath = backupPath;
        _log = log;
    }

    public bool IsEnabledByUs => File.Exists(_backupPath);

    public void Enable(int port, string bypass)
    {
        using var key = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, writable: true)
            ?? throw new InvalidOperationException("无法打开当前用户 Internet Settings 注册表项。");

        if (!File.Exists(_backupPath))
        {
            var backup = new SystemProxyBackup
            {
                HasEnable = key.GetValue("ProxyEnable") != null,
                Enable = key.GetValue("ProxyEnable") is int e ? e : 0,
                HasServer = key.GetValue("ProxyServer") != null,
                Server = key.GetValue("ProxyServer") as string ?? "",
                HasOverride = key.GetValue("ProxyOverride") != null,
                Override = key.GetValue("ProxyOverride") as string ?? ""
            };
            File.WriteAllText(_backupPath, JsonSerializer.Serialize(backup, BackendHost.JsonOptions));
        }

        key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
        key.SetValue("ProxyServer", "127.0.0.1:" + port, RegistryValueKind.String);
        if (!string.IsNullOrWhiteSpace(bypass))
        {
            key.SetValue("ProxyOverride", bypass, RegistryValueKind.String);
        }

        NotifyWinInet();
        _log("info", $"系统代理已开启：127.0.0.1:{port}");
    }

    public void Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, writable: true);
            if (key == null)
            {
                return;
            }

            if (File.Exists(_backupPath))
            {
                var backup = JsonSerializer.Deserialize<SystemProxyBackup>(
                    File.ReadAllText(_backupPath), BackendHost.JsonOptions);
                if (backup != null)
                {
                    if (backup.HasEnable)
                        key.SetValue("ProxyEnable", backup.Enable, RegistryValueKind.DWord);
                    else
                        key.DeleteValue("ProxyEnable", throwOnMissingValue: false);

                    if (backup.HasServer)
                        key.SetValue("ProxyServer", backup.Server, RegistryValueKind.String);
                    else
                        key.DeleteValue("ProxyServer", throwOnMissingValue: false);

                    if (backup.HasOverride)
                        key.SetValue("ProxyOverride", backup.Override, RegistryValueKind.String);
                    else
                        key.DeleteValue("ProxyOverride", throwOnMissingValue: false);
                }
            }
            else
            {
                key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
            }

            NotifyWinInet();
            if (File.Exists(_backupPath))
            {
                File.Delete(_backupPath);
            }

            _log("info", "系统代理已关闭，原系统代理设置已恢复。");
        }
        catch (Exception ex)
        {
            _log("error", "关闭系统代理时出错：" + ex.Message);
        }
    }

    public void RestoreQuietly()
    {
        try
        {
            if (File.Exists(_backupPath))
            {
                Disable();
            }
        }
        catch
        {
            // 退出阶段尽力恢复。
        }
    }

    private static void NotifyWinInet()
    {
        InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
        InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
    }

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);
}
