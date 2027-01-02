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
            code.Document.Insert( code.Text.IndexOf( "Paragraph 30 ", StringComparison.Ordinal ), "draft " );
            SelectInCode( studio, "Paragraph 30 " );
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
        SelectBookTab( studio, BookSide.Original );
        ReadOn( studio, .7 );
        var original = DesignPlace( studio, BookSide.Original );
        SelectBookTab( studio, BookSide.Revision );
        ReadOn( studio, .2 );
        var revision = DesignPlace( studio, BookSide.Revision );
        Assert.NotEqual( original, revision );
        for ( var visit = 0; visit < 2; visit ++ )
        {
            SelectBookTab( studio, BookSide.Original );
            Assert.Equal( original, DesignPlace( studio, BookSide.Original ) );
            SelectBookTab( studio, BookSide.Revision );
            Assert.Equal( revision, DesignPlace( studio, BookSide.Revision ) );
        }

        CloseFollowingBook( studio );
    }

    // #727. Identical chapter paths on the two sides must never share an editor, a draft or a split position.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Book tabs keep independent files, drafts and split views over two workspace round trips" ) ]
    public void BookTabsKeepIndependentDrafts()
    {
        var studio = OpenLongBooks();
        ResizeStudio( studio, 1440 );
        const string first = "book.xhtml";
        const string second = "second.xhtml";
        const BookSide revision = BookSide.Revision;
        const BookSide original = BookSide.Original;
        Execute( studio, "workspace-compare", SyncCommands.Manual );
        var state = studio.State;
        var originalBook = studio.Session.Project.Before!;
        var untouched = originalBook.GetDocumentSource( first );
        state.ViewFor( original, first ).SplitRatio = .35;
        state.ViewFor( revision, first ).SplitRatio = .65;
        SelectBookTab( studio, original );
        Execute( studio, "view-split" );
        ReadOn( studio, .2 );
        var originalPlace = DesignPlace( studio, original ).Block;

        SelectBookTab( studio, revision );
        ShowChapter( studio, second );
        var other = studio.Session.Open( revision, second );
        var otherText = other.Draft;
        ShowChapter( studio, first );
        // ReadOn moves the two scrollbars independently. Manual comparison only unlinks the
        // books, so unlink the revision's two renderers before asking them to remember different places.
        Execute( studio, "view-split", "split-scroll-link" );
        Assert.False( state.IsSplitScrollLinked( revision ) );
        Assert.True( state.IsSplitScrollLinked( original ) );
        var editor = studio.Views[ revision ].Editors[ first ];
        editor.Document.Insert( editor.Text.IndexOf( "Paragraph 30 ", StringComparison.Ordinal ), "revision draft " );
        SelectInCode( studio, "Paragraph 30 " );
        Settle( studio );
        ReadOn( studio, .4 );
        var edited = studio.Session.Open( revision, first ).Draft;
        var selection = state.ViewFor( revision, first ).Selection;
        var revisionPlace = DesignPlace( studio, revision ).Block;
        var codePlace = editor.VerticalOffset;
        Assert.NotNull( selection );
        Assert.Contains( "revision draft ", edited, StringComparison.Ordinal );
        Assert.NotEqual( originalPlace, revisionPlace );

        for ( var visit = 0; visit < 2; visit ++ )
        {
            Execute( studio, "workspace-edit" );
            Settle( studio );
            Execute( studio, "workspace-compare" );
            Settle( studio );
            SelectBookTab( studio, original );
            Assert.Equal( originalPlace, DesignPlace( studio, original ).Block );
            Assert.Equal( .35, state.ViewFor( original, first ).SplitRatio, 2 );
            Assert.Same( originalBook, studio.Session.Project.Before );
            Assert.Equal( untouched, originalBook.GetDocumentSource( first ) );
            SelectBookTab( studio, revision );
            Assert.Equal( first, state.ActivePath );
            Assert.False( state.IsSplitScrollLinked( revision ) );
            Assert.Equal( revisionPlace, DesignPlace( studio, revision ).Block );
            Assert.InRange( Math.Abs( studio.Views[ revision ].Editors[ first ].VerticalOffset - codePlace ), 0, 2 );
            Assert.Equal( .65, state.ViewFor( revision, first ).SplitRatio, 2 );
            Assert.Equal( selection, state.ViewFor( revision, first ).Selection );
            Assert.Equal( edited, studio.Views[ revision ].Editors[ first ].Text );
            Assert.Same( other, studio.Session.Open( revision, second ) );
            Assert.Equal( otherText, other.Draft );
            ShowChapter( studio, second );
            SelectBookTab( studio, original );
            Assert.Equal( first, state.ActivePath );
            SelectBookTab( studio, revision );
            Assert.Equal( second, state.ActivePath );
            ShowChapter( studio, first );
        }
        SaveCapture( studio, "win19-727-restored-split-views.png" );
        CloseFollowingBook( studio );
    }

    // #732. The same chapter path on the original must not hide an invalid revision or replace its last valid preview.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "An unclosed paragraph survives a book change and Undo restores the last valid revision" ) ]
    public void RecoverInvalidParagraphAfterSwitchingBooks()
    {
        var studio = OpenLongBooks();
        const string path = "book.xhtml";
        var original = studio.Session.Project.Before!;
        var untouched = Snapshot( original );
        Execute( studio, "workspace-compare", SyncCommands.Manual );
        SelectBookTab( studio, BookSide.Revision );
        Execute( studio, "view-split" );
        var code = studio.Views[ BookSide.Revision ].Editors[ path ];
        var buffer = studio.Session.Open( BookSide.Revision, path );
        code.Document.Insert( code.Text.IndexOf( "Paragraph 30 ", StringComparison.Ordinal ), "Измена " );
        Settle( studio );
        var valid = buffer.Draft;
        const string closingTag = "</p>";
        var offset = valid.IndexOf( closingTag, valid.IndexOf( "Измена", StringComparison.Ordinal ), StringComparison.Ordinal );
        code.Document.Remove( offset, closingTag.Length );
        Settle( studio );
        var broken = valid.Remove( offset, closingTag.Length );
        Assert.Equal( broken, buffer.Draft );
        Assert.Equal( valid, buffer.ValidPreview );
        Assert.True( buffer.Diagnostic is { Line: > 1, Message.Length: > 0 } );
        SelectBookTab( studio, BookSide.Original );
        var refusal = studio.SearchCommandsFor( "export" ).Single( match => match.Id == "export" ).DisabledReason;
        Assert.Contains( path, refusal, StringComparison.Ordinal );
        SelectBookTab( studio, BookSide.Revision );
        Assert.Equal( broken, studio.Views[ BookSide.Revision ].Editors[ path ].Text );
        Assert.Equal( valid, buffer.ValidPreview );
        SaveCapture( studio, "win19-732-invalid-draft-preview.png" );
        Execute( studio, "undo" );
        Settle( studio );
        Assert.Equal( valid, buffer.Draft );
        Assert.Null( buffer.Diagnostic );
        Assert.Null( buffer.Error );
        Assert.True( Preserved( original, untouched ) );
    }

    private static void SelectBookTab( StudioWindow studio, BookSide side )
    {
        studio.BookTabs.SelectedItem = studio.BookTabs.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, side ) );
        Settle( studio );
        Assert.Equal( side, studio.State.ActiveSide );
    }

    // #709 acceptance, as above: the chapters of a book, each with its own view. The focus that returned to the click of a chapter took the page back there as well.
    [ AvaloniaTheory( DisplayName = "A visit to another chapter leaves the page and the view of both chapters as they were" ),
        InlineData( "view-design" ), InlineData( "view-code" ), InlineData( "view-split" ) ]
    public void ChapterTabsKeepThePlaces( string view )
    {
        var studio = OpenLongChapters();
        Execute( studio, view );
        ShowChapter( studio, "second.xhtml" );
        Execute( studio, view );
        var second = EditAndReadOn( .5 );
        ShowChapter( studio, "book.xhtml" );
        var first = EditAndReadOn( .3 );
        Assert.NotEqual( first, second );
        for ( var visit = 0; visit < 2; visit ++ )
        {
            ShowChapter( studio, "second.xhtml" );
            Assert.Equal( second, Place() );
            ShowChapter( studio, "book.xhtml" );
            Assert.Equal( first, Place() );
        }

        CloseFollowingBook( studio );
        return;

        string EditAndReadOn( double share )
        {
            if ( studio.Views[ BookSide.Revision ].DesignScroll is null )
            {
                SelectInCode( studio, "Paragraph 3 " );
            }
            else
            {
                OpenThirdParagraph( studio );
            }

            Settle( studio );
            ReadOn( studio, share );
            return Place();
        }

        // Code follows Design to a line, and a view that is built again may end a few pixels beside it.
        string Place() => $"{studio.State.ActivePath} {studio.State.Editor} " + ( studio.Views[ BookSide.Revision ].DesignScroll is null
            ? $"{studio.Views[ BookSide.Revision ].Editors[ studio.State.ActivePath! ].VerticalOffset:0}" : $"{DesignPlace( studio, BookSide.Revision )}" );
    }

    // Found with the check above (#709). The wheel and a click activated the chapter of the last reading, which another chapter had taken the place of, so commands went to a chapter that was not on
    // the screen, and that chapter lost its split view.
    [ AvaloniaFact( DisplayName = "The first turn of the wheel in a chapter that has just been opened leaves it active and the view of the last chapter alone" ) ]
    public void WheelStaysInItsChapter()
    {
        var studio = OpenLongChapters();
        Execute( studio, "view-split" );
        ReadOn( studio, .5 );
        ShowChapter( studio, "second.xhtml" );
        var design = studio.Views[ BookSide.Revision ].DesignScroll!;
        studio.MouseWheel( design.TranslatePoint( new( 60, 60 ), studio )!.Value, new( 0, - 1 ) );
        Assert.Equal( "second.xhtml", studio.State.ActivePath );
        Settle( studio );
        Assert.True( studio.State is { ActivePath: "second.xhtml", Editor: EditorView.Design } );
        ShowChapter( studio, "book.xhtml" );
        Assert.Equal( EditorView.Split, studio.State.Editor );
        CloseFollowingBook( studio );
    }

    // Found with the checks above (#709). The whole book went on showing the chapter that had been read last, so the choice of a tab changed nothing on the screen.
    [ AvaloniaTheory( DisplayName = "The tab of a chapter brings it to the screen in the whole book, at the place where it was read last" ),
        InlineData( "view-design" ), InlineData( "view-code" ), InlineData( "view-split" ) ]
    public void ChapterTabsMoveTheWholeBook( string view )
    {
        var studio = OpenLongChapters();
        Execute( studio, "entire-epub", view );
        var pane = studio.Views[ BookSide.Revision ];
        SelectTab( "second.xhtml" );

        // Each chapter has its own view, and the whole book takes that of the active one.
        Execute( studio, view );
        Settle( studio );
        Assert.Equal( "second.xhtml", Shown() );
        var second = ReadFurther();
        SelectTab( "book.xhtml" );
        Assert.Equal( "book.xhtml", Shown() );
        var first = ReadFurther();
        SelectTab( "second.xhtml" );
        Assert.Equal( second, Offset(), 1d );
        SelectTab( "book.xhtml" );
        Assert.Equal( first, Offset(), 1d );
        Execute( studio, "next-document-tab" );
        Settle( studio );
        Assert.Equal( second, Offset(), 1d );
        Execute( studio, "close-document" );
        Settle( studio );
        Assert.Equal( first, Offset(), 1d );
        CloseFollowingBook( studio );
        return;

        void SelectTab( string path )
        {
            studio.DocumentTabs.SelectedItem = studio.DocumentTabs.Items.OfType<TabItem>().Single( tab => tab.Tag is DocumentLocation location && location.Path == path );
            Settle( studio );
            Assert.Equal( path, studio.State.ActivePath );
        }

        double ReadFurther()
        {
            var scroll = Scroll();
            scroll.Offset = scroll.Offset.WithY( Math.Round( scroll.Offset.Y + 300 ) );
            Settle( studio );
            return Offset();
        }

        ScrollViewer Scroll() => WholeBookScroll( studio, view );

        double Offset() => Scroll().Offset.Y;

        string? Shown() => view == "view-code"
            ? pane.Editors.Last( editor => editor.Value.TranslatePoint( default, Scroll() )?.Y < Scroll().Viewport.Height / 2 ).Key
            : pane.DesignFlow!.ReadPosition( Offset(), pane.DesignBlocks )?.Location.Path;
    }

    // #709, as above. The chapter that follows a closed one may not have been read yet, and then the page went to the beginning of the book.
    [ AvaloniaFact( DisplayName = "The chapter that becomes active when a tab is closed comes to the screen in the whole book" ) ]
    public void ClosedTabShowsTheNextChapter()
    {
        var studio = OpenLongChapters();
        Execute( studio, "entire-epub", "view-design" );
        Execute( studio, "close-document" );
        Settle( studio );
        var pane = studio.Views[ BookSide.Revision ];
        Assert.Equal( "second.xhtml", studio.State.ActivePath );
        Assert.Equal( "second.xhtml", pane.DesignFlow!.ReadPosition( pane.DesignScroll!.Offset.Y, pane.DesignBlocks )?.Location.Path );
        CloseFollowingBook( studio );
    }

    // #709, as above, for the list of drafts: Open made the chapter of a valid draft the active one, and the whole book stayed where it was.
    [ AvaloniaFact( DisplayName = "Open in the list of drafts brings the chapter of the draft to the screen in the whole book" ) ]
    public void OpenedDraftIsShown()
    {
        var studio = OpenLongChapters();
        Execute( studio, "entire-epub", "view-design" );
        var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( second, second.Draft.Replace( "Paragraph 1 ", "Paragraph one ", StringComparison.Ordinal ) );
        studio.DialogAnswers.PendingDrafts = ( _, _ ) => Task.FromResult<PendingDraftChoice?>( new( PendingDraftAction.Open, "second.xhtml" ) );
        Execute( studio, "drafts" );
        Settle( studio );
        Assert.True( studio.State is { ActivePath: "second.xhtml", Editor: EditorView.Code } );
        Assert.Equal( 0, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].TranslatePoint( default, WholeBookScroll( studio, "view-code" ) )!.Value.Y, 40d );
        CloseFollowingBook( studio );
    }

    // Found by DictionaryReturns (#440) after the check above (#709). A short last chapter leaves the end of the one before it at the top of the screen, and that end was taken for the place
    // where the reader had left the chapter.
    [ AvaloniaTheory( DisplayName = "A last chapter that is too short to come to the top leaves the chapter above it at its place, until the reader scrolls" ),
        InlineData( "view-design" ), InlineData( "view-code" ), InlineData( "view-split" ) ]
    public void ShortChapterKeepsThePlaceAbove( string view )
    {
        var studio = OpenLongChapters( 3 );
        Execute( studio, "entire-epub", view );
        ShowChapter( studio, "second.xhtml" );
        Execute( studio, view );
        ShowChapter( studio, "book.xhtml" );
        MoveTo( 300 );
        var place = Scroll().Offset.Y;
        Assert.True( place > 200 );
        for ( var visit = 0; visit < 2; visit ++ )
        {
            ShowChapter( studio, "second.xhtml" );
            Assert.Equal( Scroll().ScrollBarMaximum.Y, Scroll().Offset.Y, 1d );
            ShowChapter( studio, "book.xhtml" );
            Assert.Equal( place, Scroll().Offset.Y, 1d );
        }

        ShowChapter( studio, "second.xhtml" );
        MoveTo( Scroll().Offset.Y - 200 );
        Assert.Equal( "book.xhtml", studio.State.ReadingResources[ BookSide.Revision ] );
        CloseFollowingBook( studio );
        return;

        ScrollViewer Scroll() => WholeBookScroll( studio, view );

        void MoveTo( double offset )
        {
            Scroll().Offset = Scroll().Offset.WithY( Math.Round( offset ) );
            Settle( studio );
        }
    }

    private static ScrollViewer WholeBookScroll( StudioWindow studio, string view )
    {
        var pane = studio.Views[ BookSide.Revision ];
        return ( view == "view-code" ? pane.CodeScroll : pane.DesignScroll )!;
    }

    private StudioWindow OpenLongChapters( int last = 60 )
    {
        var studio = OpenTwoChapterRevision( LongChapter( "first" ), LongChapter( "second", last ) );
        ResizeStudio( studio, 1440 );
        studio.State.Scope = BookViewScope.CurrentHtml;
        ShowChapter( studio, "book.xhtml" );
        return studio;
    }

    private static string LongChapter( string name, int paragraphs = 60 ) => Chapter( Paragraphs( name, 1, paragraphs ) ).Replace( "</p>", "</p>\n", StringComparison.Ordinal );

    private static void ShowChapter( StudioWindow studio, string path )
    {
        Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, path ) ) );
        Settle( studio );
        Assert.Equal( path, studio.State.ActivePath );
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
            SelectInCode( studio, "Paragraph 3 " );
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

    private static void SelectInCode( StudioWindow studio, string text )
    {
        var code = studio.Views[ BookSide.Revision ].Editors[ studio.State.ActivePath! ];
        code.TextArea.Focus();
        code.Select( code.Text.IndexOf( text, StringComparison.Ordinal ), "Paragraph".Length );
    }

    /// <summary>A click opens the third paragraph of the active chapter in Design for typing.</summary>
    private static TextBox OpenThirdParagraph( StudioWindow studio )
    {
        var third = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( block => block.Key == ( studio.State.ActivePath!, 2 ) ).Value;
        ClickAt( studio, third.TranslatePoint( new( 60, 14 ), studio )!.Value );
        return third.Editor;
    }

    private StudioWindow OpenLongBooks()
    {
        Book[] books = [ LinkBook(), LinkBook() ];
        foreach ( var book in books )
        {
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", LongChapter( "first" ) ) );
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

        if ( !pane.Editors.TryGetValue( studio.State.ActivePath!, out var code ) )
            return;
        code.ScrollToLine( ( int ) Math.Round( code.LineCount * ( share + .5 ) ) );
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
