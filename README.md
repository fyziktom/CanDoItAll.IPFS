# CanDoItAll.IPFS

[![Validation](https://github.com/fyziktom/CanDoItAll.IPFS/actions/workflows/validation.yml/badge.svg?branch=main&event=push)](https://github.com/fyziktom/CanDoItAll.IPFS/actions/workflows/validation.yml)
[![Client version](https://img.shields.io/nuget/v/CanDoItAll.IPFS.Client.svg?logo=nuget&label=Client)](https://www.nuget.org/packages/CanDoItAll.IPFS.Client)
[![Client downloads](https://img.shields.io/nuget/dt/CanDoItAll.IPFS.Client.svg?logo=nuget&label=Client%20downloads)](https://www.nuget.org/packages/CanDoItAll.IPFS.Client)
[![Engine version](https://img.shields.io/nuget/v/CanDoItAll.IPFS.Engine.svg?logo=nuget&label=Engine)](https://www.nuget.org/packages/CanDoItAll.IPFS.Engine)
[![Engine downloads](https://img.shields.io/nuget/dt/CanDoItAll.IPFS.Engine.svg?logo=nuget&label=Engine%20downloads)](https://www.nuget.org/packages/CanDoItAll.IPFS.Engine)
[![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/11.0)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

`CanDoItAll.IPFS` provides an embedded IPFS engine, reusable IPFS contracts, a typed
.NET client, and a Blazor node-control application for operating a local or remote node.

## Ownership

This repository owns:

- the reusable `CanDoItAll.IPFS.Client`, `CanDoItAll.IPFS.Core`, and
  `CanDoItAll.IPFS.Engine` packages;
- the maintained embedded IPFS engine and its HTTP API;
- the NodeControl application and its repository-specific Docker and release tooling.

This repository does not own:

- the IPFS protocol specification or public IPFS network;
- CanDoItAll Components, the shared UI library pinned for NodeControl under
  `vendor/CanDoItAll.Components`;
- cross-repository standards and orchestration, which are maintained in
  `CanDoItAll.SharedInfo`.

## Projects And Packages

| Project or package | Purpose |
|---|---|
| `src/CanDoItAll.IPFS.Client` | Consumer-facing typed HTTP client for an IPFS node |
| `src/CanDoItAll.IPFS.Core` | Shared IPFS contracts and value types |
| `src/CanDoItAll.IPFS.Engine` | Embedded IPFS node and HTTP API |
| `src/CanDoItAll.IPFS.NodeControl.Abstractions` | UI-neutral NodeControl contracts and models |
| `src/CanDoItAll.IPFS.NodeControl` | Desktop-oriented Blazor node-control application |
| `tests/CanDoItAll.IPFS.Client.Tests` | Isolated Client/Core transport and contract tests |
| `tests/CanDoItAll.IPFS.Tests` | Unit, integration, contract, and UI-facing tests |

Applications that connect to a running node install [Client](src/CanDoItAll.IPFS.Client/README.md).
Hosts that run their own node in-process install [Engine](src/CanDoItAll.IPFS.Engine/README.md).
Each brings [Core](src/CanDoItAll.IPFS.Core/README.md) transitively. Install Core on
its own when implementing a protocol adapter or sharing CID and address types.

## Requirements

- .NET SDK `11.0.101`, with compatible patch roll-forward as pinned by `global.json`.
- Access to [nuget.org](https://www.nuget.org/) for package restore.
- Docker Desktop or a compatible Docker Engine for container validation and local
  container workflows.

## Build And Test

Run from the repository root:

```powershell
git submodule update --init vendor/CanDoItAll.Components
dotnet restore .\CanDoItAll.IPFS.slnx --configfile .\NuGet.config
dotnet build .\CanDoItAll.IPFS.slnx --configuration Release --no-restore
dotnet test .\CanDoItAll.IPFS.slnx --configuration Release --no-build
```

## Run NodeControl

Set a development passphrase and node repository path in the shell that starts the app:

```powershell
$env:IPFS_PASS = "Choose-A-Strong-Local-Passphrase"
$env:IPFS_PATH = "C:\ipfs-data\local-node"
dotnet run --project .\src\CanDoItAll.IPFS.NodeControl\CanDoItAll.IPFS.NodeControl.csproj --framework net11.0
```

The control app can connect to a configured remote endpoint or start the local engine
when the configured target resolves to this machine and no node is listening.
On Windows, use `--framework net11.0-windows` to run the desktop/tray variant.

Important configuration:

- `IPFS_PASS` unlocks the local engine repository.
- `IPFS_PATH` selects the local node repository path.
- `IPFS_NODE_API_URL` overrides the engine API bind URL.
- `src/CanDoItAll.IPFS.NodeControl/appsettings.json` contains NodeControl defaults.

### Review and share pinned content

In **Files**, open a file's details to view its CID, path and gateway link. The copy
icon beside an identifier copies its complete value, even when the display is shortened.

Use **Share** to choose a receiver. **Check receiver** verifies its node before live
delivery. **Prepare offline export** creates a request file for later delivery under
the configured sender policy. On the receiving node, open **Pin requests** to import
the file, inspect its sender, content and trust status, then accept or reject it.
Expand **Connection and request details** for endpoint addresses, the request ID and
timestamps.

## Containers

The canonical Compose model is a loopback-only local development stack:

```powershell
Copy-Item .env.example .env
# Replace the placeholder IPFS_PASS in the ignored .env file.
docker compose --env-file .env config --quiet
docker compose --env-file .env up -d --build --wait --wait-timeout 120
docker compose --env-file .env down
```

Default endpoints:

- NodeControl UI: `http://127.0.0.1:5093`
- IPFS node API: `http://127.0.0.1:5001`
- IPFS gateway: `http://127.0.0.1:5001/ipfs/{cid}`

Normal teardown preserves named volumes. Destructive volume reset is intentionally not
part of the normal workflow. See [container operations](docs/operations/containers.md)
and [backup and restore](docs/operations/backup-and-restore.md).

After the .NET unit tests and container smoke validation pass, pushes to `main` publish
commit-tagged Linux images to GitHub Container Registry:

- `ghcr.io/fyziktom/candoitall-ipfs-node:sha-<commit>`
- `ghcr.io/fyziktom/candoitall-ipfs-node-control:sha-<commit>`

Tags named `v<version>` additionally publish the immutable semantic version tag.

## Documentation

- [Architecture and ownership](docs/architecture.md)
- [Container operations](docs/operations/containers.md)
- [Backup and restore](docs/operations/backup-and-restore.md)
- [Contributing](CONTRIBUTING.md)
- [Security](SECURITY.md)

## Packaging And Releases

Client, Core and Engine share the committed package version `0.43.1`. The Engine
fixes concurrent initialization of block and pin stores on the first import.
HTTP uploads finish writing progress before returning the final CID and preserve
the original error if an upload fails during streaming.

Build the candidate from a reviewed checkout with the repository packaging tool:

```powershell
.\tools\deployment\nugets\Build-NuGets.ps1 -WhatIf
.\tools\deployment\nugets\Build-NuGets.ps1 -Configuration Release
```

The command restores, builds, tests and validates the archives in a fresh
`artifacts/packages/<version>_<timestamp>` directory. `-Version` overrides all
three package versions together. Publish the reviewed Core package before its
Client and Engine dependents when the release is approved.

Build standalone NodeControl/engine release bundles with:

```powershell
.\tools\deployment\Build-Release.ps1 -WhatIf
.\tools\deployment\Build-Release.ps1
```

## Acknowledgements

`CanDoItAll.IPFS` is developed and maintained by
[`fyziktom`](https://github.com/fyziktom). It builds on Richard Schneider's original
[`net-ipfs-engine`](https://github.com/richardschneider/net-ipfs-engine),
[`net-ipfs-core`](https://github.com/richardschneider/net-ipfs-core), and
[`net-ipfs-http-client`](https://github.com/richardschneider/net-ipfs-http-client)
projects. Many thanks to Richard Schneider and the upstream contributors for making that
foundation available.

Since that foundation, this repository has been substantially extended and modernized
across the protocol libraries, embedded engine, typed HTTP client, NodeControl UI,
security, tests, packaging, and container deployment. Development continues here as the
independently maintained CanDoItAll IPFS implementation.

## License And Contributions

This repository uses the [MIT License](LICENSE). The current work is copyright
(c) 2026 `fyziktom`; Richard Schneider's original 2018 copyright notice is retained for
the upstream foundation. Additional copied-source attribution is recorded in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Code contributions are limited to partners explicitly approved by the maintainer.
Unsolicited pull requests are not accepted. See [CONTRIBUTING.md](CONTRIBUTING.md) and
contact the `fyziktom` account on LinkedIn before preparing or opening a pull request.
