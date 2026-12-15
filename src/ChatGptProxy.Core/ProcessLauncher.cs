using System.Diagnostics;
using System.Runtime.Versioning;

namespace ChatGptProxy.Core;

/// <summary>启动独立版 exe：可把代理变量只注入这一个进程，不碰注册表。</summary>
public interface IProcessLauncher
{
    void Start(string executablePath, string arguments, IReadOnlyDictionary<string, string>? environment);
}

[SupportedOSPlatform("windows")]
public sealed class ShellProcessLauncher : IProcessLauncher
{
    public void Start(string executablePath, string arguments, IReadOnlyDictionary<string, string>? environment)
    {
        var startInfo = new ProcessStartInfo(executablePath, arguments)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(executablePath)
        };

        if (environment is not null)
        {
            foreach (KeyValuePair<string, string> pair in environment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        Process.Start(startInfo);
    }
}
