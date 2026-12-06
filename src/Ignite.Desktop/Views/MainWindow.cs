using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ignite.Desktop.Startup;
using Ignite.ModelLibrary;

namespace Ignite.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly ModelLibraryController launcher = new(action => Dispatcher.UIThread.Post(action), Program.CreateModelHostStartInfo);
    internal ModelLibraryController Controller => launcher;
    private readonly Dictionary<string, ModelCard> cards = new(StringComparer.Ordinal);
    private bool closing, canClose;

    public MainWindow()
    {
        InitializeComponent();
        Connections.Feedback += ShowMessage;
        launcher.Changed += Refresh;
        Opened += async (_, _) => await PerformAsync(launcher.InitializeAsync);
        SizeChanged += (_, e) =>
        {
            var compact = e.NewSize.Width < 760;
            Body.Margin = compact ? new Thickness(21,26,21,25) : new Thickness(58,38,58,36);
            LibraryTitle.FontSize = compact ? 40 : 52;
        };
        Refresh();
    }

    private void Refresh()
    {
        if (closing) return;
        var models = launcher.Models;
        var names = models.Select(m => m.Family).ToHashSet(StringComparer.Ordinal);
        foreach (var family in cards.Keys.Where(name => !names.Contains(name)).ToList())
        {
            Cards.Children.Remove(cards[family]);
            cards.Remove(family);
        }

        var active = models.FirstOrDefault(m => m.IsActive);
        for (var i = 0; i < models.Count; i++)
        {
            var model = models[i];
            if (!cards.TryGetValue(model.Family, out var card))
            {
                card = new ModelCard();
                cards.Add(model.Family, card);
                Cards.Children.Insert(i, card);
            }
            else if (Cards.Children.IndexOf(card) != i)
            {
                Cards.Children.Remove(card);
                Cards.Children.Insert(i, card);
            }
            card.Update(model, active);
        }

        CountLabel.Text = launcher.IsScanning ? "Scanning model library…" : $"{models.Count} installed {(models.Count == 1 ? "model" : "models")}";
        RefreshButton.IsEnabled = !launcher.IsScanning;
        EmptyPanel.IsVisible = models.Count == 0;
        EmptyTitle.Text = launcher.IsScanning ? "Scanning model stores…" : "No models found";
        EmptyDetail.Text = launcher.IsScanning ? "Checking local model files." : "Add a model folder or rescan after a download finishes.";
        ShowMessage(launcher.Message);
    }

    private void ShowMessage(string? message)
    {
        MessageLabel.Text = message;
        MessageLabel.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    internal async Task PerformAsync(Func<Task> operation)
    {
        try { await operation(); }
        catch (Exception ex) when (!closing) { ShowMessage(ex.Message); }
        catch (OperationCanceledException) when (closing) { }
    }

    internal Task CreateProfileAsync(LibraryModelEntry model) =>
        PerformAsync(() => new ConfigurationDialog(model, launcher).ShowDialog(this));

    private async void ChooseFolder(object? sender, RoutedEventArgs e)
    {
        await PerformAsync(async () =>
        {
            var selected = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Add model folder", AllowMultiple = false
            });
            using var folder = selected.FirstOrDefault();
            if (folder == null) return;
            var path = folder.TryGetLocalPath() ?? throw new IOException("Choose a folder on a local or mounted drive.");
            await launcher.AddFolderAsync(path);
        });
    }

    private async void Rescan(object? sender, RoutedEventArgs e) => await PerformAsync(launcher.RescanAsync);

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (canClose || e.Cancel) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        IsEnabled = false;
        launcher.Changed -= Refresh;
        Dispatcher.UIThread.Post(FinishClose);
    }

    private async void FinishClose()
    {
        try
        {
            await launcher.DisposeAsync();
            canClose = true;
            Close();
        }
        catch (Exception ex)
        {
            closing = false;
            IsEnabled = true;
            launcher.Changed += Refresh;
            ShowMessage($"Could not close Ignite. {ex.Message}");
        }
    }
}
