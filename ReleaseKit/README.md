# RelayDesk release operator kit

For a Windows release operator with PowerShell 7.4 or newer and a trusted local build. Run from this directory. The script leaves the input build unchanged. It never publishes, launches, installs, generates keys or exports private keys.

## 1. Check the build

Point the script at the folder containing RelayDesk.exe, RelayDesk.dll, RelayDesk.runtimeconfig.json and RelayDesk.deps.json. The example uses a future patch build. Enter the actual three-part assembly version and your exact publisher name.

~~~powershell
$release = @{
    BuildFolder = 'D:\Builds\RelayDesk\4.0.1'
    ExpectedVersion = '4.0.1'
    Publisher = 'Example Studio'
}
.\New-RelayRelease.ps1 @release
~~~

With these arguments the script checks file sizes, the DLL name and version, builds a temporary ZIP, checks each member against its source and discards the temporary output. Compare the printed input hashes with your approved build. Preflight uses no certificate.

## 2. Prepare a signed release

Use certificates already provisioned in the Windows Current User personal certificate store. The release certificate must have a usable ECDSA NIST P-256 private key. For Windows signing, select a separate code signing certificate with a private key and a chain trusted on the signing PC. Copy each certificate's 40-character Windows thumbprint without spaces. The script selects the certificate by this identifier and asks Windows to perform signing. A hardware provider may request a PIN.

Use an existing local parent folder and a **new** child folder for each build. Sign only reviewed inputs in a trusted directory. Enter the thumbprints at the prompts below. The script makes no timestamp request. Windows certificate validation can depend on local trust and revocation policy. An offline run needs the required trust material already provisioned.

~~~powershell
$signing = @{
    OutputFolder = 'D:\Releases\RelayDesk-4.0.1'
    ReleaseCertificate = Read-Host 'Release certificate thumbprint'
    AuthenticodeCertificate = Read-Host 'Windows code signing certificate thumbprint'
    InstallerPath = 'D:\Builds\Setup\RelayDeskSetup.exe'
}
.\New-RelayRelease.ps1 @release @signing -Sign
~~~

Omit InstallerPath to sign just the application EXE and DLL plus the update manifest. To sign only the update manifest, omit both InstallerPath and AuthenticodeCertificate. A manifest signature alone does not add a Windows signature to the application.

## 3. Verify the result

- Desktop contains copies of the four application files and, when selected, the setup launcher beside them. Windows signing runs on these copies before the ZIP is built. The script checks the signer thumbprint and Windows signature status for each signed binary.
- Feed contains RelayDesk.zip, release.json and release.sig. The ZIP has exactly four application files at its root. Each file is limited to 32 MiB and the ZIP to 64 MiB. The launcher stays outside the update ZIP.
- The manifest contains app, version, publisher and sha256. The script signs the exact UTF-8 file bytes with P-256 and SHA-256, saves a raw 64-byte IEEE P1363 signature and verifies it before moving the prepared folder into place.
- Provide publisher-public.pem and its printed SHA-256 fingerprint through an independently trusted channel. The fingerprint covers the DER public key and differs from the Windows certificate thumbprint.
- On a separate test installation, open Install & updates, select the local Feed folder, enter the exact publisher name and paste the trusted PEM. Choose Verify release and compare the displayed fingerprint. A verified update is offered only for a newer version. Test the desktop launcher and the update path before distribution.

If signing or validation fails, review the error and correct the inputs. Never reuse a shipped version for different bytes, edit the manifest after signing or alter the ZIP after verification.
