using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Highlighting;
using Markdig.Syntax;

namespace SlateMD;

public sealed partial class MainWindow : Window
{
    private const int MIN_ZOOM = 70;
    private const int MAX_ZOOM = 200;
    private const int ZOOM_STEP = 10;
    private const int SIDEBAR_BREAKPOINT = 800;

    private readonly string initialPath;
    private readonly string? preferencesPath;
    private readonly bool initialReadOnly;
    private readonly FontFamily sourceFont;
    private DocumentMode preferredMode;
    private readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private DocumentSession session = new();
    private DocumentMode mode;
    private IReadOnlyList<Section> sections = [];
    private Button? activeSection;
    private int zoom = 100;
    private bool changingLayout;
    private bool outlineRequested = true;
    private double splitFraction = 0.5;
    private int revision;
    private int renderedRevision = -1;

    public MainWindow() : this(null) { }

    internal MainWindow(string? path, string? settingsPath = null, bool readOnly = false)
    {
        InitializeComponent();
        initialPath = path ?? MarkdownFile.WelcomePath;
        initialReadOnly = readOnly;
        preferencesPath = settingsPath;
        EditorPreferences preferences = settingsPath is null ? new() : EditorPreferences.Load(settingsPath);
        preferredMode = preferences.Mode;
        outlineRequested = preferences.Outline;
        splitFraction = Math.Clamp(preferences.SplitFraction, 0.15, 0.85);
        Editor.WordWrap = preferences.Wrap;
        Editor.ShowLineNumbers = preferences.LineNumbers;
        sourceFont = Editor.FontFamily;
        if (!preferences.Monospace)
        {
            Editor.FontFamily = FontFamily;
        }
        Editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition("MarkDown");
        Editor.SyntaxHighlighting.GetNamedColor("Heading").Foreground = new SimpleHighlightingBrush(Color.Parse("#4845BB"));
        Editor.SyntaxHighlighting.GetNamedColor("BlockQuote").Foreground = new SimpleHighlightingBrush(Color.Parse("#507775"));
        Editor.SyntaxHighlighting.GetNamedColor("Link").Foreground = new SimpleHighlightingBrush(Color.Parse("#2D62A6"));
        Editor.SyntaxHighlighting.GetNamedColor("Code").Foreground = new SimpleHighlightingBrush(Color.Parse("#964571"));
        Editor.TextArea.TextView.Margin = new Thickness(10, 0, 0, 0);
        Editor.TextArea.SelectionBrush = Brush.Parse("#CCD3FF");
        Editor.TextArea.SelectionForeground = Brush.Parse("#19243B");
        Editor.Document = session.Buffer;
        Editor.TextChanged += SourceChanged;
        Editor.TextArea.Caret.PositionChanged += (_, _) => UpdateCaret();
        Editor.TextArea.TextView.ScrollOffsetChanged += EditorScrolled;
        previewTimer.Tick += PreviewTick;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, DragOver, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DropEvent, Drop, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, HandleShortcut, RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => AdjustLayout();
        Activated += CheckDisk;
        Closed += (_, _) =>
        {
            revision++;
            previewTimer.Stop();
            if (preferencesPath is not null)
            {
                RememberDivider();
                new EditorPreferences
                {
                    Mode = preferredMode, SplitFraction = splitFraction, Outline = outlineRequested,
                    Wrap = Editor.WordWrap, LineNumbers = Editor.ShowLineNumbers,
                    Monospace = Editor.FontFamily == sourceFont, Zoom = zoom
                }.Save(preferencesPath);
            }
        };
        SetMode(DocumentMode.Read);
        SetZoom(preferences.Zoom);
    }

    private void SetDocument(DocumentSession next, DocumentMode nextMode)
    {
        bool reload = session.Path is not null && session.Path == next.Path;
        int caret = reload ? Editor.CaretOffset : 0;
        double progress = reload ? ScrollFraction() : 0;
        changingLayout = true;
        session = next;
        externalChange = false;
        Editor.SearchPanel?.Close();
        Editor.Document = next.Buffer;
        Editor.CaretOffset = Math.Min(caret, next.Buffer.TextLength);
        revision++;
        SetMode(nextMode, progress);
    }

    private void ChangeMode(object? sender, RoutedEventArgs e) =>
        SetMode(sender == ReadButton ? DocumentMode.Read : sender == SplitButton ? DocumentMode.Split : DocumentMode.Source);

    private void RememberDivider()
    {
        ColumnDefinition left = Panes.ColumnDefinitions[0];
        ColumnDefinition right = Panes.ColumnDefinitions[2];
        if (mode == DocumentMode.Split && left.ActualWidth + right.ActualWidth > 0)
        {
            splitFraction = left.ActualWidth / (left.ActualWidth + right.ActualWidth);
        }
    }

    internal void SetMode(DocumentMode next, double? position = null)
    {
        double progress = position ?? ScrollFraction();
        if (!changingLayout && IsVisible)
        {
            preferredMode = next;
        }
        changingLayout = true;
        RememberDivider();
        ColumnDefinition left = Panes.ColumnDefinitions[0];
        ColumnDefinition right = Panes.ColumnDefinitions[2];
        mode = next;
        bool split = mode == DocumentMode.Split;
        ReadButton.Classes.Set("current", mode == DocumentMode.Read);
        SourceButton.Classes.Set("current", mode == DocumentMode.Source);
        SplitButton.Classes.Set("current", split);
        Editor.IsVisible = EditorTools.IsVisible = mode != DocumentMode.Read;
        Divider.IsVisible = split;
        Reader.IsVisible = mode != DocumentMode.Source;
        left.MinWidth = right.MinWidth = split ? 175 : 0;
        left.Width = new GridLength(split ? splitFraction : Editor.IsVisible ? 1 : 0, GridUnitType.Star);
        right.Width = new GridLength(split ? 1 - splitFraction : Reader.IsVisible ? 1 : 0, GridUnitType.Star);
        PageMargin.Padding = split ? new Thickness(24, 24, 24, 60) : new Thickness(42, 40, 42, 80);
        AdjustLayout();
        if (renderedRevision != revision || (Reader.IsVisible && Page.Child is null))
        {
            previewTimer.Stop();
            Render(MarkdownFile.Parse(session.Buffer.Text));
        }
        UpdateStatus();
        UpdateLayout();
        Reader.Offset = new Vector(0, progress * Reader.ScrollBarMaximum.Y);
        if (Editor.IsVisible)
        {
            ScrollEditor(progress * EditorRange);
            Editor.TextArea.Focus();
        }
        changingLayout = false;
        UpdatePosition();
    }

    private void AdjustLayout()
    {
        double width = ClientSize.Width;
        Wordmark.IsVisible = width >= 810;
        FileLabel.IsVisible = width >= 760;
        Logo.IsVisible = BrandDivider.IsVisible = width >= 710;
        WordCount.IsVisible = width >= 830;
        FontButton.IsVisible = width >= 730;
        Sidebar.IsVisible = outlineRequested && width >= SIDEBAR_BREAKPOINT;
    }

    private void ToggleOutline(object? sender, RoutedEventArgs e)
    {
        outlineRequested = !Sidebar.IsVisible;
        Sidebar.IsVisible = outlineRequested;
    }

    private void SourceChanged(object? sender, EventArgs e)
    {
        if (changingLayout)
        {
            return;
        }
        revision++;
        UpdateStatus();
        previewTimer.Stop();
        previewTimer.Start();
    }

    private async void PreviewTick(object? sender, EventArgs e)
    {
        previewTimer.Stop();
        int version = revision;
        string source = session.Buffer.Text;
        MarkdownDocument document = await Task.Run(() => MarkdownFile.Parse(source));
        if (version == revision && renderedRevision != version)
        {
            Render(document);
        }
    }

    private void Render(MarkdownDocument document)
    {
        MarkdownView view = new(FollowLink);
        if (Reader.IsVisible)
        {
            Page.Child = view.Render(document);
        }
        else
        {
            view.CollectHeadings(document);
            Page.Child = null;
        }
        renderedRevision = revision;
        sections = view.Sections;
        BuildOutline();
        WordCount.Text = $"{CountWords(session.Buffer.Text):N0} words";
        Reader.UpdateLayout();
        UpdatePosition();
    }

    private static int CountWords(string text)
    {
        int words = 0;
        bool inWord = false;
        foreach (char character in text)
        {
            if (!char.IsWhiteSpace(character))
            {
                if (!inWord)
                {
                    words++;
                }
                inWord = true;
            }
            else
            {
                inWord = false;
            }
        }
        return words;
    }

    private void UpdateStatus()
    {
        bool dirty = session.IsDirty;
        Editor.IsReadOnly = busy || session.IsReadOnly || mode == DocumentMode.Read;
        ProtectedHint.IsVisible = session.IsReadOnly;
        EditActions.IsVisible = !session.IsReadOnly;
        EditActions.IsEnabled = !Editor.IsReadOnly;
        ReplaceButton.IsVisible = !session.IsReadOnly;
        OpenButton.Classes.Set("open", session.IsReadOnly);
        SaveButton.Classes.Set("open", !session.IsReadOnly);
        FileLabel.Text = session.Name;
        ToolTip.SetTip(FileLabel, session.Path ?? "New document");
        Title = $"{(dirty ? "* " : "")}{session.Name} — SlateMD";
        ReloadButton.IsEnabled = session.Path is not null;
        SaveButton.IsEnabled = !busy && (dirty || session.Path is null);
        DirtyDot.IsVisible = dirty;
        StatusLabel.Text = externalChange ? "Changed on disk" : dirty ? "Unsaved changes" :
            session.IsReadOnly ? "Read-only" : mode == DocumentMode.Read ? "Reading" :
            session.Path is null ? "New document" : "Saved";
        StatusLabel.Foreground = externalChange ? Brushes.Firebrick : Brush.Parse("#485878");
        EncodingLabel.Text = $"{session.EncodingName}   {session.NewLineName}";
        WrapButton.Classes.Set("current", Editor.WordWrap);
        FontButton.Classes.Set("current", Editor.FontFamily == sourceFont);
        NumbersButton.Classes.Set("current", Editor.ShowLineNumbers);
        UpdateCaret();
    }

    private void UpdateCaret()
    {
        CaretLabel.IsVisible = Editor.IsVisible;
        if (Editor.IsVisible)
        {
            CaretLabel.Text = $"Ln {Editor.TextArea.Caret.Line}, Col {Editor.TextArea.Caret.Column}";
            if (!changingLayout && mode == DocumentMode.Source)
            {
                UpdatePosition();
            }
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
        if (Editor.IsVisible)
        {
            int line = Math.Min(section.Line, Editor.Document.LineCount);
            Editor.CaretOffset = Editor.Document.GetLineByNumber(line).Offset;
            Editor.ScrollToLine(line);
            Editor.TextArea.Focus();
        }
        if (Reader.IsVisible && section.Heading.TranslatePoint(default, Reader) is Point point)
        {
            Reader.Offset = new Vector(0, Reader.Offset.Y + point.Y - 40);
        }
    }

    private void ScrollEditor(double offset)
    {
        Avalonia.Controls.Primitives.IScrollable view = Editor.TextArea.TextView;
        view.Offset = new Vector(view.Offset.X, offset);
    }

    private double EditorRange => Math.Max(0, Editor.ExtentHeight - Editor.ViewportHeight);

    private double ScrollFraction() => mode == DocumentMode.Source
        ? EditorRange > 0 ? Editor.VerticalOffset / EditorRange : 0
        : Reader.ScrollBarMaximum.Y > 0 ? Reader.Offset.Y / Reader.ScrollBarMaximum.Y : 0;

    private void EditorScrolled(object? sender, EventArgs e)
    {
        if (changingLayout || !Editor.IsVisible)
        {
            return;
        }
        if (mode == DocumentMode.Split && EditorRange > 0)
        {
            double target = Reader.ScrollBarMaximum.Y * Editor.VerticalOffset / EditorRange;
            if (Math.Abs(target - Reader.Offset.Y) > 1)
            {
                Reader.Offset = new Vector(0, target);
            }
        }
        UpdatePosition();
    }

    private void ReaderScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (changingLayout || !Reader.IsVisible)
        {
            return;
        }
        if (mode == DocumentMode.Split && e.OffsetDelta.Y != 0 && Reader.ScrollBarMaximum.Y > 0)
        {
            double target = EditorRange * ScrollFraction();
            if (Math.Abs(target - Editor.VerticalOffset) > 1)
            {
                ScrollEditor(target);
            }
        }
        UpdatePosition();
    }

    private void UpdatePosition()
    {
        double progress = ScrollFraction();
        ProgressLabel.IsVisible = mode == DocumentMode.Read;
        ProgressLabel.Text = Reader.ScrollBarMaximum.Y > 0 ? $"{progress:P0} read" : "100% read";
        if (sections.Count == 0)
        {
            return;
        }

        int index = 0;
        for (int i = 1; i < sections.Count; i++)
        {
            if (mode == DocumentMode.Source ? sections[i].Line > Editor.TextArea.Caret.Line
                : sections[i].Heading.TranslatePoint(default, Reader) is not { Y: <= 44 })
            {
                break;
            }
            index = i;
        }
        if (progress >= 1 && Reader.IsVisible)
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

    private void SetZoom(int percent)
    {
        double progress = ScrollFraction();
        zoom = Math.Clamp(percent, MIN_ZOOM, MAX_ZOOM);
        Page.LayoutTransform = new ScaleTransform(zoom / 100d, zoom / 100d);
        Editor.FontSize = 15 * zoom / 100d;
        UpdateLayout();
        Reader.Offset = new Vector(0, progress * Reader.ScrollBarMaximum.Y);
        ScrollEditor(progress * EditorRange);
        ZoomLabel.Content = $"{zoom}%";
        ZoomInButton.IsEnabled = zoom < MAX_ZOOM;
        ZoomOutButton.IsEnabled = zoom > MIN_ZOOM;
    }

    private void ZoomIn(object? sender, RoutedEventArgs e) => SetZoom(zoom + ZOOM_STEP);
    private void ZoomOut(object? sender, RoutedEventArgs e) => SetZoom(zoom - ZOOM_STEP);
    private void ResetZoom(object? sender, RoutedEventArgs e) => SetZoom(100);
    private void DismissError(object? sender, RoutedEventArgs e) => ErrorPanel.IsVisible = false;

    private void ShowError(string message)
    {
        ErrorMessage.Text = message;
        ErrorPanel.IsVisible = true;
    }
}
