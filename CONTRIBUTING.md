# Contribute

## Prerequisites

[.NET SDK](https://dotnet.microsoft.com/download) version `11.0.101` or a later stable patch in the `11.0.1xx` feature band, as specified by [`global.json`](global.json), and your favorite code editor.

- [Visual Studio 2026 version 18.12 or later](https://visualstudio.microsoft.com/downloads/) with the **.NET desktop development** workload
- [Visual Studio Code](https://code.visualstudio.com/Download) with the [C# for Visual Studio Code](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csharp) extension

## Develop in Visual Studio

You can open *src\WinSW.sln* and then build and run tests from within Visual Studio.

## Develop with .NET CLI

### Build

```console
dotnet build src\WinSW.sln
```

### Test

```console
dotnet test src\WinSW.sln
```

### Publish a self-contained executable

```console
dotnet publish src\WinSW\WinSW.csproj -c Release -r win-x64 --self-contained true
```

For self-contained Release builds, WinSW removes ReadyToRun code from copies of the bundled .NET framework assemblies. This reduces the executable size and increases cold startup time. Add `-p:StripFrameworkReadyToRun=false` to use the original runtime assemblies with Microsoft's signatures and matching debug symbols.

## See also

[How to: Debug Windows Service Applications](https://learn.microsoft.com/dotnet/framework/windows-services/how-to-debug-windows-service-applications)
