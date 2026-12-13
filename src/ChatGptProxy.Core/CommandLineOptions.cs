namespace ChatGptProxy.Core;

/// <summary>只保留两个命令行开关：静默启动、连通性自检。</summary>
public sealed record CommandLineOptions(bool Launch, bool Test)
{
    public static CommandLineOptions Parse(IEnumerable<string> args)
    {
        bool launch = false;
        bool test = false;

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
        }

        return new CommandLineOptions(launch, test);
    }
}
