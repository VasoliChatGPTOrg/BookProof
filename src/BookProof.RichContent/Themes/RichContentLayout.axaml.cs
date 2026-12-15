using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.RichContent.Themes;

/// <summary>The geometry of the dialogs RichContent owns.</summary>
public sealed class RichContentLayout : Styles
{
    public RichContentLayout() => AvaloniaXamlLoader.Load( this );
}
