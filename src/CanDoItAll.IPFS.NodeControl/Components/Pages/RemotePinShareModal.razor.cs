using System.Globalization;
using CanDoItAll.Components.BaseLib;
using CanDoItAll.IPFS.NodeControl.Components.Pages.FilesComponents;
using CanDoItAll.IPFS.NodeControl.Models;
using CanDoItAll.IPFS.NodeControl.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace CanDoItAll.IPFS.NodeControl.Components.Pages;

public partial class RemotePinShareModal
{
    [Parameter]
    public NodeExplorerItemSnapshot? TargetItem { get; set; }

    [Parameter]
    public EventCallback OnClosed { get; set; }

    private IReadOnlyList<KnownRemotePinTarget> knownTargets = [];
    private RemotePinReceiverProbeSnapshot? probeSnapshot;
    private string? currentTargetKey;
    private string? errorMessage;
    private string? resultMessage;
    private string? selectedTargetId;
    private string newTargetLabel = string.Empty;
    private string newTargetUrl = string.Empty;
    private string noteText = string.Empty;
    private string? resultRequestId;
    private bool sentLive;
    private bool addingReceiver;
    private bool hasLoadedKnownTargets;
    private bool isBusy;
    private enum ShareStep { Receiver, Review }

    private ShareStep shareStep = ShareStep.Receiver;
    private RemotePinOutgoingSecuritySnapshot outgoingSecurity = new(
        CanCreateRequests: true,
        UsesCompatibilityMode: true,
        EnvelopeVersion: 1,
        Summary: "Compatibility mode",
        Detail: "Requests will be exported as unsigned legacy envelopes and require receiver-side compatibility mode.",
        KeyId: null,
        RequestExpiryMinutes: 15);

    private KnownRemotePinTarget? SelectedTarget
        => knownTargets.FirstOrDefault(target => string.Equals(target.Id, selectedTargetId, StringComparison.Ordinal));

    protected override void OnParametersSet()
    {
        var targetKey = TargetItem is null ? null : $"{TargetItem.Path}|{TargetItem.Target}";
        if (string.Equals(targetKey, currentTargetKey, StringComparison.Ordinal))
        {
            return;
        }

        currentTargetKey = targetKey;
        shareStep = ShareStep.Receiver;
        probeSnapshot = null;
        errorMessage = null;
        resultMessage = null;
        resultRequestId = null;
        sentLive = false;
        addingReceiver = false;
        noteText = string.Empty;
        outgoingSecurity = RemotePinShareService.DescribeOutgoingSecurity();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (TargetItem is null || hasLoadedKnownTargets)
        {
            return;
        }

        knownTargets = await KnownRemotePinTargetBrowserStorage.LoadAsync();
        hasLoadedKnownTargets = true;
        if (SelectedTarget is null && knownTargets.Count > 0)
        {
            selectedTargetId = knownTargets[0].Id;
        }

        await InvokeAsync(StateHasChanged);
    }

    private void SelectTarget(string? targetId) {
        selectedTargetId = targetId;
        errorMessage = null;
    }

    private async Task AddKnownTargetAsync()
    {
        if (isBusy) {
            return;
        }

        errorMessage = null;
        isBusy = true;
        try {
            var normalizedUrl = RemotePinShareService.NormalizeControlAppUrl(newTargetUrl);
            var createdTarget = new KnownRemotePinTarget
            {
                Id = Guid.NewGuid().ToString("N"),
                Label = string.IsNullOrWhiteSpace(newTargetLabel) ? "Remote receiver" : newTargetLabel.Trim(),
                ControlAppUrl = normalizedUrl
            };

            var updatedTargets = knownTargets
                .Where(target => !string.Equals(target.ControlAppUrl, createdTarget.ControlAppUrl, StringComparison.OrdinalIgnoreCase))
                .Append(createdTarget)
                .OrderBy(target => target.Label, StringComparer.OrdinalIgnoreCase)
                .ThenBy(target => target.ControlAppUrl, StringComparer.OrdinalIgnoreCase)
                .ToList();

            await KnownRemotePinTargetBrowserStorage.SaveAsync(updatedTargets);
            knownTargets = updatedTargets;
            selectedTargetId = createdTarget.Id;
            newTargetLabel = string.Empty;
            newTargetUrl = string.Empty;
            addingReceiver = false;
        } catch (Exception ex) {
            errorMessage = ex.Message;
        } finally {
            isBusy = false;
        }
    }

    private async Task BeginProbeAsync() {
        if (isBusy || SelectedTarget is not { } target) {
            return;
        }

        errorMessage = null;
        probeSnapshot = null;
        isBusy = true;
        RemotePinReceiverProbeSnapshot? probe = null;
        try {
            probe = await RemotePinShareService.ProbeAsync(target.ControlAppUrl, CancellationToken.None);
        } catch (Exception ex) {
            errorMessage = ex.Message;
        }

        try {
            if (probe is not { NodeHealthy: true }) {
                errorMessage ??= probe?.DiagnosticMessage ?? "The receiver node is not ready.";
                await RememberProbeFailureAsync(target, errorMessage);
                return;
            }

            await RememberProbeSuccessAsync(target, probe);
            probeSnapshot = probe;
            shareStep = ShareStep.Review;
        } catch (Exception ex) {
            errorMessage = $"{errorMessage} Could not save receiver history in this browser: {ex.Message}".TrimStart();
        } finally {
            isBusy = false;
        }
    }

    private void PrepareOfflineExport() {
        errorMessage = null;
        probeSnapshot = null;
        shareStep = ShareStep.Review;
    }

    private void BackToSelection() {
        errorMessage = null;
        probeSnapshot = null;
        shareStep = ShareStep.Receiver;
    }

    private async Task SendLiveRequestAsync() {
        if (isBusy || resultMessage is not null || TargetItem is null ||
            SelectedTarget is not { } receiver || probeSnapshot is not { NodeHealthy: true }) {
            return;
        }

        if (!EnsureOutgoingRequestsAllowed())
        {
            return;
        }

        errorMessage = null;
        resultMessage = null;
        isBusy = true;

        try
        {
            var envelope = await BuildEnvelopeAsync(TargetItem);
            var stored = await RemotePinShareService.SendAsync(receiver.ControlAppUrl, envelope, CancellationToken.None);
            sentLive = true;
            resultRequestId = stored.Request.RequestId;
            resultMessage = $"{GetEnvelopeModeLabel(envelope)} request delivered to {receiver.Label} for review.";

            NotificationService.Notify(new NotificationMessage
            {
                Severity = NotificationSeverity.Success,
                Summary = "Pin request sent",
                Detail = stored.Request.Content.DisplayName
            });
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            NotificationService.Notify(new NotificationMessage
            {
                Severity = NotificationSeverity.Error,
                Summary = "Pin request failed",
                Detail = ex.Message
            });
        }
        finally
        {
            isBusy = false;
        }
    }

    private async Task ExportOfflineAsync()
    {
        if (isBusy || resultMessage is not null || TargetItem is null) {
            return;
        }

        if (!EnsureOutgoingRequestsAllowed())
        {
            return;
        }

        errorMessage = null;
        resultMessage = null;
        isBusy = true;

        try
        {
            var envelope = await BuildEnvelopeAsync(TargetItem);
            var fileName = BuildExportFileName(TargetItem);
            await JSRuntime.InvokeVoidAsync(
                "filesExplorer.downloadTextFile",
                fileName,
                RemotePinRequestContractSerializer.Serialize(envelope),
                "application/json");

            sentLive = false;
            resultRequestId = envelope.RequestId;
            resultMessage = $"Downloaded {fileName}. The receiver can import it into the pin-request inbox.";

            NotificationService.Notify(new NotificationMessage
            {
                Severity = NotificationSeverity.Info,
                Summary = "Request exported",
                Detail = fileName
            });
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            NotificationService.Notify(new NotificationMessage
            {
                Severity = NotificationSeverity.Error,
                Summary = "Export failed",
                Detail = ex.Message
            });
        }
        finally
        {
            isBusy = false;
        }
    }

    private async Task CloseAsync() {
        if (isBusy) {
            return;
        }

        errorMessage = null;
        resultMessage = null;
        probeSnapshot = null;
        noteText = string.Empty;
        shareStep = ShareStep.Receiver;
        await OnClosed.InvokeAsync();
    }

    private Task<RemotePinRequestEnvelope> BuildEnvelopeAsync(NodeExplorerItemSnapshot targetItem)
        => RemotePinShareService.CreateEnvelopeAsync(
            new RemotePinContentSnapshot(
                targetItem.Path,
                targetItem.Target,
                targetItem.DisplayName,
                targetItem.IsDirectory,
                targetItem.Size,
                targetItem.ChildCount),
            noteText,
            CancellationToken.None);

    private async Task RememberProbeSuccessAsync(KnownRemotePinTarget selectedTarget, RemotePinReceiverProbeSnapshot probe)
    {
        selectedTarget.LastKnownNodeLabel = probe.NodeLabel;
        selectedTarget.LastKnownPeerId = probe.PeerId;
        selectedTarget.LastProbeSucceededAtUtc = DateTimeOffset.UtcNow;
        selectedTarget.LastFailureMessage = null;
        await KnownRemotePinTargetBrowserStorage.SaveAsync(knownTargets);
    }

    private async Task RememberProbeFailureAsync(KnownRemotePinTarget selectedTarget, string message)
    {
        selectedTarget.LastFailureMessage = message;
        await KnownRemotePinTargetBrowserStorage.SaveAsync(knownTargets);
    }

    private bool EnsureOutgoingRequestsAllowed()
    {
        if (outgoingSecurity.CanCreateRequests)
        {
            return true;
        }

        errorMessage = outgoingSecurity.Detail;
        return false;
    }

    private AlertStyle ResolveOutgoingSecurityAlertStyle()
        => outgoingSecurity.CanCreateRequests
            ? outgoingSecurity.UsesCompatibilityMode
                ? AlertStyle.Warning
                : AlertStyle.Success
            : AlertStyle.Danger;

    private static string GetContentSummary(NodeExplorerItemSnapshot targetItem)
    {
        if (targetItem.IsDirectory)
        {
            return $"{targetItem.ChildCount} item{(targetItem.ChildCount == 1 ? string.Empty : "s")} currently visible";
        }

        return FormatSize(targetItem.Size);
    }

    private static string BuildExportFileName(NodeExplorerItemSnapshot targetItem)
    {
        var safeName = string.Join(
            "-",
            (targetItem.DisplayName ?? "pin-request")
                .Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries))
            .Trim();
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "pin-request";
        }

        return $"{safeName}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.remote-pin.json";
    }

    private static string GetEnvelopeModeLabel(RemotePinRequestEnvelope envelope)
        => envelope.Version >= RemotePinRequestSecurityService.SignedEnvelopeVersion
            ? "Signed"
            : "Compatibility";

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes:n0} B";
        }

        var units = new[] { "B", "KB", "MB", "GB", "TB" };
        var size = bytes;
        var unitIndex = 0;
        while (size >= 1024 && unitIndex < units.Length - 1)
        {
            size /= 1024;
            unitIndex++;
        }

        var scaled = bytes / Math.Pow(1024, unitIndex);
        return string.Format(CultureInfo.InvariantCulture, "{0:0.#} {1}", scaled, units[unitIndex]);
    }
}


