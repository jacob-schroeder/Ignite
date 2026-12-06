using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Ignite.ModelHosting.Harnesses;

namespace Ignite.Desktop.Views;

public partial class ConnectionDetails : UserControl
{
    internal event Action<string>? Feedback;
    private CancellationTokenSource? setupRequest;

    public ConnectionDetails()
    {
        InitializeComponent();
        Address.Text = HarnessEndpoint.BaseUrl;
        AliasLabel.Text = HarnessEndpoint.Alias;
    }

    private async Task CopyAsync(string value, string label, bool inSetup = false)
    {
        string message;
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.TryGetClipboard(ClipboardType.Default)
                ?? throw new IOException("The clipboard is unavailable.");
            await clipboard.SetTextAsync(value);
            message = label + " copied.";
        }
        catch (Exception ex) { message = ex.Message; }

        if (inSetup) ShowSetupFeedback(message);
        else Feedback?.Invoke(message);
    }

    private async void CopyAddress(object? sender, RoutedEventArgs e) => await CopyAsync(HarnessEndpoint.BaseUrl, "Base URL");
    private async void CopyAlias(object? sender, RoutedEventArgs e) => await CopyAsync(HarnessEndpoint.Alias, "Served model");
    private void SetupOpened(object? sender, EventArgs e) => SetupFeedback.IsVisible = false;
    private void SetupClosed(object? sender, EventArgs e) => setupRequest?.Cancel();

    private void ShowSetupFeedback(string message)
    {
        SetupFeedback.Text = message;
        SetupFeedback.IsVisible = true;
    }

    private async void CopyCodexSetup(object? sender, RoutedEventArgs e) =>
        await CopyAsync(HarnessSetup.Codex, "Codex profile", inSetup: true);
    private async void CopyDeepSeekSetup(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not MainWindow owner) return;
        setupRequest?.Cancel();
        using var request = new CancellationTokenSource();
        setupRequest = request;
        try
        {
            var provider = await owner.Controller.GetDeepSeekSetupAsync(request.Token);
            request.Token.ThrowIfCancellationRequested();
            await CopyAsync(provider, "DeepSeek provider", inSetup: true);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) { ShowSetupFeedback(ex.Message); }
        finally { if (setupRequest == request) setupRequest = null; }
    }
}
