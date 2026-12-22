using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Review.Themes;

/// <summary>Geometry and styles of the review panels, the comparison dialogs and the control that links two panes.</summary>
public sealed class ReviewLayout : Styles
{
    public ReviewLayout() => AvaloniaXamlLoader.Load( this );
}
