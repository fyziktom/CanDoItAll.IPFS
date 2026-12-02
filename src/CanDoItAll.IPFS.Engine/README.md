# CanDoItAll.IPFS.Engine

Embed an IPFS node in a .NET 10 application to add, pin and retrieve
content by CID. The engine implements the Core API in-process and includes
an ASP.NET Core HTTP host. Applications that connect to an existing node
can install [CanDoItAll.IPFS.Client](https://www.nuget.org/packages/CanDoItAll.IPFS.Client).

## Install

```shell
dotnet add package CanDoItAll.IPFS.Engine
```

The package depends on `CanDoItAll.IPFS.Core` and the .NET 10 ASP.NET Core
shared framework. A framework-dependent deployment needs the ASP.NET Core
Runtime on its host.

## Store and read content

Provide `IPFS_PASS` through your application's secret configuration and set
`IPFS_PATH` to a writable directory dedicated to this node. Reuse that
directory and passphrase across restarts. Starting the engine initializes the
repository and starts the peer networking services.

```csharp
using Ipfs.Engine;

using var engine = new IpfsEngine();
await engine.StartAsync();
try {
    var file = await engine.FileSystem.AddTextAsync("Hello from IPFS");
    var text = await engine.FileSystem.ReadAllTextAsync(file.Id.ToString());
    Console.WriteLine(text);
} finally {
    await engine.StopAsync();
}
```

Keep one engine per running repository. Applications that need a separate HTTP
API or an operator UI can run the repository's Engine or NodeControl containers.
See [container operations](https://github.com/fyziktom/CanDoItAll.IPFS/blob/main/docs/operations/containers.md)
and [repository backup and restore](https://github.com/fyziktom/CanDoItAll.IPFS/blob/main/docs/operations/backup-and-restore.md).

## License and acknowledgements

CanDoItAll.IPFS.Engine is distributed under the
[MIT License](https://github.com/fyziktom/CanDoItAll.IPFS/blob/main/LICENSE).
Many thanks to Richard Schneider and the contributors to the original
[net-ipfs-engine](https://github.com/richardschneider/net-ipfs-engine). This
package includes third-party notices and license text for the bundled source.
