using System.Security.Cryptography;
using System.Text.Json;

namespace PaperDesk.Desktop.Services;

internal sealed record ReleaseFile(string Name, long Size, string Sha256);

internal sealed record UpdateManifest(int Schema, string Tag, string Notes, ReleaseFile[] Assets)
{
    internal const string Name = "PaperDesk-Update.json";
    internal const string Signature = "PaperDesk-Update.sig";
    internal const int MaximumSize = 64 * 1024;
    internal const int SignatureSize = 64;
    internal const string Setup = "PaperDesk-Setup-win-x64.exe";
    internal const string Portable = "PaperDesk-Portable-win-x64.zip";
    internal const long MaxPackageBytes = 512L * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        { MaxDepth = 5, AllowDuplicateProperties = false };

    internal static string PublicKey
    {
        get
        {
            using var stream = typeof(UpdateManifest).Assembly.GetManifestResourceStream("PaperDesk.UpdatePublicKey")
                ?? throw new InvalidDataException("Missing release verification key.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    // Only the pinned publisher key can authorize a release. GitHub's digest
    // provides a second check, never a fallback for a missing signature.
    internal static UpdateManifest Verify(byte[] document, byte[] signature, string tag, string publicKey)
    {
        if (document.Length is 0 or > MaximumSize || signature.Length != SignatureSize) throw Invalid();
        using var verifier = ECDsa.Create();
        verifier.ImportFromPem(publicKey);
        if (verifier.KeySize != 256 || !verifier.VerifyData(document, signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw Invalid();

        var manifest = JsonSerializer.Deserialize<UpdateManifest>(document, Options);
        if (manifest is not { Schema: 1, Notes.Length: > 0 and <= 12000, Assets.Length: 2 } ||
            manifest.Tag != tag || manifest.Notes.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) ||
            manifest.Assets.Any(file => file is not { Name: Setup or Portable, Size: > 0 and <= MaxPackageBytes } || !IsDigest(file.Sha256)) ||
            manifest.Assets[0].Name == manifest.Assets[1].Name) throw Invalid();
        return manifest;
    }

    internal static bool IsDigest(string? hash) => hash is { Length: 64 } && hash.AsSpan().IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;
    internal static InvalidDataException Invalid() => new("PaperDesk could not authenticate this release.");
}
