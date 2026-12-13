param(
    [Parameter(Mandatory = $true)]
    [string]$PublishDir
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $PublishDir)) {
    throw "发布目录不存在：$PublishDir"
}

# 这些组件没有被本程序直接使用；WinUI 基础控件和运行时引导程序不在删除范围内。
$patterns = @(
    'Microsoft.Windows.AI*',
    'Microsoft.Windows.Widgets*',
    'Microsoft.Windows.Workloads*',
    'Microsoft.Windows.Vision*',
    'Microsoft.Windows.SemanticSearch*',
    'Microsoft.Windows.Internal.Vision*',
    'Microsoft.Windows.Private.Workloads*',
    'Microsoft.Windows.ApplicationModel.Background*',
    'Microsoft.Windows.AppNotifications*',
    'Microsoft.Windows.BadgeNotifications*',
    'Microsoft.Windows.PushNotifications*',
    'Microsoft.Windows.Media.Capture*',
    'Microsoft.Windows.Security.AccessControl*',
    'Microsoft.Windows.Storage*',
    'Microsoft.Windows.System.Power*',
    'Microsoft.Windows.System.Projection*',
    'Microsoft.Windows.Management.Deployment*',
    'Microsoft.Security.Authentication.OAuth*',
    'Microsoft.Graphics.Imaging*',
    'Microsoft.InteractiveExperiences*',
    'Microsoft.Web.WebView2*',
    'WebView2Loader.dll',
    'NpuDetect',
    'RestartAgent.exe',
    'PushNotificationsLongRunningTask.ProxyStub.dll',
    'workloads*.json',
    'Microsoft.UI.Xaml.Phone.dll',
    '*.pdb'
)

foreach ($pattern in $patterns) {
    Get-ChildItem -Path $PublishDir -Filter $pattern -File -ErrorAction SilentlyContinue |
        Remove-Item -Force
}

# 只保留中文和英文的 WinUI 资源；其它语言目录直接删除。
Get-ChildItem -Path $PublishDir -Directory -ErrorAction SilentlyContinue |
    Where-Object {
        $_.Name -match '^[a-z]{2}(-[A-Za-z]+)?$' -and
        $_.Name -notin @('zh-CN', 'zh-TW', 'en-us')
    } |
    Remove-Item -Recurse -Force

# Phone 的语言资源随主 DLL 一起删除。
Get-ChildItem -Path $PublishDir -Recurse -Filter 'Microsoft.UI.Xaml.Phone.dll.mui' -File -ErrorAction SilentlyContinue |
    Remove-Item -Force
