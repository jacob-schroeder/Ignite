using Avalonia.Controls;
using Avalonia.Interactivity;
using Ignite.ModelLibrary;

namespace Ignite.Desktop.Views;

public partial class ConfigurationDialog : Window
{
    private readonly LibraryModelEntry? model;
    private readonly ModelLibraryController? launcher;

    public ConfigurationDialog() => InitializeComponent();

    public ConfigurationDialog(LibraryModelEntry model, ModelLibraryController launcher) : this()
    {
        this.model = model;
        this.launcher = launcher;
        BasePicker.ItemsSource = model.Profiles.Select(p => p.Name).ToArray();
        BasePicker.SelectedIndex = model.Profiles.ToList().FindIndex(p => p.Id == model.Selected.Id);
        Opened += (_, _) => NameBox.Focus();
    }

    private void BaseChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (model == null || BasePicker.SelectedIndex < 0) return;
        var profile = model.Profiles[BasePicker.SelectedIndex];
        ContextBox.Text = profile.ContextSize > 0 ? profile.ContextSize.ToString() : "";
        DraftToggle.IsEnabled = !string.IsNullOrWhiteSpace(profile.DraftPath) && !(profile.Prepared && profile.Format == "GGUF");
        DraftToggle.IsChecked = DraftToggle.IsEnabled && profile.UseDraft;
        CacheToggle.IsChecked = profile.PersistentCache;
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();

    private async void Save(object? sender, RoutedEventArgs e)
    {
        if (model == null || launcher == null) return;
        var name = NameBox.Text?.Trim();
        var context = 0;
        if (string.IsNullOrWhiteSpace(name) || model.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            ShowError("Enter a unique configuration name.");
            return;
        }
        if (!string.IsNullOrWhiteSpace(ContextBox.Text) &&
            (!int.TryParse(ContextBox.Text, out context) || context < 1))
        {
            ShowError("Enter a positive token count or leave the context size empty.");
            return;
        }
        if (BasePicker.SelectedIndex < 0) return;
        CreateButton.IsEnabled = false;
        try
        {
            await launcher.CreateAsync(model.Profiles[BasePicker.SelectedIndex], name, context, DraftToggle.IsChecked == true, CacheToggle.IsChecked == true);
            Close();
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally { CreateButton.IsEnabled = true; }
    }

    private void ShowError(string message)
    {
        Feedback.IsVisible = true;
        Feedback.Text = message;
    }
}
