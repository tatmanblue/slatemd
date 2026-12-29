using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SlateMD;

[SupportedOSPlatform("windows")]
internal static class WindowsFileTypes
{
    private const string APP_NAME = "SlateMD";
    private const string PROG_ID = "SlateMD.Markdown";
    private const string DOCUMENT = @"Software\Classes\" + PROG_ID;
    private const string CAPABILITIES = @"Software\SlateMD\Capabilities";
    private const string REGISTERED_APPS = @"Software\RegisteredApplications";
    private const int SHCNE_ASSOCCHANGED = 0x08000000;

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);

    public static int Update(bool register)
    {
        string? executable = Environment.ProcessPath;
        if (!string.Equals(Path.GetFileName(executable), "SlateMD.exe", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }
        try
        {
            if (register)
            {
                Register(Registry.CurrentUser, executable!);
            }
            else
            {
                Unregister(Registry.CurrentUser, executable!);
            }
            SHChangeNotify(SHCNE_ASSOCCHANGED, 0, 0, 0);
            return 0;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static string Command(string executable) => $"\"{executable}\" \"%1\"";
    private static string Alternatives(string extension) => $@"Software\Classes\{extension}\OpenWithProgids";

    internal static void Register(RegistryKey user, string executable)
    {
        string icon = $"\"{executable}\",0";
        using RegistryKey document = user.CreateSubKey(DOCUMENT);
        document.SetValue("", "Markdown document");
        using (RegistryKey defaultIcon = document.CreateSubKey("DefaultIcon"))
        {
            defaultIcon.SetValue("", icon);
        }
        using (RegistryKey command = document.CreateSubKey(@"shell\open\command"))
        {
            command.SetValue("", Command(executable));
        }

        using RegistryKey capabilities = user.CreateSubKey(CAPABILITIES);
        capabilities.SetValue("ApplicationName", APP_NAME);
        capabilities.SetValue("ApplicationDescription", "Read and edit Markdown files with a live preview.");
        capabilities.SetValue("ApplicationIcon", icon);
        using RegistryKey types = capabilities.CreateSubKey("FileAssociations");
        foreach (string extension in MarkdownFile.Extensions)
        {
            // Advertise an alternative. The shell owns the user's default for this extension.
            using RegistryKey alternatives = user.CreateSubKey(Alternatives(extension));
            alternatives.SetValue(PROG_ID, Array.Empty<byte>(), RegistryValueKind.None);
            types.SetValue(extension, PROG_ID);
        }
        using RegistryKey apps = user.CreateSubKey(REGISTERED_APPS);
        apps.SetValue(APP_NAME, CAPABILITIES);
    }

    internal static void Unregister(RegistryKey user, string executable)
    {
        // An older copy must not remove a newer installation at another path.
        using (RegistryKey? command = user.OpenSubKey(DOCUMENT + @"\shell\open\command"))
        {
            if (!string.Equals(command?.GetValue("") as string, Command(executable), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        foreach (string extension in MarkdownFile.Extensions)
        {
            using RegistryKey? alternatives = user.OpenSubKey(Alternatives(extension), writable: true);
            alternatives?.DeleteValue(PROG_ID, throwOnMissingValue: false);
        }
        using RegistryKey? apps = user.OpenSubKey(REGISTERED_APPS, writable: true);
        if (apps?.GetValue(APP_NAME) as string == CAPABILITIES)
        {
            apps.DeleteValue(APP_NAME);
        }
        user.DeleteSubKeyTree(CAPABILITIES, throwOnMissingSubKey: false);
        user.DeleteSubKeyTree(DOCUMENT, throwOnMissingSubKey: false);
    }
}
