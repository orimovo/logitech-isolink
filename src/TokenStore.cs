using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Loupedeck.MXIsolinkPlugin;

/// Keep the pairing secret outside the plugin and its exported profile.
/// A temporary file has its final permissions before receiving any bytes.
internal sealed class TokenStore(string? tokenPath)
{
    private readonly string path = Path.GetFullPath(tokenPath ?? DefaultPath());

    private static string DefaultPath()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (!Path.IsPathFullyQualified(local)) throw new IOException("Missing per-user storage");
        return Path.Combine(local, "Orimovo", "MXIsolink", "connect.token");
    }

    public string? Read()
    {
        var file = new FileInfo(path);
        if (!file.Exists) return null;
        if (file.LinkTarget != null || file.Length > 4096) throw new InvalidDataException("Invalid pairing file");
        if (!OperatingSystem.IsWindows() && (file.UnixFileMode & ~Private) != 0)
            throw new UnauthorizedAccessException("Pairing file must be private");
        var bytes = File.ReadAllBytes(path);
        if (OperatingSystem.IsWindows()) bytes = Transform(bytes, protect: false);
        return Validate(Encoding.UTF8.GetString(bytes));
    }

    public void Save(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(Validate(token));
        var dir = Path.GetDirectoryName(path)!;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(dir);
            bytes = Transform(bytes, protect: true);
        }
        else Directory.CreateDirectory(dir, Private | UnixFileMode.UserExecute);
        var temp = Path.Combine(dir, Path.GetRandomFileName());
        try
        {
            using (var stream = CreatePrivateFile(temp)) stream.Write(bytes);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static string Validate(string token) =>
        token.Length is > 0 and <= 1024 && token.All(ch => ch is >= '!' and <= '~')
            ? token : throw new InvalidDataException("Invalid pairing token");

    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private static FileStream CreatePrivateFile(string temp)
    {
        if (!OperatingSystem.IsWindows())
            return new FileStream(temp, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = Private
            });

        using var user = WindowsIdentity.GetCurrent();
        var acl = new FileSecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.AddAccessRule(new FileSystemAccessRule(user.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        return new FileInfo(temp).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096,
            FileOptions.None, acl);
    }

    // Use per-user Windows DPAPI without requiring any third-party DLLs
    // inside the Logitech plugin host. CRYPTPROTECT_UI_FORBIDDEN = 1.
    [SupportedOSPlatform("windows")]
    private static byte[] Transform(byte[] bytes, bool protect)
    {
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Length = bytes.Length, Data = pin.AddrOfPinnedObject() };
            if (!(protect ? CryptProtectData(ref input, 0, 0, 0, 0, 1, out var result)
                          : CryptUnprotectData(ref input, 0, 0, 0, 0, 1, out result)))
                throw new IOException("Could not access the Windows pairing secret");
            try
            {
                var output = new byte[result.Length];
                Marshal.Copy(result.Data, output, 0, output.Length);
                return output;
            }
            finally { LocalFree(result.Data); }
        }
        finally { pin.Free(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        internal int Length;
        internal nint Data;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("crypt32.dll")]
    private static extern bool CryptProtectData(ref Blob input, nint description, nint entropy,
        nint reserved, nint prompt, int flags, out Blob output);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("crypt32.dll")]
    private static extern bool CryptUnprotectData(ref Blob input, nint description, nint entropy,
        nint reserved, nint prompt, int flags, out Blob output);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint data);
}
