using Vipl.BookProof.Synchronization;

namespace Vipl.BookProof.App.Tests;

/// <summary>What a reader finds again after a visit to another workspace or to the other book (#709).</summary>
public sealed partial class ReadingChecks
{
    // #709 acceptance ("Switching books and workspaces preserves drafts, selection, reading position and panel state"). A reader who had clicked in the text or selected a word and then read on was
    // taken back to that word by the focus that returned to it, in every workspace and in the place that the next one opened with.
    [ AvaloniaTheory( DisplayName = "A visit to any other workspace leaves the page, the selection, the draft and the panels as they were, also when the reader has read on since the last click" ),
        InlineData( "view-design" ), InlineData( "view-code" ), InlineData( "view-split" ) ]
    public void WorkspacesKeepThePlace( string view )
    {
        var studio = OpenLongBooks();
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-edit", view );
        var pane = studio.Views[ BookSide.Revision ];
        if ( view == "view-design" )
        {
            var typed = OpenThirdParagraph( studio );
            studio.KeyTextInput( "draft " );
            Settle( studio );
            Assert.True( typed.IsKeyboardFocusWithin );
        }
        else
        {
            var code = pane.Editors[ "book.xhtml" ];
            code.TextArea.Focus();
            code.Document.Insert( code.Text.IndexOf( "Paragraph 30 ", StringComparison.Ordinal ), "draft " );
            code.Select( code.Text.IndexOf( "Paragraph 30 ", StringComparison.Ordinal ), "Paragraph".Length );
        }

        Settle( studio );
        ReadOn( studio, .4 );
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        var selection = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection;
        Assert.True( draft.Contains( "draft ", StringComparison.Ordinal ) && selection is not null );
        var panels = Panels( studio );

        // Code and Design of a split view stand at the same paragraph, and the first visit may move the one that follows inside it.
        ( int? Block, double Share )? design = pane.DesignScroll is null ? null : DesignPlace( studio, BookSide.Revision );
        var line = pane.Editors.GetValueOrDefault( "book.xhtml" )?.VerticalOffset;

        // Design visits them all. Code and the split view visit the three kinds of rebuild: two books, one book for reading and the print preview.
        var visits = view == "view-design" ? StudioWorkspaces.Definitions.Select( command => command.Id ).Where( id => id != "workspace-edit" ) : [ "workspace-compare", "workspace-reading", "workspace-print" ];
        foreach ( var workspace in visits )
        {
            Execute( studio, workspace );
            Settle( studio );
            if ( studio.Views[ BookSide.Revision ].DesignScroll is { Extent.Height: > 0 } && design is not null )
            {
                Assert.True( DesignPlace( studio, BookSide.Revision ).Block == design.Value.Block, $"{workspace} opened at {DesignPlace( studio, BookSide.Revision )} and not at {design}" );
            }

            Execute( studio, "workspace-edit" );
            Settle( studio );
            pane = studio.Views[ BookSide.Revision ];
            if ( design is { } place )
            {
                var found = DesignPlace( studio, BookSide.Revision );
                Assert.True( view == "view-split" ? found.Block == place.Block : found == place, $"Design stands at {found} and not at {place} after {workspace}" );
            }

            if ( line is { } offset )
            {
                Assert.True( Math.Abs( pane.Editors[ "book.xhtml" ].VerticalOffset - offset ) < 1, $"Code stands at {pane.Editors[ "book.xhtml" ].VerticalOffset} and not at {offset} after {workspace}" );
            }

            Assert.Equal( draft, studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft );
            Assert.Equal( selection, studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection );
            Assert.Equal( panels, Panels( studio ) );
        }

        CloseFollowingBook( studio );
    }

    // #709 acceptance, as above: the books of the tab strip.
    [ AvaloniaFact( DisplayName = "A change to the other book in the tab strip leaves both books at their pages" ) ]
    public void BookTabsKeepThePlaces()
    {
        var studio = OpenLongBooks();
        Execute( studio, "workspace-compare", "view-design", SyncCommands.Manual );
        ShowBook( BookSide.Original );
        ReadOn( studio, .7 );
        var original = DesignPlace( studio, BookSide.Original );
        ShowBook( BookSide.Revision );
        ReadOn( studio, .2 );
        var revision = DesignPlace( studio, BookSide.Revision );
        Assert.NotEqual( original, revision );
        for ( var visit = 0; visit < 2; visit ++ )
        {
            ShowBook( BookSide.Original );
            Assert.Equal( original, DesignPlace( studio, BookSide.Original ) );
            ShowBook( BookSide.Revision );
            Assert.Equal( revision, DesignPlace( studio, BookSide.Revision ) );
        }

        CloseFollowingBook( studio );
        return;

        void ShowBook( BookSide side )
        {
            studio.BookTabs.SelectedItem = studio.BookTabs.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, side ) );
            Settle( studio );
            Assert.Equal( side, studio.State.ActiveSide );
        }
    }

    // #709 acceptance, as above. The page stays with the reader while the selection is the same, so a step of the history has to show its change by itself: the undo of a format in Design and every
    // undo in Code used to change the draft somewhere out of sight.
    [ AvaloniaTheory( DisplayName = "Undo and Redo show the change that the reader has scrolled away from, and leave the page alone when it is in sight" ),
        InlineData( "view-design", false ), InlineData( "view-design", true ), InlineData( "view-code", true ), InlineData( "view-split", true ) ]
    public void HistoryShowsItsChange( string view, bool format )
    {
        var studio = OpenLongBooks();
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-edit", view );
        if ( view == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.TextArea.Focus();
            code.Select( code.Text.IndexOf( "Paragraph 3 ", StringComparison.Ordinal ), "Paragraph".Length );
        }
        else
        {
            var editor = OpenThirdParagraph( studio );
            editor.SelectionStart = 0;
            editor.SelectionEnd = "Paragraph".Length;
        }

        Settle( studio );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        if ( format )
        {
            Execute( studio, "bold" );
        }
        else
        {
            studio.KeyTextInput( "Chapter" );
        }

        Settle( studio );
        var edited = buffer.Draft;
        Assert.NotEqual( source, edited );
        foreach ( var ( step, expected ) in new[] { ( "undo", source ), ( "redo", edited ) } )
        {
            ReadOn( studio, .4 );
            Assert.False( ShowsChange(), "The test did not scroll away from the change" );
            Execute( studio, step );
            Settle( studio );
            Assert.True( buffer.Draft == expected && ShowsChange(), $"{step} left the reader at {Place()}" );
        }

        // The change stands in sight now, so the next step moves nothing.
        var place = Place();
        Execute( studio, "undo" );
        Settle( studio );
        Assert.True( buffer.Draft == source && Place() == place, $"Undo moved the page from {place} to {Place()}" );
        CloseFollowingBook( studio );
        return;

        bool ShowsChange()
        {
            var pane = studio.Views[ BookSide.Revision ];
            var design = pane.DesignScroll is null || DesignPlace( studio, BookSide.Revision ).Block <= 2;
            return design && ( !pane.Editors.TryGetValue( "book.xhtml", out var code ) || code.VerticalOffset < code.TextArea.TextView.DefaultLineHeight * 3 );
        }

        string Place()
        {
            var pane = studio.Views[ BookSide.Revision ];
            return $"{( pane.DesignScroll is null ? "" : DesignPlace( studio, BookSide.Revision ) )} {pane.Editors.GetValueOrDefault( "book.xhtml" )?.VerticalOffset:0}";
        }
    }

    /// <summary>A click opens the third paragraph of Design for typing.</summary>
    private static TextBox OpenThirdParagraph( StudioWindow studio )
    {
        var third = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( block => block.Key == ( "book.xhtml", 2 ) ).Value;
        ClickAt( studio, third.TranslatePoint( new( 60, 14 ), studio )!.Value );
        return third.Editor;
    }

    private StudioWindow OpenLongBooks()
    {
        Book[] books = [ LinkBook(), LinkBook() ];
        foreach ( var book in books )
        {
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", Chapter( Paragraphs( "first", 1, 60 ) ).Replace( "</p>", "</p>\n", StringComparison.Ordinal ) ) );
        }

        return OpenBooks( books[ 0 ], books[ 1 ] );
    }

    /// <summary>Turns the page of the active book without a click in its text, in Design and in Code.</summary>
    private static void ReadOn( StudioWindow studio, double share )
    {
        var pane = studio.Views[ studio.State.ActiveSide ];
        if ( pane.DesignScroll is { } scroll )
        {
            scroll.Offset = scroll.Offset.WithY( Math.Round( scroll.Extent.Height * share ) );
            Settle( studio );
        }

        if ( !pane.Editors.TryGetValue( "book.xhtml", out var code ) )
            return;
        code.ScrollToLine( 55 );
        Settle( studio );
    }

    private static ( int? Block, double Share ) DesignPlace( StudioWindow studio, BookSide side )
    {
        var pane = studio.Views[ side ];
        var place = pane.DesignFlow!.ReadPosition( pane.DesignScroll!.Offset.Y, pane.DesignBlocks );
        return ( place?.Location.BlockIndex, Math.Round( place?.Fraction ?? 0, 2 ) );
    }

    private static string Panels( StudioWindow studio ) => string.Join( ' ', new Control[] { studio.LeftHost, studio.InspectorHost, studio.BottomHost }.Select( host => host.IsVisible ? $"{host.Bounds.Size}" : "hidden" ) );
}
