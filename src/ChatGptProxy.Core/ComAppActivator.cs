using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ChatGptProxy.Core;

public interface IAppActivator
{
    /// <summary>通过 COM 激活打包应用，并透传启动参数。</summary>
    void Activate(string aumid, string arguments);
}

/// <summary>IApplicationActivationManager，MSIX 应用带参数启动的唯一官方途径。</summary>
[SupportedOSPlatform("windows")]
public sealed class ComAppActivator : IAppActivator
{
    private static readonly Guid ActivationManagerClsid = new("45BA127D-10A8-46EA-8AB7-56EA9078943C");

    public void Activate(string aumid, string arguments)
    {
        Type? type = Type.GetTypeFromCLSID(ActivationManagerClsid);
        if (type is null)
        {
            throw new InvalidOperationException("无法创建 IApplicationActivationManager");
        }

        object? instance = null;
        try
        {
            instance = Activator.CreateInstance(type);
            if (instance is not IApplicationActivationManager manager)
            {
                throw new InvalidOperationException("IApplicationActivationManager 接口转换失败");
            }

            int hr = manager.ActivateApplication(aumid, arguments, 0, out _);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance))
            {
                Marshal.ReleaseComObject(instance);
            }
        }
    }

    [ComImport]
    [Guid("2e941141-7f97-4756-ba1d-9decde894a3d")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments,
            int options,
            out uint processId);

        [PreserveSig]
        int ActivateForFile(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string itemArray,
            [MarshalAs(UnmanagedType.LPWStr)] string verb,
            out uint processId);

        [PreserveSig]
        int ActivateForProtocol(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string itemArray,
            out uint processId);
    }
}
