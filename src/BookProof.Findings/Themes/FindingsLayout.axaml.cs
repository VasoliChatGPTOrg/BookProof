using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Findings.Themes;

/// <summary>Geometry and styles of the findings table, the Problems panel and the validation dialogs.</summary>
public sealed class FindingsLayout : Styles
{
    public FindingsLayout() => AvaloniaXamlLoader.Load( this );
}
