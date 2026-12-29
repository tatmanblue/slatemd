using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SlateMD;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows() && args is ["--register-file-types" or "--unregister-file-types"])
        {
            return WindowsFileTypes.Update(args[0] == "--register-file-types");
        }
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .StartWithClassicDesktopLifetime(args);
    }
}

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string[] args = desktop.Args ?? [];
            bool readOnly = args.Contains("--read-only");
            string[] paths = args.Where(arg => arg != "--read-only").ToArray();
            Queue<(string Path, bool ReadOnly)> pending = new();
            bool opening = false;
            desktop.MainWindow = new MainWindow(paths.FirstOrDefault(), EditorPreferences.DefaultPath, readOnly);
            if (paths.Length > 1)
            {
                QueueFiles(paths.Skip(1), readOnly);
            }

            if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
            {
                activation.Activated += (_, e) =>
                {
                    if (e is FileActivatedEventArgs files)
                    {
                        QueueFiles(files.Files.OfType<IStorageFile>()
                            .Select(file => file.TryGetLocalPath()).OfType<string>().ToArray(), false);
                    }
                };
            }

            void QueueFiles(IEnumerable<string> files, bool protect)
            {
                // Wait until the desktop lifetime has shown the startup window. Finder
                // can also deliver multiple batches while a previous file is loading.
                Dispatcher.UIThread.Post(async () =>
                {
                    foreach (string path in files)
                    {
                        pending.Enqueue((path, protect));
                    }
                    if (opening)
                    {
                        return;
                    }
                    opening = true;
                    try
                    {
                        while (pending.TryDequeue(out (string Path, bool ReadOnly) request))
                        {
                            await MainWindow.OpenFromShellAsync(desktop.Windows, request.Path,
                                EditorPreferences.DefaultPath, request.ReadOnly);
                        }
                    }
                    finally
                    {
                        opening = false;
                    }
                });
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
