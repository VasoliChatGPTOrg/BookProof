using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.UI.Themes;

/// <summary>The looks of a control's state, which the host adds after the styles of the modules.</summary>
public sealed class StudioStates : Styles
{
    public StudioStates() => AvaloniaXamlLoader.Load( this );
}
