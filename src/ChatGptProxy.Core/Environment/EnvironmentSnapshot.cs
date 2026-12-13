using System.Text.Json;

namespace ChatGptProxy.Core.Env;

/// <summary>写入前的原始状态。null 表示当时该变量不存在。</summary>
public sealed class EnvironmentSnapshot
{
    public string ProxyUrl { get; set; } = string.Empty;

    /// <summary>本次实际写入的 NO_PROXY（含用户原有条目），还原时用于判断是不是本工具写的。</summary>
    public string? AppliedNoProxy { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    public Dictionary<string, string?> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class SnapshotStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static bool Exists(string path) => File.Exists(path);

    public static EnvironmentSnapshot? Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            string json = File.ReadAllText(path);
            EnvironmentSnapshot? snapshot = JsonSerializer.Deserialize<EnvironmentSnapshot>(json, JsonOptions);
            if (snapshot is not null)
            {
                var normalized = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string?> pair in snapshot.Values)
                {
                    normalized[pair.Key] = pair.Value;
                }

                snapshot.Values = normalized;
            }

            return snapshot;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(EnvironmentSnapshot snapshot, string path)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(snapshot, JsonOptions);
        string temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    public static void Delete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 删除失败不影响还原结果
        }
    }
}
