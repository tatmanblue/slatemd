using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace SlateMD;

public sealed partial class MainWindow : Window
{
    private const int MIN_ZOOM = 70;
    private const int MAX_ZOOM = 200;
    private const int ZOOM_STEP = 10;
    private const int SIDEBAR_BREAKPOINT = 800;

    private readonly string initialPath;
    private string? currentPath;
    private CancellationTokenSource? loading;
    private IReadOnlyList<Section> sections = [];
    private Button? activeSection;
    private int zoom = 100;

    internal Task InitialLoad { get; private set; } = Task.CompletedTask;

    public MainWindow() : this(null) { }

    internal MainWindow(string? path)
    {
        InitializeComponent();
        initialPath = path ?? Path.Combine(AppContext.BaseDirectory, "Welcome.md");
        ReloadButton.IsEnabled = false;
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, DragOver);
        DragDrop.AddDropHandler(this, Drop);
        AddHandler(KeyDownEvent, HandleShortcut, RoutingStrategies.Tunnel);
        SizeChanged += (_, e) =>
        {
            if ((e.PreviousSize.Width < SIDEBAR_BREAKPOINT) != (e.NewSize.Width < SIDEBAR_BREAKPOINT))
            {
                Sidebar.IsVisible = e.NewSize.Width >= SIDEBAR_BREAKPOINT;
            }
        };
        Closed += (_, _) => loading?.Cancel();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Sidebar.IsVisible = ClientSize.Width >= SIDEBAR_BREAKPOINT;
        InitialLoad = OpenAsync(initialPath);
    }

    internal async Task OpenAsync(string path)
    {
        loading?.Cancel();
        using CancellationTokenSource request = new();
        loading = request;
        ErrorPanel.IsVisible = false;
        try
        {
            MarkdownFile file = await Task.Run(() => MarkdownFile.OpenAsync(path, request.Token), request.Token);
            request.Token.ThrowIfCancellationRequested();

            MarkdownView view = new(FollowLink);
            Control content = view.Render(file.Document);
            Vector position = currentPath == file.FilePath ? Reader.Offset : default;
            currentPath = file.FilePath;
            FileLabel.Text = Path.GetFileName(currentPath);
            ToolTip.SetTip(FileLabel, currentPath);
            Title = $"{FileLabel.Text} — SlateMD";
            ReloadButton.IsEnabled = true;
            sections = view.Sections;
            Page.Child = content;
            BuildOutline();
            Reader.Offset = position;
            Reader.UpdateLayout();
            UpdatePosition();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or InvalidDataException or NotSupportedException)
        {
            if (!request.IsCancellationRequested)
            {
                ShowError($"Could not open {Path.GetFileName(path)}. {exception.Message}");
            }
        }
        finally
        {
            if (loading == request)
            {
                loading = null;
            }
        }
    }

    private async void ChooseFile(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Markdown file",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Markdown") { Patterns = ["*.md", "*.markdown", "*.mdown", "*.mkd"] },
                FilePickerFileTypes.All
            ]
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
        if (currentPath is not null)
        {
            await OpenAsync(currentPath);
        }
    }

    private void BuildOutline()
    {
        Outline.Children.Clear();
        activeSection = null;
        if (sections.Count == 0)
        {
            Outline.Children.Add(new TextBlock
            {
                Margin = new Thickness(12, 8), Text = "No headings", Foreground = Brushes.SlateGray
            });
            return;
        }

        int rootLevel = sections.Min(section => section.Level);
        foreach (Section section in sections)
        {
            Button button = new()
            {
                Content = new TextBlock
                {
                    Text = section.Title,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                Padding = new Thickness(12 + (section.Level - rootLevel) * 13, 9, 8, 9)
            };
            button.Classes.Add("section");
            ToolTip.SetTip(button, section.Title);
            button.Click += (_, _) => JumpTo(section);
            Outline.Children.Add(button);
        }
    }

    private async void FollowLink(string target)
    {
        if (target.StartsWith('#'))
        {
            string anchor = Uri.UnescapeDataString(target[1..]);
            Section? match = sections.FirstOrDefault(section => section.Anchor == anchor);
            if (match is not null)
            {
                JumpTo(match);
            }
            else
            {
                ShowError("This heading could not be found.");
            }
        }
        else if (Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) && uri.Scheme is "https" or "http")
        {
            if (!await Launcher.LaunchUriAsync(uri))
            {
                ShowError("Could not open this link in the browser.");
            }
        }
        else
        {
            ShowError("Only heading links and web links are supported.");
        }
    }

    private void JumpTo(Section section)
    {
        if (section == sections[0] && section.Heading.TranslatePoint(default, Page) is { Y: 0 })
        {
            Reader.ScrollToHome();
        }
        else if (section.Heading.TranslatePoint(default, Reader) is Point point)
        {
            Reader.Offset = new Vector(0, Reader.Offset.Y + point.Y - 32);
        }
    }

    private void ReaderScrolled(object? sender, ScrollChangedEventArgs e) => UpdatePosition();

    private void UpdatePosition()
    {
        double range = Reader.ScrollBarMaximum.Y;
        double progress = range > 0 ? Reader.Offset.Y / range : 1;
        ProgressLabel.Text = $"{progress:P0} read";
        if (sections.Count == 0)
        {
            return;
        }

        int index = 0;
        for (int i = 1; i < sections.Count; i++)
        {
            if (sections[i].Heading.TranslatePoint(default, Reader) is not { Y: <= 44 })
            {
                break;
            }
            index = i;
        }
        if (range > 0 && progress >= 1)
        {
            index = sections.Count - 1;
        }
        Button selected = (Button)Outline.Children[index];
        if (activeSection != selected)
        {
            activeSection?.Classes.Remove("current");
            activeSection = selected;
            selected.Classes.Add("current");
            selected.BringIntoView();
        }
    }

    private void HandleShortcut(object? sender, KeyEventArgs e)
    {
        KeyModifiers command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (!e.KeyModifiers.HasFlag(command))
        {
            return;
        }
        switch (e.Key)
        {
            case Key.O: ChooseFile(this, e); break;
            case Key.R: Reload(this, e); break;
            case Key.OemPlus or Key.Add: ZoomIn(this, e); break;
            case Key.OemMinus or Key.Subtract: ZoomOut(this, e); break;
            case Key.D0 or Key.NumPad0: ResetZoom(this, e); break;
            default: return;
        }
        e.Handled = true;
    }

    private void SetZoom(int percent)
    {
        double progress = Reader.ScrollBarMaximum.Y > 0 ? Reader.Offset.Y / Reader.ScrollBarMaximum.Y : 0;
        zoom = Math.Clamp(percent, MIN_ZOOM, MAX_ZOOM);
        Page.LayoutTransform = new ScaleTransform(zoom / 100d, zoom / 100d);
        Reader.UpdateLayout();
        Reader.Offset = new Vector(0, progress * Reader.ScrollBarMaximum.Y);
        ZoomLabel.Content = $"{zoom}%";
        ZoomInButton.IsEnabled = zoom < MAX_ZOOM;
        ZoomOutButton.IsEnabled = zoom > MIN_ZOOM;
    }

    private void ZoomIn(object? sender, RoutedEventArgs e) => SetZoom(zoom + ZOOM_STEP);
    private void ZoomOut(object? sender, RoutedEventArgs e) => SetZoom(zoom - ZOOM_STEP);
    private void ResetZoom(object? sender, RoutedEventArgs e) => SetZoom(100);
    private void ToggleOutline(object? sender, RoutedEventArgs e) => Sidebar.IsVisible = !Sidebar.IsVisible;
    private void DismissError(object? sender, RoutedEventArgs e) => ErrorPanel.IsVisible = false;

    private void ShowError(string message)
    {
        ErrorMessage.Text = message;
        ErrorPanel.IsVisible = true;
    }
}
