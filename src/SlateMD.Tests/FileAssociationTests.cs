using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Win32;
using Xunit;

namespace SlateMD.Tests;

public sealed class FileAssociationTests
{
    [Fact]
    public void WindowsRegistrationOnlyAddsAnAlternative()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // Use an isolated key, never the real file associations or user choices.
        string path = $@"Software\SlateMD-test-{Guid.NewGuid():N}";
        const string EXE = @"C:\User Data\Programs\SlateMD\SlateMD.exe";
        const string OLD_EXE = @"C:\Old\SlateMD.exe";
        const string CHOICE = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.md\UserChoice";
        const string TYPES = @"Software\Classes";
        const string APP = @"Software\SlateMD\Capabilities";
        const string PROG_ID = "SlateMD.Markdown";

        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(path);
            using RegistryKey choice = user.CreateSubKey(CHOICE);
            using RegistryKey extension = user.CreateSubKey(TYPES + @"\.md");
            using RegistryKey options = extension.CreateSubKey("OpenWithProgids");
            choice.SetValue("ProgId", "Other.Editor");
            extension.SetValue("", "Other.Editor");
            options.SetValue("Other.Editor", "");
            WindowsFileTypes.Register(user, OLD_EXE);
            Assert.Equal("Other.Editor", choice.GetValue("ProgId"));
            Assert.Equal("Other.Editor", extension.GetValue(""));

            WindowsFileTypes.Register(user, EXE);
            WindowsFileTypes.Unregister(user, OLD_EXE);
            using (RegistryKey? command = user.OpenSubKey(TYPES + @"\" + PROG_ID + @"\shell\open\command"))
            {
                Assert.Equal($"\"{EXE}\" \"%1\"", command?.GetValue(""));
            }
            using (RegistryKey? apps = user.OpenSubKey(@"Software\RegisteredApplications"))
            {
                Assert.Equal(APP, apps?.GetValue("SlateMD"));
            }
            using (RegistryKey? types = user.OpenSubKey(APP + @"\FileAssociations"))
            {
                foreach (string suffix in MarkdownFile.Extensions)
                {
                    using RegistryKey? offered = user.OpenSubKey($@"{TYPES}\{suffix}\OpenWithProgids");
                    Assert.Contains(PROG_ID, offered!.GetValueNames());
                    Assert.Equal(PROG_ID, types?.GetValue(suffix));
                }
            }

            choice.SetValue("ProgId", PROG_ID);
            WindowsFileTypes.Register(user, EXE);
            Assert.Equal(PROG_ID, choice.GetValue("ProgId"));
            choice.SetValue("ProgId", "Other.Editor");
            WindowsFileTypes.Unregister(user, EXE);
            WindowsFileTypes.Unregister(user, EXE);
            Assert.Equal("Other.Editor", choice.GetValue("ProgId"));
            Assert.Equal("Other.Editor", extension.GetValue(""));
            Assert.Contains("Other.Editor", options.GetValueNames());
            Assert.DoesNotContain(PROG_ID, options.GetValueNames());
            Assert.Null(user.OpenSubKey(APP));
            Assert.Null(user.OpenSubKey(TYPES + @"\" + PROG_ID));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void MacBundleIsAnAlternateMarkdownEditor()
    {
        static XElement Get(XElement dictionary, string name) =>
            dictionary.Elements("key").Single(key => key.Value == name).ElementsAfterSelf().First();

        XElement root = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Info.plist")).Root!.Element("dict")!;
        XElement doc = Get(root, "CFBundleDocumentTypes").Elements("dict").Single();
        Assert.Equal("com.github.tatmanblue.slatemd", Get(root, "CFBundleIdentifier").Value);
        Assert.Equal("Editor", Get(doc, "CFBundleTypeRole").Value);
        Assert.Equal("Alternate", Get(doc, "LSHandlerRank").Value);
        XElement declaration = Get(root, "UTImportedTypeDeclarations").Elements("dict").Single();
        Assert.Equal("net.daringfireball.markdown", Get(declaration, "UTTypeIdentifier").Value);
        Assert.Equal(Get(declaration, "UTTypeIdentifier").Value, Get(doc, "LSItemContentTypes").Elements().Single().Value);
        XElement tags = Get(declaration, "UTTypeTagSpecification");
        Assert.Equal(MarkdownFile.Extensions, Get(tags, "public.filename-extension").Elements().Select(item => "." + item.Value));
    }

    [AvaloniaFact]
    public async Task ShellActivationReusesWelcomeAndProtectsExistingWork()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("SlateMD-");
        string firstPath = Path.Combine(folder.FullName, "Résumé 1.md");
        string otherPath = Path.Combine(folder.FullName, "Other notes.mdown");
        CancellationToken token = TestContext.Current.CancellationToken;
        MainWindow first = new();
        List<Window> windows = [first];
        try
        {
            await File.WriteAllTextAsync(firstPath, "# First", token);
            await File.WriteAllTextAsync(otherPath, "# Other", token);
            first.Show();
            Assert.Same(first, await MainWindow.OpenFromShellAsync(windows, firstPath, null));
            Assert.Equal("# First", first.Editor.Text);
            first.SetMode(DocumentMode.Source);
            first.Editor.Document.Insert(0, "draft ");
            first.ApplyTheme(ColorTheme.SlateDark);

            MainWindow other = await MainWindow.OpenFromShellAsync(windows, otherPath, null);
            Assert.NotSame(first, other);
            windows.Add(other);
            Assert.Equal("# Other", other.Editor.Text);
            Assert.NotSame(first.Editor.SyntaxHighlighting, other.Editor.SyntaxHighlighting);
            Assert.Same(first, await MainWindow.OpenFromShellAsync(windows, firstPath, null));
            Assert.True(first.DirtyDot.IsVisible);
            Assert.Equal("draft # First", first.Editor.Text);
            Assert.Equal("# First", await File.ReadAllTextAsync(firstPath, token));
            first.Editor.Undo();
        }
        finally
        {
            foreach (Window window in windows)
            {
                window.Close();
            }
            folder.Delete(true);
        }
    }
}
