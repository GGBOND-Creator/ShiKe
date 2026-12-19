using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace Shike;

internal static class LinuxEntry
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--cli")
            return Program.Main(args[1..]);
        if (args.FirstOrDefault() == "--version")
        {
            Console.WriteLine("Shike " + typeof(LinuxEntry).Assembly.GetName().Version.ToString(3));
            return 0;
        }
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            Console.Error.WriteLine("拾刻桌面版需要 X11 或 XWayland。终端用法请运行 shike --cli --help。");
            return 1;
        }
        try
        {
            Vault.Prepare();
            FileStream session;
            try
            {
                session = new FileStream(Path.Combine(StoragePaths.Root, "desktop.lock"),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                File.WriteAllText(Path.Combine(StoragePaths.Root, "show.request"), "");
                return 0;
            }
            using (session)
                return AppBuilder.Configure<ShikeApp>().UseX11().UseSkia()
                    .StartWithClassicDesktopLifetime(args, ShutdownMode.OnMainWindowClose);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"拾刻启动失败（{ex.GetType().Name}），请检查桌面环境和用户目录权限。");
            return 1;
        }
    }
}

public sealed class ShikeApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                desktop.MainWindow = new PlannerWindow(Vault.Load(StoragePaths.Agenda));
            }
            catch (Exception ex)
            {
                desktop.MainWindow = new Window
                {
                    Title = "拾刻", Width = 440, Height = 168,
                    Content = new TextBlock
                    {
                        Margin = new Thickness(22),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Text = $"无法打开日程（{ex.GetType().Name}）。已保留原文件。请检查数据目录权限和 local.key 密钥。\n{StoragePaths.Root}"
                    }
                };
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
