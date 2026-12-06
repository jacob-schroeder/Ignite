using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ignite.ModelLibrary;

namespace Ignite.Desktop.Views;

public partial class ModelCard : UserControl
{
    private sealed record Choice(string? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private static readonly Geometry Play = Geometry.Parse("M2,1 L10,6 L2,11 Z");
    private static readonly Geometry Square = Geometry.Parse("M1,1 H10 V10 H1 Z");
    private MainWindow? OwnerWindow => TopLevel.GetTopLevel(this) as MainWindow;
    private LibraryModelEntry? entry;
    private bool updating;
    private bool stopOnClick;

    public ModelCard() => InitializeComponent();

    internal void Update(LibraryModelEntry model, LibraryModelEntry? active)
    {
        entry = model;
        var profile = model.Selected;
        var running = active?.ActiveProfile;
        var pending = running != null && !running.MatchesLaunch(profile);
        var transitioning = active?.Status is "Starting…" or "Stopping…";
        stopOnClick = model.IsActive && !pending;

        FamilyName.Text = model.Family;
        ToolTip.SetTip(FamilyName, model.Family);
        var builds = model.Profiles.Select(p => p.BuildId).Distinct().Count();
        ModelDetail.Text = $"{builds} installed {(builds == 1 ? "build" : "builds")}";
        SetBadge(model.Status);
        BuildName.Text = profile.BuildName;
        EngineName.Text = profile.EngineDisplayName;
        DraftName.Text = profile.DraftMode;

        var choices = model.Profiles.Select(p => new Choice(p.Id, p.Name)).Append(new(null, "Create configuration…")).ToArray();
        updating = true;
        try
        {
            if (Picker.ItemsSource is not Choice[] previous || !previous.SequenceEqual(choices))
                Picker.ItemsSource = choices;
            Picker.SelectedIndex = Array.FindIndex(choices, p => p.Id == profile.Id);
        }
        finally { updating = false; }

        var notice = "";
        if (pending && running != null)
        {
            if (running.Id == profile.Id) notice = "Settings have changed. Restart to apply them.";
            else if (model.IsActive) notice = $"{running.Name} is serving requests.";
            else notice = $"Switching will stop {running.Family} ({running.Name}).";
        }
        DetailNotice.Text = model.Error ?? notice;
        DetailNotice.IsVisible = !string.IsNullOrEmpty(DetailNotice.Text);
        BenchmarkLabel.Text = profile.Benchmark;
        BenchmarkLabel.IsVisible = !string.IsNullOrWhiteSpace(profile.Benchmark);
        Picker.IsEnabled = !model.IsActive || !transitioning;
        var action = stopOnClick ? "Stop" : pending ? model.IsActive ? "Restart" : "Switch and start" : "Start";
        ActionLabel.Text = action;
        ActionIcon.Data = stopOnClick ? Square : Play;
        AutomationProperties.SetName(ActionButton, action);
        ToolTip.SetTip(ActionButton, stopOnClick ? $"Stop {model.Family}" : $"{action} {profile.Name}");
        ActionButton.IsEnabled = active?.Status != "Stopping…" && (!transitioning || stopOnClick);
        StopButton.IsVisible = pending && model.IsActive;
        StopButton.IsEnabled = active?.Status != "Stopping…";
    }

    private void SetBadge(string state)
    {
        Badge.Classes.Set("ready", state == "Ready for Harness");
        Badge.Classes.Set("transitioning", state is "Starting…" or "Stopping…");
        Badge.Classes.Set("failed", state == "Error");
        StateLabel.Text = state;
    }

    private async void ProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (updating || entry == null || Picker.SelectedItem is not Choice choice || OwnerWindow is not { } owner)
            return;
        if (choice.Id != null)
        {
            owner.Controller.Select(entry.Family, choice.Id);
            return;
        }

        var model = entry;
        updating = true;
        Picker.SelectedIndex = model.Profiles.ToList().FindIndex(p => p.Id == model.Selected.Id);
        updating = false;
        await owner.CreateProfileAsync(model);
    }

    private async void Activate(object? sender, RoutedEventArgs e)
    {
        if (entry != null && OwnerWindow is { } owner)
            await owner.PerformAsync(stopOnClick ? owner.Controller.StopAsync : () => owner.Controller.StartAsync(entry.Selected));
    }

    private async void Stop(object? sender, RoutedEventArgs e)
    {
        if (OwnerWindow is { } owner) await owner.PerformAsync(owner.Controller.StopAsync);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Frame.Padding = e.NewSize.Width < 640 ? new Thickness(18, 20) : new Thickness(30, 25, 30, 21);
        FamilyName.FontSize = e.NewSize.Width < 640 ? 22 : 27;
    }
}
