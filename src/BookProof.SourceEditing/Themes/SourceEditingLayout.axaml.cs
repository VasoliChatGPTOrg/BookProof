using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.SourceEditing.Themes;

/// <summary>The geometry of the dialogs and the code surface SourceEditing owns, and the appearance of its source overview.</summary>
public sealed class SourceEditingLayout : Styles
{
    public SourceEditingLayout() => AvaloniaXamlLoader.Load( this );
}
