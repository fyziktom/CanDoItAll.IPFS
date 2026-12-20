using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using CanDoItAll.Components.BaseLib;
using Ipfs.Engine.ClientTests;
using CanDoItAll.IPFS.NodeControl.Abstractions;
using CanDoItAll.IPFS.NodeControl.Components.Layout;
using CanDoItAll.IPFS.NodeControl.Components.Pages;
using CanDoItAll.IPFS.NodeControl.Models;
using CanDoItAll.IPFS.NodeControl.Options;
using CanDoItAll.IPFS.NodeControl.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CanDoItAll.IPFS.Tests.NodeControl;

[TestClass]
public sealed class PinRequestUiTests
{
    [TestMethod]
    public async Task PinRequests_Renders_Stored_Request_And_Pending_Actions()
    {
        await using var host = await TestIpfsHttpHost.StartAsync().ConfigureAwait(false);
        var tempRoot = CreateTempRoot();

        try
        {
            using var context = CreateContext(host.BaseAddress, tempRoot);
            var workflow = context.Services.GetRequiredService<RemotePinRequestWorkflowService>();
            var stored = workflow.Enqueue(CreateEnvelope("Backup copy", "Please pin this folder for the remote team."));

            var cut = context.Render<PinRequests>();

            cut.WaitForAssertion(() =>
            {
                StringAssert.Contains(cut.Markup, "Backup copy");
                StringAssert.Contains(cut.Markup, "Pending");
                StringAssert.Contains(cut.Markup, "Compatibility");
                StringAssert.Contains(cut.Markup, "Details");
                StringAssert.Contains(cut.Markup, "4 KB");
            }, TimeSpan.FromSeconds(10));

            cut.FindAll("button")
                .Single(button => string.Equals(button.TextContent.Trim(), "Details", StringComparison.Ordinal))
                .Click();

            cut.WaitForAssertion(() =>
            {
                StringAssert.Contains(cut.Markup, "Please pin this folder for the remote team.");
                StringAssert.Contains(cut.Markup, stored.SecurityMessage);
                StringAssert.Contains(cut.Markup, "Envelope");
                StringAssert.Contains(cut.Markup, "Accept");
                StringAssert.Contains(cut.Markup, "Reject");
                StringAssert.Contains(cut.Markup, "Direct items");
                Assert.HasCount(1, cut.FindAll("dialog button[aria-label='Copy IPFS address']"));
            }, TimeSpan.FromSeconds(10));
        }
        finally
        {
            TryDelete(tempRoot);
        }
    }

    [TestMethod]
    public async Task PinRequests_Filter_Buttons_Reduce_Card_List()
    {
        await using var host = await TestIpfsHttpHost.StartAsync().ConfigureAwait(false);
        var tempRoot = CreateTempRoot();

        try
        {
            using var context = CreateContext(host.BaseAddress, tempRoot);
            var workflow = context.Services.GetRequiredService<RemotePinRequestWorkflowService>();
            workflow.Enqueue(CreateEnvelope("Pending archive", "Pending request"));
            var store = context.Services.GetRequiredService<RemotePinRequestStore>();
            var accepted = workflow.Enqueue(CreateEnvelope("Accepted archive", "Accepted request"));
            store.Update(accepted.Request.RequestId, item =>
            {
                item.State = RemotePinRequestState.Accepted;
                item.RespondedAtUtc = DateTimeOffset.UtcNow;
            });

            var cut = context.Render<PinRequests>();

            cut.WaitForAssertion(() =>
            {
                StringAssert.Contains(cut.Markup, "Pending archive");
                StringAssert.Contains(cut.Markup, "Accepted archive");
            }, TimeSpan.FromSeconds(10));

            cut.FindAll("button[aria-pressed]")
                .Single(button => button.TextContent.Trim().StartsWith("Pending", StringComparison.Ordinal))
                .Click();

            cut.WaitForAssertion(() =>
            {
                StringAssert.Contains(cut.Markup, "Pending archive");
                Assert.IsFalse(cut.Markup.Contains("Accepted archive", StringComparison.Ordinal));
            }, TimeSpan.FromSeconds(10));
        }
        finally
        {
            TryDelete(tempRoot);
        }
    }

    [TestMethod]
    public async Task MainLayout_Shows_Pending_Pin_Request_Count_In_Navigation()
    {
        await using var host = await TestIpfsHttpHost.StartAsync().ConfigureAwait(false);
        var tempRoot = CreateTempRoot();

        try
        {
            using var context = CreateContext(host.BaseAddress, tempRoot);
            context.Services.AddSingleton<IJSRuntime>(new SideMenuTestJsRuntime());
            var workflow = context.Services.GetRequiredService<RemotePinRequestWorkflowService>();
            workflow.Enqueue(CreateEnvelope("Quarterly archive", "Keep a second copy on the backup receiver."));

            var cut = context.Render<MainLayout>(parameters => parameters
                .Add(layout => layout.Body, (RenderFragment)(builder => builder.AddMarkupContent(0, "<h1>Dashboard</h1>"))));

            cut.WaitForAssertion(() =>
            {
                var navigationItem = cut.Find(
                    "[data-testid='side-menu-ipfs-node-control-primary-navigation-item-pin-requests']");
                StringAssert.Contains(navigationItem.TextContent, "Pin requests");
                StringAssert.Contains(navigationItem.TextContent, "1");
                StringAssert.Contains(cut.Markup, "IPFS Node Control");
            }, TimeSpan.FromSeconds(10));

            Assert.AreEqual(
                0,
                context.Services.GetRequiredService<TestNodeHostController>().StartAttempts,
                "Rendering the layout must not start an external node process in a component test.");
        }
        finally
        {
            TryDelete(tempRoot);
        }
    }

    private sealed class SideMenuTestJsRuntime : IJSRuntime
    {
        private const string SideMenuModulePath =
            "./_content/CanDoItAll.Components.BaseLib/Components/Navigation/SideMenu.razor.js";

        private const string NotificationModulePath =
            "./_content/CanDoItAll.Components.BaseLib/Components/Feedback/Notification.razor.js";

        private readonly SideMenuTestJsModule module = new();

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "BL0016", Justification = "Local delegation in a test double never calls a browser.")]
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier,
            CancellationToken cancellationToken,
            object?[]? args)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(identifier, "import", StringComparison.Ordinal))
            {
                return ValueTask.FromResult(default(TValue)!);
            }

            if (args is not [string modulePath]
                || modulePath is not (SideMenuModulePath or NotificationModulePath))
            {
                throw new InvalidOperationException($"The layout imported an unexpected JavaScript module: {args?.FirstOrDefault()}.");
            }

            return ValueTask.FromResult((TValue)(object)module);
        }
    }

    private sealed class SideMenuTestJsModule : IJSObjectReference
    {
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "BL0016", Justification = "Local delegation in a test double never calls a browser.")]
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier,
            CancellationToken cancellationToken,
            object?[]? args)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(identifier, "initialize", StringComparison.Ordinal))
            {
                return ValueTask.FromResult(default(TValue)!);
            }

            var initialization = Activator.CreateInstance(typeof(TValue), nonPublic: true)
                ?? throw new InvalidOperationException("SideMenu initialization could not be created.");
            return ValueTask.FromResult((TValue)initialization);
        }

        public ValueTask DisposeAsync()
            => ValueTask.CompletedTask;
    }

    private sealed class TestNodeHostController : INodeHostController
    {
        public int StartAttempts { get; private set; }

        public string? FindRepoRoot(string? startPath = null)
            => null;

        public bool IsLocalEndpoint(Uri endpoint)
            => false;

        public Task<bool> IsEndpointListeningAsync(
            Uri endpoint,
            CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> IsEndpointHealthyAsync(
            Uri endpoint,
            string relativePath,
            HttpMethod? method = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task WaitForEndpointStateAsync(
            Uri endpoint,
            bool shouldBeListening,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public bool TryStartLocalNodeHost(
            string repoRoot,
            Uri endpoint,
            out int? processId)
        {
            StartAttempts++;
            processId = null;
            return false;
        }

        public bool TryStopLocalNodeHost(
            string repoRoot,
            Uri endpoint,
            TimeSpan waitTimeout,
            out int? processId)
        {
            processId = null;
            return false;
        }

        public Task<bool> EnsureOwnedLocalNodeHostExitedAsync(
            TimeSpan gracefulTimeout,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }

    private static BunitContext CreateContext(Uri baseAddress, string tempRoot)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Debug));
        context.Services.AddCanDoItAllBaseLib();
        context.Services.AddSingleton<NotificationService>();
        context.Services.AddSingleton(Options.Create(new ExplorerIndexStoreOptions
        {
            FilePath = Path.Combine(tempRoot, "explorer.db")
        }));
        context.Services.AddSingleton<ExplorerIndexStore>();
        context.Services.AddSingleton<IExplorerIndexStore>(serviceProvider => serviceProvider.GetRequiredService<ExplorerIndexStore>());
        context.Services.AddSingleton(Options.Create(new RemotePinRequestStoreOptions
        {
            FilePath = Path.Combine(tempRoot, "remote-pin-requests.json")
        }));
        context.Services.AddSingleton(Options.Create(new RemotePinSecurityOptions
        {
            CompatibilityModeEnabled = true
        }));
        context.Services.AddSingleton<RemotePinRequestStore>();
        context.Services.AddSingleton<IRemotePinRequestStore>(serviceProvider => serviceProvider.GetRequiredService<RemotePinRequestStore>());
        context.Services.AddSingleton(Options.Create(new ServerNodeSettingsStoreOptions
        {
            FilePath = Path.Combine(tempRoot, "current-node-settings.json")
        }));
        context.Services.AddSingleton<ServerNodeSettingsStore>();
        context.Services.AddSingleton<IServerNodeSettingsStore>(serviceProvider => serviceProvider.GetRequiredService<ServerNodeSettingsStore>());
        context.Services.AddSingleton<CurrentNodeTargetRegistry>();
        context.Services.AddSingleton<TestNodeHostController>();
        context.Services.AddSingleton<INodeHostController>(
            serviceProvider => serviceProvider.GetRequiredService<TestNodeHostController>());
        context.Services.AddSingleton<LocalNodeBootstrapService>();
        context.Services.AddSingleton<CurrentNodeLeaseFactory>();
        context.Services.AddSingleton<INodeConnectionLeaseFactory>(serviceProvider => serviceProvider.GetRequiredService<CurrentNodeLeaseFactory>());
        context.Services.AddSingleton<ConfiguredNodeStatusService>();
        context.Services.AddSingleton<RemotePinRequestSecurityService>();
        context.Services.AddSingleton<RemotePinRequestWorkflowService>();
        context.Services.AddSingleton<NodeSessionState>(_ =>
        {
            var targetRegistry = _.GetRequiredService<CurrentNodeTargetRegistry>();
            var state = new NodeSessionState(
                Options.Create(new NodeConnectionSettings
                {
                    BaseUrl = baseAddress.ToString(),
                    ApiPath = "api/v0",
                    TimeoutSeconds = 15
                }),
                targetRegistry);
            state.Update(new NodeConnectionSettings
            {
                Label = "Receiver node",
                BaseUrl = baseAddress.ToString(),
                ApiPath = "api/v0",
                TimeoutSeconds = 15
            });
            return state;
        });
        context.Services.AddSingleton<NodeSettingsBrowserStorage>();
        return context;
    }

    private static RemotePinRequestEnvelope CreateEnvelope(string displayName, string note)
        => new()
        {
            RequestId = Guid.NewGuid().ToString("N"),
            RequestedAtUtc = DateTimeOffset.UtcNow,
            Note = note,
            Sender = new RemotePinSenderSnapshot(
                "Sender node",
                "http://sender-app/",
                "http://sender-node/",
                "12D3KooWSender",
                ["/ip4/127.0.0.1/tcp/4001/p2p/12D3KooWSender"]),
            Content = new RemotePinContentSnapshot(
                "/ipfs/bafy-request",
                "bafy-request",
                displayName,
                IsDirectory: true,
                Size: 4096,
                ChildCount: 4)
        };

    private static string CreateTempRoot()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pin-request-ui-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Ignore transient cleanup failures from test temp roots.
        }
    }
}
