using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.Win32;

namespace GPTProxy.Core;

/// <summary>
/// 优先从 MSIX 包仓库读取（无需管理员、无需 PowerShell），
/// 找不到再回退到常见安装目录，兼容非商店安装。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAppLocator : IAppLocator
{
    private const string RepositoryPath =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    private static readonly string[] FallbackExecutables =
    {
        @"%LOCALAPPDATA%\Programs\ChatGPT\ChatGPT.exe",
        @"%LOCALAPPDATA%\Programs\chatgpt\ChatGPT.exe",
        @"%LOCALAPPDATA%\ChatGPT\ChatGPT.exe",
        @"%ProgramFiles%\ChatGPT\ChatGPT.exe",
        @"%ProgramFiles(x86)%\ChatGPT\ChatGPT.exe"
    };

    public InstalledApp? Find() => FindPackaged() ?? FindUnpackaged();

    private static InstalledApp? FindPackaged()
    {
        try
        {
            using RegistryKey? repository = Registry.CurrentUser.OpenSubKey(RepositoryPath);
            if (repository is null)
            {
                return null;
            }

            InstalledApp? best = null;
            Version? bestVersion = null;

            foreach (string packageFullName in repository.GetSubKeyNames())
            {
                if (!PackageIdentity.IsChatGptPackage(packageFullName))
                {
                    continue;
                }

                PackageIdentity.TryParseVersion(packageFullName, out Version? version);
                if (!ShouldTake(version, bestVersion, hasBest: best is not null))
                {
                    continue;
                }

                InstalledApp? candidate = ReadPackage(repository, packageFullName, version);
                if (candidate is null)
                {
                    continue;
                }

                best = candidate;
                bestVersion = version;
            }

            return best;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 还没选中任何包时先收一个；之后只接受版本更高的包（包名解析不出版本时不参与比较）。
    /// </summary>
    private static bool ShouldTake(Version? candidate, Version? bestVersion, bool hasBest) =>
        !hasBest || (candidate is not null && (bestVersion is null || candidate > bestVersion));

    private static InstalledApp? ReadPackage(RegistryKey repository, string packageFullName, Version? packageVersion)
    {
        try
        {
            using RegistryKey? package = repository.OpenSubKey(packageFullName);
            string? installPath = package?.GetValue("PackageRootFolder") as string;
            if (string.IsNullOrEmpty(installPath) || !Directory.Exists(installPath))
            {
                return null;
            }

            string displayName = "ChatGPT";
            string appId = "App";
            string? versionText = packageVersion?.ToString();
            string? executable = null;

            string manifestPath = Path.Combine(installPath, "AppxManifest.xml");
            if (File.Exists(manifestPath))
            {
                try
                {
                    XDocument document = XDocument.Load(manifestPath);
                    XNamespace ns = document.Root?.Name.Namespace ?? XNamespace.None;

                    XElement? application = document.Root?
                        .Element(ns + "Applications")?
                        .Element(ns + "Application");
                    if (application is not null)
                    {
                        appId = application.Attribute("Id")?.Value ?? appId;
                        string? relativeExe = application.Attribute("Executable")?.Value;
                        if (!string.IsNullOrEmpty(relativeExe))
                        {
                            string fullPath = Path.Combine(installPath, relativeExe.Replace('/', '\\'));
                            if (File.Exists(fullPath))
                            {
                                executable = fullPath;
                            }
                        }
                    }

                    string? identityVersion = document.Root?
                        .Element(ns + "Identity")?
                        .Attribute("Version")?
                        .Value;
                    if (!string.IsNullOrEmpty(identityVersion))
                    {
                        versionText = identityVersion;
                    }

                    string? manifestName = document.Root?
                        .Element(ns + "Properties")?
                        .Element(ns + "DisplayName")?
                        .Value;
                    if (!string.IsNullOrWhiteSpace(manifestName) &&
                        !manifestName.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase))
                    {
                        displayName = manifestName;
                    }
                }
                catch
                {
                    // 清单解析失败时用包名信息兜底
                }
            }

            executable ??= Path.Combine(installPath, "app", "ChatGPT.exe");
            if (!File.Exists(executable))
            {
                return null;
            }

            return new InstalledApp
            {
                DisplayName = displayName,
                PackageFullName = packageFullName,
                FamilyName = PackageIdentity.BuildFamilyName(packageFullName),
                AppId = appId,
                Version = versionText,
                InstallPath = installPath,
                ExecutablePath = executable
            };
        }
        catch
        {
            return null;
        }
    }

    private static InstalledApp? FindUnpackaged()
    {
        foreach (string raw in FallbackExecutables)
        {
            string path = Environment.ExpandEnvironmentVariables(raw);
            if (!File.Exists(path))
            {
                continue;
            }

            return new InstalledApp
            {
                ExecutablePath = path,
                InstallPath = Path.GetDirectoryName(path),
                FamilyName = null,
                Version = null
            };
        }

        return null;
    }
}
