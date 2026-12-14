using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PaperDesk.Desktop.Services;

static class UpdateChecks
{
    public static int Run(string folder)
    {
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        CheckRelease(folder).GetAwaiter().GetResult();
        CheckPortable(folder).GetAwaiter().GetResult();
        CheckExtraction(folder);
        return 0;
    }

    private static async Task CheckRelease(string folder)
    {
        var bytes = "Synthetic release asset"u8.ToArray();
        var token = CancellationToken.None;
        const string zip = UpdateManifest.Portable;
        const string setup = UpdateManifest.Setup;
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pin = signer.ExportSubjectPublicKeyInfoPem();
        var assets = new Dictionary<string, byte[]>();
        var mutation = "";
        using var http = new HttpClient(new FakeHttp(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/latest"))
                return mutation == "404" ? new HttpResponseMessage(HttpStatusCode.NotFound) : JsonResponse(Release("v1.0.0", prerelease: false));
            if (uri.Host == "api.github.com") return JsonResponse(new[]
            {
                Release("v1.0.1", draft: true, prerelease: false), Release("v0.8.1-beta.9"),
                Release("v0.8.1-beta.10"), Release("v0.7.0-rc"),
            });
            if (uri.Host == "github.com" && uri.AbsolutePath.EndsWith(".zip"))
                return Redirect("https://release-assets.githubusercontent.com/paperdesk-fixture");
            var payload = uri.Host == "github.com" ? assets[uri.AbsolutePath] : bytes;
            if (mutation == "truncated" && uri.Host != "github.com") payload = bytes[..^1];
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
        }));
        var releases = new ReleaseUpdates(http, pin);
        var portable = await releases.FindAsync("0.8.0-beta", installed: false, token);
        Require(portable is { Tag: "v0.8.1-beta.10", AssetName: zip, Notes: "Turn a page." }, "Preview ordering, signed notes and draft handling");
        var installed = await releases.FindAsync("0.8.0", installed: true, token);
        Require(installed is { Tag: "v1.0.0", AssetName: setup }, "Stable builds select a stable installer");
        Require(await releases.FindAsync("1.0.0", installed: false, token) == null, "A stable version must not update itself");
        Require(await releases.FindAsync("1.0.1", installed: false, token) == null, "Downgrades must be ignored");
        mutation = "404";
        Require(await releases.FindAsync("0.5.0", false, token) == null, "A repository can have no stable release yet.");
        foreach (var problem in new[] { "URL", "duplicate", "signature", "missing", "tag", "metadata", "notes", "digest", "package" })
        {
            mutation = problem;
            await RejectAsync(() => releases.FindAsync("0.8.0", false, token));
        }
        mutation = "";
        await RejectAsync(() => new ReleaseUpdates(http).FindAsync("0.8.0", false, token));
        Require(UpdateManifest.PublicKey.Contains("BEGIN PUBLIC KEY"), "The production pin must be embedded.");
        Console.WriteLine("PASS signed notes, P-256 publisher pin, version policy, missing assets, duplicates, URL, tag replay and tampered packages");
        var verified = await releases.DownloadAsync(portable!, folder, null, token);
        await using (var locked = await ReleaseUpdates.OpenVerified(portable!, verified, token))
        {
            Require(locked.Position == 0 && File.ReadAllBytes(verified).SequenceEqual(bytes), "Verified bytes must reach the final path");
            try
            {
                File.WriteAllText(verified, "replacement");
                throw new InvalidOperationException("The update must remain locked until handoff.");
            }
            catch (IOException) { }
        }
        File.WriteAllBytes(verified, new byte[bytes.Length]);
        await RejectAsync(() => ReleaseUpdates.OpenVerified(portable!, verified, token));
        var invalid = Directory.CreateDirectory(Path.Combine(folder, "invalid")).FullName;
        await RejectAsync(() => releases.DownloadAsync(portable! with { Size = bytes.Length + 1 }, invalid, null, token));
        await RejectAsync(() => releases.DownloadAsync(portable! with { Sha256 = new string('0', 64) }, invalid, null, token));
        mutation = "truncated";
        await RejectAsync(() => releases.DownloadAsync(portable!, invalid, null, token));
        mutation = "";
        using var cancelled = new CancellationTokenSource();
        try
        {
            await releases.DownloadAsync(portable!, invalid, new CancelOnProgress(cancelled), cancelled.Token);
            throw new InvalidOperationException("An interrupted download cannot be installed.");
        }
        catch (OperationCanceledException) { }
        Require(!Directory.EnumerateFiles(invalid).Any(), "An invalid or interrupted download must not leave a package");
        using var foreign = new HttpClient(new FakeHttp(request =>
        {
            Require(request.RequestUri!.Host == "github.com", "Foreign redirects must be refused before contacting the host");
            return Redirect("https://example.test/paperdesk-fixture");
        }));
        await RejectAsync(() => new ReleaseUpdates(foreign).DownloadAsync(portable!, invalid, null, token));
        Console.WriteLine("PASS stable selection, length, SHA-256, second verification, handoff lock, cancellation, cleanup and safe redirects");

        static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value));
        object Release(string tag, bool draft = false, bool prerelease = true)
        {
            var document = new UpdateManifest(1, mutation == "tag" ? "v9.0.0" : tag, "Turn a page.",
                [new(setup, bytes.Length, Hash(bytes)), new(zip, bytes.Length, mutation == "package" ? new string('0', 64) : Hash(bytes))]);
            var data = JsonSerializer.SerializeToUtf8Bytes(document);
            var sig = signer.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            if (mutation == "signature") sig[0] ^= 0x7f;
            if (mutation == "notes") data[20] ^= 0x1;
            var files = new List<(string Name, byte[] Content)> { (zip, bytes), (setup, bytes), (UpdateManifest.Name, data) };
            if (mutation != "missing") files.Add((UpdateManifest.Signature, sig));
            if (mutation == "duplicate") files.Add((zip, bytes));
            return new
            {
                tag_name = tag, draft, prerelease,
                assets = files.Select(file =>
                {
                    var path = $"/Zkvr/PaperDesk/releases/download/{tag}/{file.Name}";
                    assets[path] = file.Content;
                    return new
                    {
                        name = file.Name, size = file.Content.Length + (mutation == "metadata" ? 1 : 0), state = "uploaded",
                        digest = "sha256:" + (mutation == "digest" ? new string('9', 64) : Hash(file.Content)),
                        browser_download_url = "https://" + (mutation == "URL" ? "example.test" : "github.com") + path
                    };
                })
            };
        }
    }

    private sealed class CancelOnProgress(CancellationTokenSource source) : IProgress<int>
    {
        public void Report(int value) => source.Cancel();
    }

    private static async Task CheckPortable(string folder)
    {
        var target = Directory.CreateDirectory(Path.Combine(folder, "portable")).FullName;
        var profile = Path.Combine(target, "notes.db");
        var app = Path.Combine(target, "PaperDesk.exe");
        File.WriteAllText(profile, "local notes");
        File.WriteAllText(app, "old app");
        var download = Path.Combine(folder, "new.zip");
        var saved = Path.Combine(folder, "saved.zip");
        File.WriteAllText(download, "downloaded update");
        File.WriteAllText(saved, "previous ZIP");

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try
        {
            await PortableUpdate.SaveZip(download, saved, cancel.Token);
            throw new InvalidOperationException("A canceled copy must not replace the old ZIP.");
        }
        catch (OperationCanceledException) { }
        Require(File.ReadAllText(saved) == "previous ZIP", "Cancellation must preserve the old ZIP");
        await PortableUpdate.SaveZip(download, saved, CancellationToken.None);
        Require(File.ReadAllText(saved) == "downloaded update", "Copy the verified package bytes");
        Require(File.ReadAllText(profile) == "local notes" && File.ReadAllText(app) == "old app",
            "Saving the ZIP must not touch the active copy or data");
        Require(!Directory.EnumerateFiles(folder, "saved.zip.*.part").Any(), "Do not leave partial ZIPs");
        Console.WriteLine("PASS portable ZIP handoff preserves the running copy, profile and previous download on cancellation");
    }

    private static void CheckExtraction(string folder)
    {
        const string version = "1.0.0";
        var source = Directory.CreateDirectory(Path.Combine(folder, "Old portable")).FullName;
        var data = Directory.CreateDirectory(Path.Combine(source, "data")).FullName;
        var marker = Path.Combine(source, "PaperDesk.portable.txt");
        File.WriteAllText(marker, "0.11.0-preview.1");
        File.WriteAllText(Path.Combine(data, "sentinel"), "Unchanged");
        var target = PortableInstall.NextDirectory(source, version);
        foreach (var entries in new string[][] {
            ["../sentinel"], ["C:/data"], [@"..\sentinel"], ["data/settings.json"], ["Data/profiles/local/notes.db"],
            ["PaperDesk.profile.txt"], ["PaperDesk.installed.txt"], ["a.dll", "A.dll"], ["NUL.txt"], ["com2"],
            ["file.exe:alt"], ["folder./app"], ["file "], ["PaperDesk.exe","PaperDesk.dll","PaperDesk.portable.txt"] })
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var name in entries) zip.CreateEntry(name);
            stream.Position = 0;
            try
            {
                PortableInstall.Extract(stream, source, data, version, CancellationToken.None);
                throw new InvalidOperationException("Accepted unsafe ZIP: " + entries[0]);
            }
            catch (InvalidDataException) { }
            Require(!Directory.Exists(target) && !Directory.EnumerateDirectories(folder, ".paperdesk-*").Any(),
                "A failed extraction must not leave a partial application.");
        }

        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "PaperDesk.portable.txt"), version);
        var prior = PortableInstall.StartupCommand(Path.Combine(source, "PaperDesk.exe"), data);
        Require(PortableInstall.MigratedCommand(target, data, "Old portable", prior) ==
            PortableInstall.StartupCommand(Path.Combine(target, "PaperDesk.exe"), data) &&
            PortableInstall.MigratedCommand(target, data, "Old portable", null) == null &&
            PortableInstall.MigratedCommand(target, data, "Old portable", prior + " --tray") == null &&
            PortableInstall.MigratedCommand(target, folder, "Old portable", prior) == null,
            "Startup may follow an exact registration without taking over another profile.");
        var hint = Path.Combine(target, "PaperDesk.profile.txt");
        File.WriteAllText(hint, "Old portable");
        Require(ProfileStorage.Resolve([], target, folder).Root == data, "Restart the new version against the original data.");
        foreach (var name in new[] { @"..\Other", @"\\host\share", "C:", ".", "..", "aux.dat", "Old portable " })
        {
            File.WriteAllText(hint, name);
            try
            {
                ProfileStorage.Resolve([], target, folder);
                throw new InvalidOperationException("Accepted an invalid sibling reference.");
            }
            catch (InvalidDataException) { }
            Require(ProfileStorage.Resolve(["--data", data], target, folder).Root == data, "An explicit profile takes precedence.");
        }
        try
        {
            PortableInstall.Extract(Stream.Null, source, data, version, CancellationToken.None);
            throw new InvalidOperationException("Cannot overwrite a sibling application.");
        }
        catch (UpdateFolderExistsException) { }
        Require(!File.Exists(Path.Combine(folder, "sentinel")) && File.ReadAllText(Path.Combine(data, "sentinel")) == "Unchanged" &&
            File.ReadAllText(marker) == "0.11.0-preview.1", "Never write outside the new application directory.");
        Console.WriteLine("PASS portable path containment, reserved names, inventory, profile hints, failed staging and occupied destination");
    }

    private static HttpResponseMessage JsonResponse(object value) => new(HttpStatusCode.OK)
        { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Redirect(string address) => new(HttpStatusCode.Redirect)
        { Headers = { Location = new Uri(address) } };

    private static async Task RejectAsync<T>(Func<Task<T>> action)
    {
        try { _ = await action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("The invalid update must be rejected.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class FakeHttp(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(send(request));
    }
}
