using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Shell.Themes;

/// <summary>Geometry of the session history and pending drafts dialogs.</summary>
public sealed class ShellLayout : Styles
{
    public ShellLayout() => AvaloniaXamlLoader.Load( this );
}
