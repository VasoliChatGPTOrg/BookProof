using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.SourceEditing.Themes;

/// <summary>The geometry of the dialogs SourceEditing owns.</summary>
public sealed class SourceEditingLayout : Styles
{
    public SourceEditingLayout() => AvaloniaXamlLoader.Load( this );
}
