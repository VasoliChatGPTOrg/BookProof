using Avalonia.Controls;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void AttachActions()
    {
        StudioAppearance.Load();
        foreach (var (id, controls) in Commands)
            foreach (var control in controls)
            {
                if (control is Button button) button.Click += async (_, _) => await ExecuteAsync(id);
                else if (control is MenuItem menu) menu.Click += async (_, _) => await ExecuteAsync(id);
            }
        GlobalStatus.Text = "Local processing · workspace";
    }

    internal Task ExecuteAsync(string id)
    {
        try
        {
            if (id.StartsWith("theme-", StringComparison.Ordinal))
            {
                var theme = id switch { "theme-light" => AppearancePreference.Light, "theme-dark" => AppearancePreference.Dark, _ => AppearancePreference.System };
                StudioAppearance.Apply(theme);
                GlobalStatus.Text = $"Appearance: {theme} · local processing";
            }
        }
        catch (Exception ex) { GlobalStatus.Text = ex.Message; }
        return Task.CompletedTask;
    }
}
