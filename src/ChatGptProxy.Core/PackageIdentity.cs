namespace ChatGptProxy.Core;

/// <summary>
/// MSIX 包全名解析。格式：Name_Version_Architecture_ResourceId_PublisherId，
/// 例如 OpenAI.Codex_2p2nqsd0c76g0_26.908.4834.0_x64__8wekyb3d8bbwe。
/// </summary>
public static class PackageIdentity
{
    private static readonly string[] ChatGptPackagePrefixes =
    {
        "OpenAI.Codex_",
        "OpenAI.ChatGPT_"
    };

    public static bool IsChatGptPackage(string? packageFullName)
    {
        if (string.IsNullOrWhiteSpace(packageFullName))
        {
            return false;
        }

        foreach (string prefix in ChatGptPackagePrefixes)
        {
            if (packageFullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryParseVersion(string? packageFullName, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(packageFullName))
        {
            return false;
        }

        string[] parts = packageFullName.Split('_');
        if (parts.Length < 2)
        {
            return false;
        }

        if (!Version.TryParse(parts[1], out Version? parsed))
        {
            return false;
        }

        version = parsed;
        return true;
    }

    /// <summary>包族名 = 包名 + "_" + PublisherId（最后一段）。</summary>
    public static string? BuildFamilyName(string? packageFullName)
    {
        if (string.IsNullOrWhiteSpace(packageFullName))
        {
            return null;
        }

        string[] parts = packageFullName.Split('_');
        if (parts.Length < 2)
        {
            return null;
        }

        return parts[0] + "_" + parts[^1];
    }
}
