using System.Text.Json;
using System.Text.Json.Serialization;

namespace GPTProxy.Core;

/// <summary>用户可配置项，保存在 GPTProxy.exe 同目录的 settings.json。</summary>
public sealed class AppSettings
{
    public const string ThemeSystem = "System";
    public const string ThemeLight = "Light";
    public const string ThemeDark = "Dark";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string ProxyHost { get; set; } = "127.0.0.1";

    public int ProxyPort { get; set; } = 7897;

    /// <summary>
    /// 界面外观：System 跟随系统，Light 浅色，Dark 深色（对应 WPF 的 ThemeMode）。
    /// 非法值统一回退为 System。
    /// </summary>
    public string ThemeMode { get; set; } = ThemeSystem;

    /// <summary>
    /// 让 ChatGPT 内部的 Rust/Node 组件也拿到代理。MSIX 版写用户级环境变量（临时写入、启动后还原），
    /// 独立版只把变量注入 ChatGPT 子进程，不碰注册表。
    /// </summary>
    public bool SetUserEnvironmentVariables { get; set; } = true;

    /// <summary>
    /// 启动完成后立即按快照还原环境变量。ChatGPT 及其子进程在创建时已继承代理设置，
    /// 还原后注册表里不留值，其它程序不会被顺带代理。
    /// </summary>
    public bool RestoreEnvironmentAfterLaunch { get; set; } = true;

    [JsonIgnore]
    public ProxyEndpoint Endpoint => new() { Host = ProxyHost, Port = ProxyPort };

    public static AppSettings Load(string? path = null)
    {
        string file = path ?? AppPaths.SettingsFile;
        var settings = new AppSettings();

        try
        {
            if (File.Exists(file))
            {
                string json = File.ReadAllText(file);
                settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
        }
        catch
        {
            settings = new AppSettings();
        }

        settings.Normalize();
        return settings;
    }

    public void Save(string? path = null)
    {
        Normalize();

        string file = path ?? AppPaths.SettingsFile;
        string? directory = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(this, JsonOptions);
        string temp = file + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, file, overwrite: true);
    }

    private void Normalize()
    {
        ThemeMode = ThemeMode?.Trim().ToLowerInvariant() switch
        {
            "light" => ThemeLight,
            "dark" => ThemeDark,
            _ => ThemeSystem
        };

        if (!ProxyEndpoint.TryCreate(ProxyHost, ProxyPort.ToString(), out ProxyEndpoint endpoint))
        {
            ProxyHost = "127.0.0.1";
            ProxyPort = 7897;
            return;
        }

        ProxyHost = endpoint.Host;
        ProxyPort = endpoint.Port;
    }
}
