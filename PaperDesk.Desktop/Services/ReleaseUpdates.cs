using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PaperDesk.Desktop.Services;

internal sealed record ReleaseUpdate(string Tag, bool Installed, long Size, string Sha256)
{
    internal string Notes { get; init; } = "";
    internal string AssetName => Installed ? UpdateManifest.Setup : UpdateManifest.Portable;
    internal Uri DownloadUri => new($"https://github.com/Zkvr/PaperDesk/releases/download/{Tag}/{AssetName}");
    internal string Version => Tag[1..];
}

internal sealed class ReleaseUpdates(HttpClient http, string? verificationKey = null) : IReleaseFeed
{
    private const string Releases = "https://api.github.com/repos/Zkvr/PaperDesk/releases";
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        { MaxDepth = 16, AllowDuplicateProperties = false };
    private static readonly Regex VersionPattern = new(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(preview|beta|rc)(?:\.(0|[1-9][0-9]*))?)?$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    internal static readonly ReleaseUpdates Shared = new(new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan });
    internal static string CurrentVersion => typeof(ReleaseUpdates).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
        .InformationalVersion.Split('+', 2)[0];

    public async Task<ReleaseUpdate?> FindAsync(string currentVersion, bool installed, CancellationToken token)
    {
        if (!TryVersion(currentVersion, out var current)) throw new InvalidDataException("Unknown PaperDesk version.");
        var stable = current.Stage == 3;
        using var request = Request(new Uri(Releases + (stable ? "/latest" : "?per_page=20")));
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound && stable) return null;
        response.EnsureSuccessStatusCode();
        var data = await ReadLimited(response, 2 * 1024 * 1024, token).ConfigureAwait(false);
        var releases = stable
            ? new[] { JsonSerializer.Deserialize<GitHubRelease>(data, Options) ?? throw UpdateManifest.Invalid() }
            : JsonSerializer.Deserialize<GitHubRelease[]>(data, Options) ?? throw UpdateManifest.Invalid();

        GitHubRelease? best = null;
        foreach (var release in releases)
        {
            if (release is not { Draft: false, Tag: { } tag } || !tag.StartsWith('v') ||
                !TryVersion(tag[1..], out var candidate) || candidate.CompareTo(current) <= 0 ||
                release.Prerelease != (candidate.Stage != 3) || (stable && release.Prerelease)) continue;
            best = release;
            current = candidate;
        }
        if (best == null) return null;
        var update = new ReleaseUpdate(best.Tag, installed, 0, "");
        var asset = RequireAsset(best, update.AssetName, UpdateManifest.MaxPackageBytes);
        var manifest = RequireAsset(best, UpdateManifest.Name, UpdateManifest.MaximumSize);
        var proof = RequireAsset(best, UpdateManifest.Signature, UpdateManifest.SignatureSize);
        var document = await ReadSidecar(manifest, token).ConfigureAwait(false);
        var signature = await ReadSidecar(proof, token).ConfigureAwait(false);
        var verified = UpdateManifest.Verify(document, signature, best.Tag, verificationKey ?? UpdateManifest.PublicKey);
        var selected = verified.Assets.Single(a => a.Name == asset.Name);
        if (selected.Size != asset.Size || !selected.Sha256.Equals(asset.Digest![7..], StringComparison.OrdinalIgnoreCase))
            throw UpdateManifest.Invalid();
        return update with { Size = selected.Size, Sha256 = selected.Sha256, Notes = verified.Notes };
    }

    internal static bool IsVersion(string version) => TryVersion(version, out _);

    private static GitHubAsset RequireAsset(GitHubRelease release, string name, long limit)
    {
        var items = release.Assets?.Where(item => item?.Name == name).ToArray();
        if (items is not [{ State: "uploaded", Size: > 0 } item] || item.Size > limit ||
            item.DownloadUrl != $"https://github.com/Zkvr/PaperDesk/releases/download/{release.Tag}/{name}" ||
            item.Digest == null || !item.Digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !UpdateManifest.IsDigest(item.Digest[7..])) throw UpdateManifest.Invalid();
        return item;
    }

    private async Task<byte[]> ReadSidecar(GitHubAsset metadata, CancellationToken token)
    {
        using var response = await OpenDownloadAsync(new Uri(metadata.DownloadUrl), token).ConfigureAwait(false);
        var data = await ReadLimited(response, (int)metadata.Size, token).ConfigureAwait(false);
        if (data.Length != metadata.Size || !metadata.Digest![7..].Equals(Convert.ToHexString(SHA256.HashData(data)), StringComparison.OrdinalIgnoreCase))
            throw UpdateManifest.Invalid();
        return data;
    }

    private static async Task<byte[]> ReadLimited(HttpResponseMessage response, int maximum, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength > maximum) throw UpdateManifest.Invalid();
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var bytes = new MemoryStream();
        var buffer = new byte[Math.Min(maximum, 16 * 1024)];
        int read;
        while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            if (bytes.Length + read > maximum) throw UpdateManifest.Invalid();
            bytes.Write(buffer, 0, read);
        }
        return bytes.ToArray();
    }

    public async Task<string> DownloadAsync(ReleaseUpdate update, string folder, IProgress<int>? progress, CancellationToken token)
    {
        if (!update.Tag.StartsWith('v') || !TryVersion(update.Version, out _) ||
            update.Size is <= 0 or > UpdateManifest.MaxPackageBytes || !UpdateManifest.IsDigest(update.Sha256))
            throw UpdateManifest.Invalid();
        var path = Path.Combine(folder, update.AssetName);
        var partial = path + ".part";
        using var response = await OpenDownloadAsync(update.DownloadUri, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != update.Size)
            throw new InvalidDataException("The release download length changed.");
        var ownsPartial = false;
        try
        {
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous))
            {
                ownsPartial = true;
                await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[64 * 1024];
                long total = 0;
                var percent = -1;
                int count;
                while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    total += count;
                    if (total > update.Size) throw new InvalidDataException("The download exceeded its expected size.");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    var next = (int)(total * 100 / update.Size);
                    if (next != percent) progress?.Report(percent = next);
                }
                if (total != update.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw UpdateManifest.Invalid();
                await output.FlushAsync(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            if (update.Installed) RequireVersion(partial, update.Version);
            File.Move(partial, path);
            ownsPartial = false;
            return path;
        }
        finally
        {
            if (ownsPartial) File.Delete(partial);
        }
    }

    // Re-check the file under a read lock. Keep this stream open through handoff
    // to Setup or while extracting, including any intervening editor flush.
    internal static async Task<FileStream> OpenVerified(ReleaseUpdate release, string package, CancellationToken token)
    {
        var stream = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            if (stream.Length != release.Size ||
                !Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw UpdateManifest.Invalid();
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<HttpResponseMessage> OpenDownloadAsync(Uri uri, CancellationToken token)
    {
        for (var hop = 0; hop < 5; hop++)
        {
            using var request = Request(uri);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is < 300 or >= 400)
                {
                    response.EnsureSuccessStatusCode();
                    throw UpdateManifest.Invalid();
                }
                if (response.Headers.Location is not { } location || !Uri.TryCreate(uri, location, out var next) ||
                    next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo.Length != 0 ||
                    next.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException("The release download redirected away from GitHub.");
                uri = next;
            }
        }
        throw new InvalidDataException("Too many release download redirects.");
    }

    internal static void RequireVersion(string exe, string version)
    {
        if (FileVersionInfo.GetVersionInfo(exe).ProductVersion?.Trim() != version)
            throw new InvalidDataException("The executable version does not match the release tag.");
    }

    private static HttpRequestMessage Request(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("PaperDesk");
        return request;
    }

    private static bool TryVersion(string value, out (Version Number, int Stage, int Sequence) version)
    {
        version = default;
        if (value.Length > 80) return false;
        var match = VersionPattern.Match(value);
        if (!match.Success || match.Length != value.Length || !Version.TryParse(value.Split('-', 2)[0], out var number)) return false;
        var sequence = -1;
        if (match.Groups[5].Success && !int.TryParse(match.Groups[5].Value, out sequence)) return false;
        var stage = match.Groups[4].Value switch { "preview" => 0, "beta" => 1, "rc" => 2, _ => 3 };
        version = (number, stage, sequence);
        return true;
    }

    private sealed record GitHubRelease([property: JsonPropertyName("tag_name")] string Tag,
        bool Draft, bool Prerelease, GitHubAsset[] Assets);
    private sealed record GitHubAsset(string Name, string State, long Size, string? Digest,
        [property: JsonPropertyName("browser_download_url")] string DownloadUrl);
}
