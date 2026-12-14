# Windows publisher signing

PaperDesk 1.0 uses a pinned key for GitHub release metadata. Windows Authenticode has a separate purpose. It requires a verified publisher identity. The 1.0 Windows binaries published by Zkvr have **no Authenticode signature**. Windows may show an unknown publisher warning. See [Microsoft's guidance on SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation).

## Building with a verified publisher

Use PowerShell 7.4 or newer, a current x64 Windows SDK with [SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool) and a trusted code signing provider. Keep the provider configuration and credentials outside the checkout. Never put a private key, account secret, token or PIN in a build argument.

For [Azure Artifact Signing](https://learn.microsoft.com/en-us/azure/artifact-signing/how-to-signing-integrations), install the Microsoft signing client, set up a Public Trust profile and sign in with a narrowly scoped signing role. Create the provider's metadata file with its endpoint, account and profile. Use the actual subject of the approved certificate and the correct local paths in this example.

```json
{
  "provider": "ArtifactSigning",
  "subject": "CN=Replace with exact certificate subject",
  "signTool": "C:/SDK/bin/x64/signtool.exe",
  "dlib": "C:/Signing/x64/Azure.CodeSigning.Dlib.dll",
  "metadata": "C:/Signing/metadata.json"
}
```

For a certificate exposed by a hardware token or supported key provider in the current user's Personal store, supply this configuration. The thumbprint is a certificate selector. SignTool uses SHA-256 for the file and timestamp.

```json
{
  "provider": "Certificate",
  "subject": "CN=Replace with exact certificate subject",
  "signTool": "C:/SDK/bin/x64/signtool.exe",
  "thumbprint": "Replace with the certificate thumbprint",
  "timestamp": "https://timestamp.digicert.com"
}
```

Run the configuration check on the signing machine first. It validates local tools and configuration. It cannot confirm cloud authorization. Then build in a fresh directory.

```powershell
$provider = 'C:\Signing\paperdesk.json'
./scripts/sign-windows.ps1 -Configuration $provider -CheckOnly
./scripts/package-release.ps1 -Compiler $compiler -ExpectedTag v1.0.0 -WindowsSigning $provider -Output artifacts/signed
```

The build signs PaperDesk.exe and the three PaperDesk assemblies before archiving them. [Inno Setup](https://jrsoftware.org/ishelp/topic_setup_signtool.htm) calls the same script for its temporary copies, uninstaller and Setup. Every call checks Windows trust, a timestamp and the exact expected subject. Never fall back to an unsigned package after a failed signing job. Run a clean installation and verify the installed executable and uninstaller again. Inspect third-party PE signatures separately if preparing a Microsoft Store submission.

Generate and sign the update metadata **after** signing Windows files. Any later change to a binary invalidates its entry. See [release procedure](RELEASING.md).
