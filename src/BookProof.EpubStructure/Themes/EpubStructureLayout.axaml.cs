using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.EpubStructure.Themes;

/// <summary>The geometry of the dialogs and the element path EpubStructure owns.</summary>
public sealed class EpubStructureLayout : Styles
{
    public EpubStructureLayout() => AvaloniaXamlLoader.Load( this );
}
