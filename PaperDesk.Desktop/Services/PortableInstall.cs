using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PaperDesk.Desktop.Services;

internal static class PortableInstall
{
    private const string ProfileHint = "PaperDesk.profile.txt";
    private const string PortableMarker = "PaperDesk.portable.txt";

    internal static string NextDirectory(string application, string version)
    {
        var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(Path.GetFullPath(application)))
            ?? throw new IOException("A portable update needs a sibling directory.");
        if (!ReleaseUpdates.IsVersion(version)) throw UpdateManifest.Invalid();
        return Path.Combine(parent.FullName, "PaperDesk-" + version);
    }

    // Only migrate an exact registration that belongs to the previous copy
    // and this same profile. Never enable startup or take over another install.
    internal static string? MigratedCommand(string application, string profile, string priorName, string? command)
    {
        if (command == null || !SafeName(priorName) || !IsPortableFolder(application)) return null;
        var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(Path.GetFullPath(application)));
        if (parent == null) return null;
        var old = Path.Combine(parent.FullName, priorName);
        if (!IsPortableFolder(old)) return null;
        var previous = StartupCommand(Path.Combine(old, "PaperDesk.exe"), profile);
        return command.Equals(previous, StringComparison.OrdinalIgnoreCase)
            ? StartupCommand(Path.Combine(application, "PaperDesk.exe"), profile) : null;

        static bool IsPortableFolder(string directory) => PortableUpdate.IsPortable(directory) &&
            !ProfileStorage.IsInstalled(directory) && !File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint);
    }

    internal static string StartupCommand(string executable, string profile) =>
        $"\"{executable}\" --startup --data \"{profile}\"";

    // Only the name of a sibling containing the original data directory is allowed.
    // A package can never provide an absolute profile location or a network path.
    internal static string? LinkedData(string application)
    {
        var marker = Path.Combine(application, ProfileHint);
        if (!File.Exists(marker) || !PortableUpdate.IsPortable(application)) return null;
        if (new FileInfo(marker).Length > 1024) throw UpdateManifest.Invalid();
        var name = File.ReadAllText(marker);
        if (!SafeName(name)) throw UpdateManifest.Invalid();
        var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(Path.GetFullPath(application)));
        var root = parent == null ? null : Path.Combine(parent.FullName, name, "data");
        if (root == null || !Directory.Exists(root) || File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint) ||
            File.GetAttributes(Path.GetDirectoryName(root)!).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(L.T("Папка данных предыдущей версии недоступна. Верните её на место или укажите --data."));
        return root;
    }

    internal static string Extract(Stream verifiedZip, string application, string profile, string version, CancellationToken token)
    {
        var target = NextDirectory(application, version);
        var parent = Directory.GetParent(target)!.FullName;
        if (Directory.Exists(target) || File.Exists(target)) throw new UpdateFolderExistsException();
        var staging = Path.Combine(parent, ".paperdesk-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(staging) || File.Exists(staging)) throw new IOException("Unexpected staging directory.");
        Directory.CreateDirectory(staging);
        try
        {
            using var zip = new ZipArchive(verifiedZip, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count is 0 or > 4096) throw UpdateManifest.Invalid();
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buffer = new byte[128 * 1024];
            var remaining = 1536L * 1024 * 1024;
            foreach (var entry in zip.Entries)
            {
                token.ThrowIfCancellationRequested();
                var parts = entry.FullName.Split('/');
                if (entry.Length > remaining || parts.Any(part => !SafeName(part)) ||
                    parts[0].Equals("data", StringComparison.OrdinalIgnoreCase) ||
                    parts[0].Equals(ProfileHint, StringComparison.OrdinalIgnoreCase) ||
                    parts[0].Equals("PaperDesk.installed.txt", StringComparison.OrdinalIgnoreCase) ||
                    !files.Add(entry.FullName)) throw UpdateManifest.Invalid();
                remaining -= entry.Length;
                var file = Path.GetFullPath(Path.Combine(staging, entry.FullName));
                if (!file.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw UpdateManifest.Invalid();
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using var input = entry.Open();
                using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (count > entry.Length - output.Position) throw UpdateManifest.Invalid();
                    output.Write(buffer, 0, count);
                }
                if (output.Length != entry.Length) throw UpdateManifest.Invalid();
            }
            if (!files.Remove(PortableMarker) || !files.Contains("PaperDesk.exe") || !files.Contains("PaperDesk.dll"))
                throw UpdateManifest.Invalid();
            var list = new FileInfo(Path.Combine(staging, PortableMarker));
            if (list.Length > 1024 * 1024) throw UpdateManifest.Invalid();
            var declared = File.ReadAllLines(list.FullName);
            if (declared.Length != files.Count + 1 || declared[0] != version || !files.SetEquals(declared.Skip(1)))
                throw UpdateManifest.Invalid();
            ReleaseUpdates.RequireVersion(Path.Combine(staging, "PaperDesk.exe"), version);

            var data = new DirectoryInfo(profile);
            if (data.Name.Equals("data", StringComparison.OrdinalIgnoreCase) && data.Parent?.Parent is { } source &&
                string.Equals(source.FullName, parent, StringComparison.OrdinalIgnoreCase) && SafeName(data.Parent.Name))
                File.WriteAllText(Path.Combine(staging, ProfileHint), data.Parent.Name, new UTF8Encoding(false));

            token.ThrowIfCancellationRequested();
            Directory.Move(staging, target);
            return Path.Combine(target, "PaperDesk.exe");
        }
        catch
        {
            try
            {
                var stage = new DirectoryInfo(staging);
                if (stage.Exists && stage.Parent?.FullName == parent && !stage.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    stage.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    // An extraction target can be a valid .NET string and still resolve to a
    // device on Windows, even when followed by an extension.
    private static readonly Regex Device = new(
        @"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³]) *(?:\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static bool SafeName(string name) =>
        name is { Length: > 0 and <= 255 } && name.TrimEnd('.', ' ') == name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !Device.IsMatch(name);
}

internal sealed class UpdateFolderExistsException() : IOException("The portable destination already exists.");
