using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SlateMD;

public sealed partial class MainWindow
{
    private static readonly FilePickerFileType markdown = new("Markdown")
    {
        Patterns = MarkdownFile.Extensions.Select(extension => "*" + extension).ToArray()
    };

    private bool busy;
    private bool closing;
    private bool externalChange;

    internal Task InitialLoad { get; private set; } = Task.CompletedTask;

    internal static async Task<MainWindow> OpenFromShellAsync(IReadOnlyList<Window> windows, string path,
        string? settingsPath, bool readOnly = false)
    {
        // Finder may deliver an open event while the startup window is still loading.
        MainWindow? first = windows.OfType<MainWindow>().FirstOrDefault();
        if (first is not null)
        {
            await first.InitialLoad;
        }

        MainWindow? existing = windows.OfType<MainWindow>().FirstOrDefault(window =>
            window.session.Path is string current && MarkdownFile.SamePath(current, path));
        if (existing is not null)
        {
            if (existing.WindowState == WindowState.Minimized)
            {
                existing.WindowState = WindowState.Normal;
            }
            existing.Activate();
            return existing;
        }

        // Only the bundled welcome page can be replaced without disturbing a document.
        if (first is { IsVisible: true, busy: false } && first.session.Path == MarkdownFile.WelcomePath
            && !first.session.IsDirty)
        {
            await first.OpenAsync(path, readOnly);
            first.Activate();
            return first;
        }

        MainWindow next = new(path, settingsPath, readOnly);
        next.Show();
        await next.InitialLoad;
        return next;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        AdjustLayout();
        InitialLoad = OpenAsync(initialPath, initialReadOnly);
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (closing || e.Cancel)
        {
            return;
        }
        if (busy)
        {
            e.Cancel = true;
            return;
        }
        if (session.IsDirty)
        {
            e.Cancel = true;
            await RunFileAction(async () => closing = await CanLeaveAsync());
            if (closing)
            {
                Dispatcher.UIThread.Post(Close);
            }
        }
    }

    private async Task RunFileAction(Func<Task> action)
    {
        if (busy)
        {
            return;
        }
        busy = true;
        Editor.IsReadOnly = true;
        ErrorPanel.IsVisible = false;
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or InvalidDataException or NotSupportedException)
        {
            ShowError(exception.Message);
        }
        finally
        {
            busy = false;
            UpdateStatus();
        }
    }

    private async Task<bool> CanLeaveAsync()
    {
        if (!session.IsDirty)
        {
            return true;
        }
        FileDecision answer = await FilePrompt.AskAsync(this, $"Save changes to {session.Name}?",
            "If you discard these changes, they will be lost.", "Save", "Discard");
        return answer == FileDecision.Secondary || (answer == FileDecision.Primary && await SaveCoreAsync(false));
    }

    internal Task NewAsync() => RunFileAction(async () =>
    {
        if (await CanLeaveAsync())
        {
            SetDocument(new DocumentSession(), preferredMode == DocumentMode.Split ? preferredMode : DocumentMode.Source);
        }
    });

    internal Task OpenAsync(string path, bool readOnly = false) => RunFileAction(async () =>
    {
        if (!await CanLeaveAsync())
        {
            return;
        }
        MarkdownFile file = await Task.Run(() => MarkdownFile.OpenAsync(path));
        if (readOnly)
        {
            file = file with { IsReadOnly = true };
        }
        SetDocument(new DocumentSession(file), MarkdownFile.SamePath(file.FilePath, MarkdownFile.WelcomePath)
            ? DocumentMode.Read : preferredMode);
    });

    private async void ChooseFile(object? sender, RoutedEventArgs e)
    {
        if (busy)
        {
            return;
        }
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Markdown file",
            AllowMultiple = false,
            FileTypeFilter = [markdown, FilePickerFileTypes.All]
        });

        if (files.Count > 0)
        {
            await OpenLocalFile(files[0]);
        }
    }

    private static void DragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Drop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.DataTransfer.TryGetFile() is IStorageFile file)
        {
            await OpenLocalFile(file);
        }
    }

    private async Task OpenLocalFile(IStorageFile file)
    {
        if (file.TryGetLocalPath() is string path)
        {
            await OpenAsync(path);
        }
        else
        {
            ShowError("Choose a file stored on this computer.");
        }
    }

    private async void Reload(object? sender, RoutedEventArgs e)
    {
        if (session.Path is string path)
        {
            await OpenAsync(path, session.IsReadOnly);
        }
    }

    private async void NewDocument(object? sender, RoutedEventArgs e) => await NewAsync();
    private async void Save(object? sender, RoutedEventArgs e) => await SaveAsync(false);
    private async void SaveAs(object? sender, RoutedEventArgs e) => await SaveAsync(true);

    internal Task SaveAsync(bool saveAs) => RunFileAction(() => SaveCoreAsync(saveAs));

    private async Task<bool> SaveCoreAsync(bool saveAs)
    {
        string? target = session.Path;
        if (saveAs || target is null || session.IsReadOnly)
        {
            IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Markdown as",
                SuggestedFileName = session.IsReadOnly ? "Copy of " + session.Name : session.Name,
                DefaultExtension = "md",
                FileTypeChoices = [markdown, FilePickerFileTypes.All],
                ShowOverwritePrompt = true
            });
            if (file is null)
            {
                return false;
            }
            target = file.TryGetLocalPath() ?? throw new IOException("Choose a local file.");
        }
        else if (!session.IsDirty)
        {
            return true;
        }

        try
        {
            await session.SaveAsync(target);
        }
        catch (FileChangedException)
        {
            externalChange = true;
            FileDecision answer = await FilePrompt.AskAsync(this, "File changed on disk",
                $"{session.Name} was modified or deleted outside SlateMD. Save a copy to keep both versions.",
                "Save a copy", "Overwrite");
            if (answer == FileDecision.Primary)
            {
                return await SaveCoreAsync(true);
            }
            if (answer != FileDecision.Secondary)
            {
                return false;
            }
            await session.SaveAsync(target, overwriteChanges: true);
        }

        externalChange = false;
        return true;
    }

    private async void CheckDisk(object? sender, EventArgs e)
    {
        if (busy || session.Saved is not MarkdownFile snapshot)
        {
            return;
        }
        try
        {
            bool changed = await Task.Run(snapshot.HasChangedAsync);
            if (!busy && ReferenceEquals(session.Saved, snapshot))
            {
                externalChange = changed;
                UpdateStatus();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowError($"Unable to check for changes. {exception.Message}");
        }
    }
}
