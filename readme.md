# Zenitel Connect Pro SDK

.NET SDK for integrating third-party applications with **Zenitel Connect Pro** intercom and public-address systems, plus an example operator application built on it.

- **NuGet package:** [`Zenitel.ConnectPro.SDK`](https://www.nuget.org/packages/Zenitel.ConnectPro.SDK)
- **SDK documentation:** [src/IntegrationModule/README.md](src/IntegrationModule/README.md). This is the same README shipped with the NuGet package and covers installation, quick start, every feature area, and the event and collection reference.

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
| `ZenitelConnectProSDK.sln` | Solution containing all of the above. |

---

## Building

### SDK only

Requires the .NET SDK (any version that can build `netstandard2.1` and `net48`). Building `net48` on Windows needs the .NET Framework 4.8 targeting pack.

```bash
dotnet build src/IntegrationModule/IntegrationModule.csproj -c Release
```

The SDK targets both `netstandard2.1` and `net48` in a single build. Output goes to `src/IntegrationModule/bin/<Configuration>/<framework>/Zenitel.ConnectPro.SDK.dll`, and a `.nupkg` is generated on every build.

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
src\IntegrationModule\PackCommand.ps1 -Version 1.2.8-test1  # local test build
```

Always give test builds a prerelease suffix, so they never clash with a released version in the NuGet cache. The package is built from the csproj; `IntegrationModule.nuspec` is only a manual fallback for `nuget.exe`.

**Do not change `AssemblyVersion`.** It is fixed at `1.1.0.0` in `src/IntegrationModule/Properties/AssemblyInfo.cs` to keep binary compatibility with existing integrations. Only bump `<Version>` in the csproj and `AssemblyFileVersion` / `AssemblyInformationalVersion` in `AssemblyInfo.cs`. That file explains why.

---

## License

Licensed under the [MIT License](https://opensource.org/licenses/MIT).
