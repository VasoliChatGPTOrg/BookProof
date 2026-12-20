using Avalonia.Controls.Primitives;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Commands;

/// <summary>Hosts the navigation palette and forwards keys raised anywhere in the dialog, including the window itself.</summary>
internal sealed class CommandPaletteWindow : DialogViewWindow
{
    private readonly SearchPalette _palette;

    internal CommandPaletteWindow( Func<string, IReadOnlyList<CommandMatch>> commands, PlaceSearch? places = null, SearchCategory category = SearchCategory.Actions, ImmutableArray<SearchCategory> categories = default )
        : this( new SearchPalette( commands, places, category, categories ) )
    {
    }

    private CommandPaletteWindow( SearchPalette palette )
        : base( palette )
    {
        _palette = palette;
        KeyDown += ( _, e ) => palette.HandleKeyDown( e );
    }

    internal TextBox Query => _palette.Query;

    internal ListBox Results => _palette.Results;

    internal TabStrip? Categories => _palette.Categories;

    internal SearchCategory Category => _palette.Category;

    internal Task SearchTask => _palette.SearchTask;
}
