using System;
using System.Threading.Tasks;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// UWP 前端与 Win32 后台宿主之间的桥接接口。
    /// 生产实现为 ClashBackendBridge：FullTrustProcessLauncher 启动后台，文件目录传递命令与状态快照。
    /// 后续接入其他 IPC（命名管道 / AppService）时只需替换此接口实现。
    /// </summary>
    public interface IClashBackend
    {
        string StateDirectory { get; }

        Task StartAsync();

        Task<string> ReadStateJsonAsync();

        Task SendCommandAsync(string commandJson);

        Task WriteHeartbeatAsync();

        Task<string> StageImportFileAsync(string fileName, string content);

        DateTime? GetStateLastWriteTimeUtc();
    }
}
