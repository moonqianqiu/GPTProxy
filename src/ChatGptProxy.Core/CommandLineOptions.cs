namespace ChatGptProxy.Core;

/// <summary>命令行开关：静默启动、连通性自检、UI 冒烟、界面截图。</summary>
public sealed record CommandLineOptions(bool Launch, bool Test, bool UiSmoke, string? ShotPath = null)
{
    public static CommandLineOptions Parse(IEnumerable<string> args)
    {
        bool launch = false;
        bool test = false;
        bool uiSmoke = false;
        string? shotPath = null;

        using IEnumerator<string> it = args.GetEnumerator();
        while (it.MoveNext())
        {
            string arg = it.Current;

            if (string.Equals(arg, "--launch", StringComparison.OrdinalIgnoreCase))
            {
                launch = true;
            }
            else if (string.Equals(arg, "--test", StringComparison.OrdinalIgnoreCase))
            {
                test = true;
            }
            else if (string.Equals(arg, "--ui-smoke", StringComparison.OrdinalIgnoreCase))
            {
                uiSmoke = true;
            }
            else if (arg.StartsWith("--shot=", StringComparison.OrdinalIgnoreCase))
            {
                shotPath = arg["--shot=".Length..].Trim('"');
            }
            else if (string.Equals(arg, "--shot", StringComparison.OrdinalIgnoreCase) && it.MoveNext())
            {
                shotPath = it.Current.Trim('"');
            }
        }

        return new CommandLineOptions(launch, test, uiSmoke, string.IsNullOrWhiteSpace(shotPath) ? null : shotPath);
    }
}
