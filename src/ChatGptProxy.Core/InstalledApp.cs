namespace ChatGptProxy.Core;

/// <summary>探测到的 ChatGPT 桌面版信息，打包安装时带 AUMID。</summary>
public sealed class InstalledApp
{
    public string DisplayName { get; init; } = "ChatGPT";

    public string? PackageFullName { get; init; }

    public string? FamilyName { get; init; }

    public string? AppId { get; init; } = "App";

    public string? Version { get; init; }

    public string? InstallPath { get; init; }

    public string? ExecutablePath { get; init; }

    public bool IsPackaged => !string.IsNullOrEmpty(FamilyName);

    public string? Aumid => IsPackaged ? $"{FamilyName}!{AppId}" : null;

    public string VersionText => string.IsNullOrEmpty(Version) ? "已安装" : Version!;
}

public interface IAppLocator
{
    InstalledApp? Find();
}
