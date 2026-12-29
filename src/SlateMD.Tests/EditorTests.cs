using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Xunit;

namespace SlateMD.Tests;

public sealed class EditorTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("SlateMD-");
    private string FilePath => Path.Combine(folder.FullName, "Project notes.md");

    public void Dispose() => folder.Delete(true);

    [AvaloniaFact]
    public async Task EditorKeepsSelectionSourceAndUndoAcrossModes()
    {
        MainWindow window = new();
        window.Show();
        try
        {
            await window.InitialLoad;
            window.SetMode(DocumentMode.Source);
            Assert.True(window.Editor.IsReadOnly);
            await window.NewAsync();
            Assert.False(window.Editor.IsReadOnly);
            Assert.NotNull(window.Editor.SyntaxHighlighting);
            Assert.True(window.Editor.IsVisible);
            Assert.True(window.Editor.TextArea.IsFocused);
            window.KeyTextInput("Note");
            window.Editor.Select(0, 4);
            window.ApplyFormat("**");
            Assert.Equal("**Note**", window.Editor.Text);
            Assert.True(window.DirtyDot.IsVisible);
            window.SetMode(DocumentMode.Read);
            Assert.False(window.Editor.IsVisible);
            Assert.Contains(window.Page.GetVisualDescendants().OfType<SelectableTextBlock>(),
                block => block.Inlines?.Text == "Note");
            window.SetMode(DocumentMode.Split);
            Assert.Equal("Note", window.Editor.SelectedText);
            window.Editor.Undo();
            Assert.Equal("Note", window.Editor.Text);
            window.Editor.Redo();
            Assert.Equal("**Note**", window.Editor.Text);
            Task reset = window.NewAsync();
            Assert.Single(window.OwnedWindows).Close(FileDecision.Cancel);
            await reset;
            Assert.Equal("**Note**", window.Editor.Text);
            reset = window.NewAsync();
            Assert.Single(window.OwnedWindows).Close(FileDecision.Secondary);
            await reset;
            Assert.Empty(window.Editor.Text);
            Assert.False(window.DirtyDot.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SplitRendersLiveEditsAndOutlineNavigatesToSource()
    {
        string original = await File.ReadAllTextAsync(MarkdownFile.WelcomePath, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(FilePath, original, TestContext.Current.CancellationToken);
        MainWindow window = new(FilePath);
        window.Show();
        try
        {
            await window.InitialLoad;
            window.SetMode(DocumentMode.Split);
            window.Editor.Document.Insert(0, "# Project notes\n\n");
            await WaitUntilAsync(() => window.Outline.Children.Count == 9);
            window.UpdateLayout();
            Assert.Equal(original, await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken));
            Assert.True(window.Editor.Bounds.Width > 200);
            Assert.True(window.Reader.Bounds.Width > 200);
            Button section = Assert.IsType<Button>(window.Outline.Children[2]);
            Point point = section.TranslatePoint(new Point(24, 16), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            window.UpdateLayout();
            Assert.Equal(window.Editor.Text.IndexOf("## Reading", StringComparison.Ordinal), window.Editor.CaretOffset);
            await window.SaveAsync(false);
            Assert.False(window.DirtyDot.IsVisible);
            Assert.Equal(window.Editor.Text, await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken));
            window.Width = 650;
            window.UpdateLayout();
            using WriteableBitmap? narrow = window.CaptureRenderedFrame();
            Assert.False(window.Sidebar.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task KeyboardSwitchesAndScrollingWorkInLongFiles()
    {
        string source = string.Concat(Enumerable.Range(1, 100).Select(number =>
            $"## Section {number}\n\nParagraph with **bold text** and a [link](#section-1).\n\n"));
        await File.WriteAllTextAsync(FilePath, source, TestContext.Current.CancellationToken);
        MainWindow window = new(FilePath);
        window.Show();
        try
        {
            await window.InitialLoad;
            RawInputModifiers command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
            window.SplitButton.Focus();
            window.KeyPressQwerty(PhysicalKey.Digit3, command);
            window.UpdateLayout();
            using WriteableBitmap? split = window.CaptureRenderedFrame();
            Assert.True(window.Editor.IsVisible && window.Reader.IsVisible);
            window.Reader.ScrollToEnd();
            window.UpdateLayout();
            using WriteableBitmap? bottom = window.CaptureRenderedFrame();
            Assert.True(window.Editor.VerticalOffset > 0);
            window.Editor.ScrollToVerticalOffset(0);
            window.UpdateLayout();
            Assert.Equal(0, window.Reader.Offset.Y);
            window.KeyPressQwerty(PhysicalKey.Digit2, command);
            Assert.False(window.Reader.IsVisible);
            window.KeyPressQwerty(PhysicalKey.Digit1, command);
            Assert.False(window.Editor.IsVisible);
            Assert.Equal(source, window.Editor.Text);
            Assert.False(window.DirtyDot.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ThemeSwitchKeepsUnsavedSourceSelectionAndPreview()
    {
        string original = await File.ReadAllTextAsync(MarkdownFile.WelcomePath, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(FilePath, original, TestContext.Current.CancellationToken);
        MainWindow window = new(FilePath);
        window.Show();
        try
        {
            await window.InitialLoad;
            Assert.True(window.LightTheme.IsChecked);
            window.SetMode(DocumentMode.Split);
            window.Editor.Document.Insert(window.Editor.Text.Length, "\n");
            window.Editor.Select(2, 7);
            SelectableTextBlock heading = window.Page.GetVisualDescendants().OfType<SelectableTextBlock>().First();
            Color initial = Assert.IsAssignableFrom<ISolidColorBrush>(heading.Foreground).Color;
            Point point = window.ThemeButton.TranslatePoint(new Point(15, 15), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Assert.True(window.ThemeButton.Flyout!.IsOpen);
            window.DarkTheme.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            window.ThemeButton.Flyout.Hide();
            Assert.True(window.DarkTheme.IsChecked);
            Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
            Assert.NotEqual(initial, Assert.IsAssignableFrom<ISolidColorBrush>(heading.Foreground).Color);
            window.IndigoTheme.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
            Assert.True(window.IndigoTheme.IsChecked);
            Assert.Equal("Welcome", window.Editor.SelectedText);
            Assert.True(window.DirtyDot.IsVisible);
            window.Editor.Undo();
            Assert.Equal(original, window.Editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ExplicitReadOnlyAndLayoutPreferencesSurviveStartup()
    {
        string settings = Path.Combine(folder.FullName, "settings.json");
        await File.WriteAllTextAsync(FilePath, "Hello", TestContext.Current.CancellationToken);
        MainWindow first = new(FilePath, settings);
        first.Show();
        await first.InitialLoad;
        first.SetMode(DocumentMode.Split);
        first.ApplyTheme(ColorTheme.SlateDark);
        first.Editor.WordWrap = false;
        first.Close();

        MainWindow next = new(FilePath, settings, readOnly: true);
        next.Show();
        try
        {
            await next.InitialLoad;
            Assert.True(next.Reader.IsVisible && next.Editor.IsVisible);
            Assert.True(next.DarkTheme.IsChecked);
            Assert.False(next.Editor.WordWrap);
            Assert.True(next.Editor.IsReadOnly);
            next.ApplyFormat("**");
            Assert.Equal("Hello", next.Editor.Text);
            Assert.False(next.DirtyDot.IsVisible);
        }
        finally
        {
            next.Close();
        }
    }

    [AvaloniaFact]
    public async Task ListContinuationAndReplaceUseTheEditorsBuffer()
    {
        await File.WriteAllTextAsync(FilePath, "# Tasks\r\n- [x] Review", TestContext.Current.CancellationToken);
        MainWindow window = new(FilePath);
        window.Show();
        try
        {
            await window.InitialLoad;
            window.SetMode(DocumentMode.Source);
            window.Editor.CaretOffset = window.Editor.Text.Length;
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.EndsWith("Review\r\n- [ ] ", window.Editor.Text);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.EndsWith("Review\r\n", window.Editor.Text);
            await window.SaveAsync(false);
            window.Editor.Select(2, 5);
            window.KeyPressQwerty(PhysicalKey.F,
                (OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control) | RawInputModifiers.Alt);
            Assert.True(window.Editor.SearchPanel.IsReplaceMode);
            Assert.Equal("Tasks", window.Editor.SearchPanel.SearchPattern);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ConflictingSaveCanBeCancelledOrExplicitlyOverwritten()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(FilePath, "first", token);
        MainWindow window = new(FilePath);
        window.Show();
        try
        {
            await window.InitialLoad;
            window.SetMode(DocumentMode.Source);
            window.Editor.Document.Insert(0, "my ");
            await File.WriteAllTextAsync(FilePath, "other", token);
            Task save = window.SaveAsync(false);
            await WaitUntilAsync(() => window.OwnedWindows.Count > 0);
            Assert.Single(window.OwnedWindows).Close(FileDecision.Cancel);
            await save;
            Assert.True(window.DirtyDot.IsVisible);
            Assert.Equal("other", await File.ReadAllTextAsync(FilePath, token));
            Assert.Equal("my first", window.Editor.Text);
            save = window.SaveAsync(false);
            await WaitUntilAsync(() => window.OwnedWindows.Count > 0);
            Assert.Single(window.OwnedWindows).Close(FileDecision.Secondary);
            await save;
            Assert.Equal("my first", await File.ReadAllTextAsync(FilePath, token));
            window.Editor.Undo();
            Assert.True(window.DirtyDot.IsVisible);
            window.Close();
            Assert.Single(window.OwnedWindows).Close(FileDecision.Cancel);
            await WaitUntilAsync(() => !window.Editor.IsReadOnly);
            Assert.True(window.IsVisible);
            window.Editor.Redo();
            Assert.False(window.DirtyDot.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SaveAsPreservesUnicodeLineEndingsAndOriginalBytes()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        foreach (Encoding encoding in new Encoding[] { new UTF8Encoding(false), Encoding.UTF8, Encoding.Unicode,
            Encoding.BigEndianUnicode, Encoding.UTF32 })
        {
            const string ORIGINAL = "# Résumé\r\n\r\n世界\nend";
            await File.WriteAllTextAsync(FilePath, ORIGINAL, encoding, token);
            DocumentSession session = new(await MarkdownFile.OpenAsync(FilePath, token));
            string copy = Path.Combine(folder.FullName, "Copy.md");
            Assert.Equal("CRLF", session.NewLineName);
            session.Buffer.Insert(0, "Hello ");
            await session.SaveAsync(copy);
            Assert.Equal(copy, session.Path);
            Assert.False(session.IsDirty);
            Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes("Hello " + ORIGINAL)),
                await File.ReadAllBytesAsync(copy, token));
            Assert.Equal(ORIGINAL, await File.ReadAllTextAsync(FilePath, token));
        }
    }

    [AvaloniaFact]
    public async Task ReadOnlyAndFailedWritesKeepTheBufferAndOriginal()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(FilePath, "original", token);
        DocumentSession session = new(await MarkdownFile.OpenAsync(FilePath, token));
        session.Buffer.Insert(0, "my ");
        File.SetAttributes(FilePath, FileAttributes.ReadOnly);
        try
        {
            Assert.True((await MarkdownFile.OpenAsync(FilePath, token)).IsReadOnly);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.SaveAsync(FilePath));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.SaveAsync(MarkdownFile.WelcomePath));
            await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
                session.SaveAsync(Path.Combine(folder.FullName, "missing", "copy.md")));
            Assert.True(session.IsDirty);
            Assert.Equal("my original", session.Buffer.Text);
            Assert.Equal("original", await File.ReadAllTextAsync(FilePath, token));
            Assert.Single(folder.GetFiles());
        }
        finally
        {
            File.SetAttributes(FilePath, FileAttributes.Normal);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> ready)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        while (!ready())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
