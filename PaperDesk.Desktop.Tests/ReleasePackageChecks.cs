using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PaperDesk.Desktop.Services;

static class ReleasePackageChecks
{
    // Both paths exercise the shipping release client and the embedded public
    // key. Only the HTTP transport differs. No executable is started here.
    internal static async Task<int> Run(string output, string? local = null)
    {
        var folder = Path.GetFullPath(output);
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new InvalidOperationException("Use an empty package test folder.");
        Directory.CreateDirectory(folder);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var token = timeout.Token;
        using var fixture = local == null ? null : new HttpClient(new PackageTransport(Path.GetFullPath(local)));
        var client = fixture == null ? ReleaseUpdates.Shared : new ReleaseUpdates(fixture);
        var version = ReleaseUpdates.CurrentVersion;
        Console.WriteLine(fixture == null ? "Using public GitHub Releases" : "Using local release assets");
        if (await client.FindAsync(version, true, token) != null)
            throw new InvalidOperationException("The selected release should be current.");
        foreach (var installed in new[] { true, false })
        {
            var update = await client.FindAsync(installed ? "0.9.9" : "0.11.0-preview.1", installed, token);
            if (update == null || update.Version != version || update.Installed != installed || string.IsNullOrWhiteSpace(update.Notes))
                throw new InvalidOperationException("Expected a complete signed release for " + version);
            var progress = new ProgressCheck();
            var file = await client.DownloadAsync(update, folder, progress, token);
            await using var locked = await ReleaseUpdates.OpenVerified(update, file, token);
            if (progress.Value != 100) throw new InvalidOperationException("The download never reached 100%.");
            Console.WriteLine($"PASS {update.Tag} {update.AssetName} {update.Size} bytes {update.Sha256}");
            if (installed)
            {
                ReleaseUpdates.RequireVersion(file, version);
                continue;
            }

            var previous = Directory.CreateDirectory(Path.Combine(folder, "Previous version")).FullName;
            var profile = Directory.CreateDirectory(Path.Combine(previous, "data")).FullName;
            File.WriteAllText(Path.Combine(profile, "sentinel"), "intact");
            var application = Path.GetDirectoryName(PortableInstall.Extract(locked, previous, profile, version, token))!;
            if (ProfileStorage.IsInstalled(application) || !PortableUpdate.IsPortable(application) ||
                ProfileStorage.Resolve([], application, folder).Root != profile ||
                File.ReadAllText(Path.Combine(profile, "sentinel")) != "intact")
                throw new InvalidOperationException("The portable update did not preserve the profile.");
            Console.WriteLine("PASS extracted full ZIP, checked executable version, inventory and reusable profile");
        }
        return 0;
    }

    private sealed class ProgressCheck : IProgress<int>
    {
        public int Value { get; private set; }
        public void Report(int value)
        {
            if (value < Value || value > 100) throw new InvalidOperationException("Invalid download progress.");
            Value = value;
        }
    }

    private sealed class PackageTransport : HttpMessageHandler
    {
        private readonly Dictionary<string, string> downloads = [];
        private readonly string release;

        internal PackageTransport(string local)
        {
            var tag = "v" + ReleaseUpdates.CurrentVersion;
            var assets = new List<object>();
            foreach (var name in new[] { UpdateManifest.Setup, UpdateManifest.Portable, UpdateManifest.Name, UpdateManifest.Signature })
            {
                var path = Path.Combine(local, name);
                using var input = File.OpenRead(path);
                var url = $"https://github.com/Zkvr/PaperDesk/releases/download/{tag}/{name}";
                downloads.Add(url, path);
                assets.Add(new
                {
                    name, size = input.Length, state = "uploaded", browser_download_url = url,
                    digest = "sha256:" + Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant()
                });
            }
            release = JsonSerializer.Serialize(new { tag_name = tag, draft = false, prerelease = false, assets });
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!.AbsoluteUri;
            HttpContent content = url switch
            {
                "https://api.github.com/repos/Zkvr/PaperDesk/releases/latest" => Json(release),
                "https://api.github.com/repos/Zkvr/PaperDesk/releases?per_page=20" => Json("[" + release + "]"),
                _ => new StreamContent(File.OpenRead(downloads[url]))
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
        private static StringContent Json(string data) => new(data, Encoding.UTF8, "application/json");
    }
}
