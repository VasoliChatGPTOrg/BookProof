using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Shell.Themes;

/// <summary>The looks and the geometry of the window around the documents, and of the session's dialogs.</summary>
public sealed class ShellLayout : Styles
{
    public ShellLayout() => AvaloniaXamlLoader.Load( this );
}
