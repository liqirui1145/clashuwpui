using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Storage;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// 文件桥接：UWP 把命令写成 cmd-*.json，Win32 后台宿主（由 FullTrustProcessLauncher 启动）
    /// 读取命令并写入 state.json。全程只访问应用 LocalState，不依赖 localhost 回环，也不受 AppContainer
    /// 网络隔离影响。
    /// </summary>
    public sealed class ClashBackendBridge : IClashBackend
    {
        private readonly string _incomingDirectory;
        private readonly string _heartbeatPath;
        private readonly string _statePath;
        private readonly string _stateDirectory;

        public ClashBackendBridge()
        {
            _stateDirectory = Path.Combine(ApplicationData.Current.LocalFolder.Path, "Backend");
            _incomingDirectory = Path.Combine(_stateDirectory, "incoming");
            _heartbeatPath = Path.Combine(_stateDirectory, "ui.heartbeat");
            _statePath = Path.Combine(_stateDirectory, "state.json");
        }

        public string StateDirectory => _stateDirectory;

        public async Task StartAsync()
        {
            Directory.CreateDirectory(_stateDirectory);
            Directory.CreateDirectory(_incomingDirectory);

            // 心跳必须在启动后台前写好，后台宿主据 --watchdog 在 UWP 退出后自动收尾。
            await WriteHeartbeatAsync();

            // 重载参数是清单里的参数组 ID（见 Package.appxmanifest 的 desktop:ParameterGroup），不是命令行。
            // 后台宿主自行从自身安装路径推导本包的 LocalState\Backend 目录。
            await FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync("watchdog");
        }

        public async Task<string> ReadStateJsonAsync()
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(_statePath))
                    {
                        return null;
                    }

                    // 以共享读写 + 允许删除方式打开：后台宿主用原子替换更新状态文件时不会与读取冲突。
                    using (var stream = new FileStream(_statePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                    {
                        return reader.ReadToEnd();
                    }
                }
                catch
                {
                    return null;
                }
            });
        }

        public async Task SendCommandAsync(string commandJson)
        {
            await Task.Run(() =>
            {
                Directory.CreateDirectory(_stateDirectory);
                var name = "cmd-" + DateTime.UtcNow.Ticks.ToString("D18") + "-" + Guid.NewGuid().ToString("N") + ".json";
                var finalPath = Path.Combine(_stateDirectory, name);
                var tmpPath = finalPath + ".tmp";
                File.WriteAllText(tmpPath, commandJson, new UTF8Encoding(false));
                try
                {
                    File.Move(tmpPath, finalPath);
                }
                catch
                {
                    try { File.Delete(tmpPath); } catch { }
                    throw;
                }
            });
        }

        public async Task WriteHeartbeatAsync()
        {
            await Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(_stateDirectory);
                    File.WriteAllText(_heartbeatPath, DateTime.UtcNow.ToString("O"));
                }
                catch
                {
                }
            });
        }

        public async Task<string> StageImportFileAsync(string fileName, string content)
        {
            var safeName = Path.GetFileName(fileName);
            if (string.IsNullOrWhiteSpace(safeName))
            {
                safeName = "local-" + Guid.NewGuid().ToString("N") + ".yaml";
            }

            var uniqueName = Guid.NewGuid().ToString("N").Substring(0, 8) + "-" + safeName;
            await Task.Run(() =>
            {
                Directory.CreateDirectory(_incomingDirectory);
                File.WriteAllText(Path.Combine(_incomingDirectory, uniqueName), content, new UTF8Encoding(false));
            });
            return uniqueName;
        }

        public DateTime? GetStateLastWriteTimeUtc()
        {
            try
            {
                return File.Exists(_statePath) ? File.GetLastWriteTimeUtc(_statePath) : (DateTime?)null;
            }
            catch
            {
                return null;
            }
        }
    }
}
