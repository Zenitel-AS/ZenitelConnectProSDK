# Zenitel Connect Pro SDK

.NET SDK for integrating third-party applications with **Zenitel Connect Pro** intercom and public-address systems, plus an example operator application built on it.

- **NuGet package:** [`Zenitel.ConnectPro.SDK`](https://www.nuget.org/packages/Zenitel.ConnectPro.SDK)
- **SDK documentation:** [src/IntegrationModule/README.md](src/IntegrationModule/README.md). This is the same README shipped with the NuGet package and covers installation, quick start, every feature area, and the event and collection reference.
- **Release notes:** [CHANGELOG.md](CHANGELOG.md) lists the changes in every package version.

```bash
dotnet add package Zenitel.ConnectPro.SDK
```

---

## Repository structure

| Path | Contents |
|---|---|
| `src/IntegrationModule` | The SDK project (`IntegrationModule.csproj`), which builds `Zenitel.ConnectPro.SDK.dll` and the NuGet package. Contains `Core`, the WAMP client (`WampClient/`), the REST client (`REST/`) and GPIO transports. |
| `src/SharedComponents` | Shared project compiled into the SDK: handlers, models, DTOs, events, collections and tools. |
| `Example/Zenitel Connect Pro Operator` | Example operator app (shared UI and logic): Avalonia, CommunityToolkit.Mvvm, Microsoft.Extensions.Hosting/DI, EF Core with SQLite. |
| `Example/Zenitel Connect Pro Operator.Desktop` | Desktop head for the example app. |
| `Example/Zenitel Connect Pro Operator.Android` | Android head for the example app. |
| `Zenitel Connect Pro Operator.iOS` | iOS head for the example app. |
| `tests/IntegrationModule.Tests` | xUnit tests for the SDK (`net9.0`). |
| `CHANGELOG.md` | Release notes per package version. |
| `ZenitelConnectProSDK.sln` | Solution containing the SDK and the example app. |

---

## Building

### SDK only

Requires the .NET SDK (any version that can build `netstandard2.1` and `net48`). Building `net48` on Windows needs the .NET Framework 4.8 targeting pack.

```bash
dotnet build src/IntegrationModule/IntegrationModule.csproj -c Release
```

The SDK targets both `netstandard2.1` and `net48` in a single build. Output goes to `src/IntegrationModule/bin/<Configuration>/<framework>/Zenitel.ConnectPro.SDK.dll`, and a `.nupkg` is generated on every build.

### Tests

Requires the .NET 9 SDK or later.

```bash
dotnet test tests/IntegrationModule.Tests/IntegrationModule.Tests.csproj
```

The tests run without a Zenitel Connect Pro server.

### Example operator app

Requires the **.NET 10 SDK**. The Android and iOS heads also need their workloads:

```bash
dotnet workload install android ios
```

Run the desktop app:

```bash
dotnet run --project "Example/Zenitel Connect Pro Operator.Desktop/Zenitel Connect Pro Operator.Desktop.csproj"
```

Building the full solution without the mobile workloads fails only on the Android and iOS projects. Build the SDK and desktop projects individually if you don't need mobile.

---

## Packaging and releasing

The package version is set by `<Version>` in `src/IntegrationModule/IntegrationModule.csproj`. Build packages with the pack script. It does a clean build, writes the `.nupkg` and `.snupkg` to `src/IntegrationModule/nupkgs`, clears only that version from the local NuGet cache, and fails if `AssemblyVersion` isn't `1.1.0.0`:

```powershell
src\IntegrationModule\PackCommand.ps1                       # release: version from the csproj
src\IntegrationModule\PackCommand.ps1 -Version 1.2.9-test1  # local test build
```

Always give test builds a prerelease suffix, so they never clash with a released version in the NuGet cache. The package is built from the csproj; `IntegrationModule.nuspec` is only a manual fallback for `nuget.exe`.

**Do not change `AssemblyVersion`.** It is fixed at `1.1.0.0` in `src/IntegrationModule/Properties/AssemblyInfo.cs` to keep binary compatibility with existing integrations. Only bump `<Version>` in the csproj and `AssemblyFileVersion` / `AssemblyInformationalVersion` in `AssemblyInfo.cs`. That file explains why.

### Release checklist

1. On a branch named after the version (for example `1.2.9`), bump the version in the csproj, `AssemblyInfo.cs` (file and informational versions only) and `IntegrationModule.nuspec`.
2. Add the release to `CHANGELOG.md` and the "What's new" section of `src/IntegrationModule/README.md`.
3. Run the tests, then build the package with `PackCommand.ps1`.
4. Merge the branch into `master` and tag the merge commit with the version:

   ```powershell
   git tag -a v1.2.9 -m "Zenitel.ConnectPro.SDK 1.2.9"
   git push origin master v1.2.9
   ```

5. Push the package to nuget.org:

   ```powershell
   dotnet nuget push src\IntegrationModule\nupkgs\Zenitel.ConnectPro.SDK.1.2.9.nupkg --api-key <YOUR_NUGET_KEY> --source https://api.nuget.org/v3/index.json
   ```

   nuget.org never accepts the same version twice; a published version can only be unlisted. Make sure the package is final before pushing.

---

## License

Licensed under the [MIT License](https://opensource.org/licenses/MIT).
