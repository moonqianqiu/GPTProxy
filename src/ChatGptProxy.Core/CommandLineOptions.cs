namespace ChatGptProxy.Core;

/// <summary>命令行开关：静默启动、连通性自检、UI 冒烟。</summary>
public sealed record CommandLineOptions(bool Launch, bool Test, bool UiSmoke)
{
    public static CommandLineOptions Parse(IEnumerable<string> args)
    {
        bool launch = false;
        bool test = false;
        bool uiSmoke = false;

        foreach (string arg in args)
        {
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
        }

        return new CommandLineOptions(launch, test, uiSmoke);
    }
}
