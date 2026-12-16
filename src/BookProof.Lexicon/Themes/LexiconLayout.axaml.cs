using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Lexicon.Themes;

/// <summary>Geometry shared by the reading and editing dictionary lookup.</summary>
public sealed class LexiconLayout : Styles
{
    public LexiconLayout() => AvaloniaXamlLoader.Load( this );
}
