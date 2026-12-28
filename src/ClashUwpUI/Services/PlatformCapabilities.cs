using System;
using System.Globalization;
using Windows.Foundation.Metadata;
using Windows.System.Profile;
using Windows.UI.ViewManagement;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// 运行期能力探测。所有版本差异都通过 ApiInformation / 系统版本完成，
    /// 不在 XAML 中静态引用 1803+ 才存在的属性，因此最低 16299 不会解析失败。
    /// </summary>
    internal static class PlatformCapabilities
    {
        public const string UniversalApiContract = "Windows.Foundation.UniversalApiContract";

        // NavigationView、Acrylic、Reveal 均在 Windows 10 1709 (UniversalApiContract v5) 引入。
        public const int FallCreatorsUpdateContractVersion = 5;

        public const int FallCreatorsUpdateBuild = 16299;
        public const int Windows11FirstBuild = 22000;

        static PlatformCapabilities()
        {
            ulong raw;
            if (!ulong.TryParse(
                AnalyticsInfo.VersionInfo.DeviceFamilyVersion,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out raw))
            {
                OsVersion = new Version(0, 0);
                HasOsVersion = false;
                return;
            }

            int major = (int)((raw >> 48) & 0xFFFF);
            int minor = (int)((raw >> 32) & 0xFFFF);
            int build = (int)((raw >> 16) & 0xFFFF);
            int revision = (int)(raw & 0xFFFF);

            if (major == 0)
            {
                OsVersion = new Version(0, 0);
                HasOsVersion = false;
                return;
            }

            OsVersion = new Version(major, minor, build, revision);
            HasOsVersion = true;
        }

        /// <summary>从 AnalyticsInfo.VersionInfo.DeviceFamilyVersion 解码的系统版本；不可解析时为 0.0。</summary>
        public static Version OsVersion { get; }

        public static bool HasOsVersion { get; }

        /// <summary>Windows 11（含未来更高版本）为 true；Windows 10 21H2 及以下为 false。</summary>
        public static bool IsWindows11OrGreater =>
            HasOsVersion &&
            (OsVersion.Major > 10 ||
             (OsVersion.Major == 10 && OsVersion.Build >= Windows11FirstBuild));

        /// <summary>Windows 10 1709 ~ 21H2。Reveal 仅在这个窗口内启用。</summary>
        public static bool IsWindows10RevealWindow =>
            HasOsVersion &&
            OsVersion.Major == 10 &&
            OsVersion.Build >= FallCreatorsUpdateBuild &&
            OsVersion.Build < Windows11FirstBuild;

        /// <summary>原生 AcrylicBrush 可用：UniversalApiContract v5 且类型存在。</summary>
        public static bool SupportsAcrylic =>
            ApiInformation.IsApiContractPresent(UniversalApiContract, FallCreatorsUpdateContractVersion) &&
            ApiInformation.IsTypePresent("Windows.UI.Xaml.Media.AcrylicBrush");

        /// <summary>
        /// Reveal 只在 Win10 1709~21H2 且 API 存在、非高对比度时启用。
        /// Win11 自动禁用；对于无法识别版本的系统采取保守策略（禁用）。
        /// </summary>
        public static bool SupportsReveal
        {
            get
            {
                if (!IsWindows10RevealWindow || IsWindows11OrGreater)
                {
                    return false;
                }

                if (!ApiInformation.IsApiContractPresent(UniversalApiContract, FallCreatorsUpdateContractVersion) ||
                    !ApiInformation.IsTypePresent("Windows.UI.Xaml.Media.RevealBrush"))
                {
                    return false;
                }

                try
                {
                    return !new AccessibilitySettings().HighContrast;
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
