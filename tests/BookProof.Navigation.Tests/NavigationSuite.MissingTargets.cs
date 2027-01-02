using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;
using NavigationRules = Vipl.BookProof.Navigation.ContentsNavigation;

namespace Vipl.BookProof.Navigation.Tests;

// #729 ("report missing targets without losing edits"): an entry whose file the book does not have was left out without a word, and one whose element is missing opened the beginning of its
// document without saying why.
public sealed partial class NavigationSuite
{
    private const string LostFile = "<li><a href='lost.xhtml#part'>Lost file</a></li>";
    private const string LostPlace = "<li><a href='c.xhtml#gone'>Lost place</a></li>";

    // #365 takes the contents from the headings when the table of contents does not lead into the book, and an address or a path outside the book is no file that it misses.
    [ Fact( DisplayName = "The contents list an entry whose file is missing in its place, and contents that lead to no document at all give way to the headings" ) ]
    public async Task ListsMissingFiles()
    {
        const string broken = "<li><a href='gone.xhtml'>Gone</a></li><li><a href='https://example.org/a.xhtml'>Site</a></li><li><a href='../../out.xhtml'>Outside</a></li>";
        var book = await ContentsBook( ContentsNavigation.Replace( "toc-list\">", "toc-list\">" + broken, StringComparison.Ordinal ) );
        var entries = BookContents.Read( book );
        Assert.Equal( [ "Gone", "First chapter", "Detail", "Second chapter" ], entries.Select( entry => entry.Label ) );
        Assert.Equal( "gone.xhtml", entries[ 0 ].Path );

        var nowhere = await ContentsBook( "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body><nav epub:type='toc'><ol>" + broken + "</ol></nav></body></html>" );
        Assert.False( BookContents.Listed( nowhere ) );
        Assert.Equal( "A", BookContents.Read( nowhere )[ 0 ].Label );
    }

    [ Fact( DisplayName = "An entry is missing its target when the book has no such file or the file no such identifier, and a data attribute is no identifier" ) ]
    public void FindsMissingTargets()
    {
        ContentsEntry[] entries = [ new( "File", "gone.xhtml", null, 0 ),
            new( "Part of it", "gone.xhtml", "a", 1 ),
            new( "Chapter", "a.xhtml", null, 0 ),
            new( "Place", "a.xhtml", "place", 1 ),
            new( "Data", "a.xhtml", "data", 1 ) ];
        Assert.Equal( [ 0, 1, 4 ], NavigationRules.MissingTargets( entries, path => path == "a.xhtml" ? "<p id='place' data-id='data'>A</p>" : null ).Order() );
    }

    [ AvaloniaFact( DisplayName = "Going to an entry without a target says what is missing, a missing file keeps the reader in place, and a refused jump says nothing more" ) ]
    public async Task ReportsMissingTargets()
    {
        var session = await LeveledSession( LostFile + LostPlace );
        using BookView view = new( session );
        List<string> reports = [];
        ReadingHistory history = new( view );
        ReadingContents contents = new( view, history, reports.Add );
        view.ReadAt( "a.xhtml", "Second part" );
        contents.Refresh();
        Assert.Equal( [ false, false, false, false, true, true ], contents.Targets.Select( target => contents.Row( target.Index, true ).Missing ) );

        await contents.GoAsync( contents.Targets[ 4 ] );
        Assert.Equal( [ Missing( "Lost file", "lost.xhtml#part" ) ], reports );
        Assert.Empty( view.Opened );
        Assert.Equal( 3, contents.Current );
        Assert.NotNull( history.Unavailable( true ) );

        await contents.GoAsync( contents.Targets[ 5 ] );
        Assert.Equal( Missing( "Lost place", "c.xhtml#gone" ), reports[ ^ 1 ] );
        Assert.Equal( ( "c.xhtml", 5 ), ( session.Workspace.ActivePath, contents.Current ) );

        // A jump that does not arrive has its own message.
        view.Arrival = _ => Task.FromResult( false );
        await contents.GoAsync( contents.Targets[ 5 ] );
        view.Arrival = _ => Task.FromResult( true );
        await contents.GoAsync( contents.Targets[ 1 ] );
        Assert.Equal( 2, reports.Count );
        return;

        static string Missing( string label, string target ) => ControlsText.Format( ControlsText.TwoPartDetail, ControlsText.Format( NavigationText.ContentsMissingAnchor, label ), target );
    }

    // #436 ("scroll/keyboard/touch"): the mark goes back to the reading place, so the next arrow key would reach the same missing entry again.
    [ AvaloniaFact( DisplayName = "The arrow keys go past an entry whose file is missing in both directions" ) ]
    public async Task KeysPassMissingFiles()
    {
        using ContentsProbe probe = new( await LeveledSession( LostFile + "<li><a href='c.xhtml'>Two</a></li>" ), "Second part" );
        var list = probe.List.List;
        probe.List.FocusEntry();
        Assert.Equal( 3, list.SelectedIndex );
        await probe.PressAsync( Key.Down );
        Assert.True( list is { SelectedIndex: 4, IsKeyboardFocusWithin: true } && probe.Contents.Current == 3 && probe.View.Opened.Count == 0 );
        await probe.PressAsync( Key.Down );
        Assert.True( list.SelectedIndex == 5 && probe.Contents.Current == 5 );
        await probe.PressAsync( Key.Up, Key.Up );
        Assert.True( list.SelectedIndex == 3 && probe.Contents.Current == 3 );
    }
}
