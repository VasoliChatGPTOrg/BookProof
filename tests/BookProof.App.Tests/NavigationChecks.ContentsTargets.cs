namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    // #729: "Follow two anchors in one file and a third in another file. Update the active row and caret, restore the previous position on Back and report missing targets without losing edits."
    [ AvaloniaTheory( DisplayName = "The contents lead to two places of one file and a third in another with their row and caret, Back returns to each, and a missing target is reported beside a kept draft" ) ]
    [ InlineData( "view-code" ) ]
    [ InlineData( "view-design" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void ContentsLeadToEveryTarget( string view )
    {
        const string contents = "<nav epub:type='toc'><ol><li><a href='book.xhtml#ford'>The ford</a></li><li><a href='book.xhtml#bank'>The bank</a></li><li><a href='second.xhtml#camp'>The camp</a></li>"
            + "<li><a href='second.xhtml#gone'>Lost place</a></li><li><a href='lost.xhtml'>Lost file</a></li></ol></nav>";
        var book = TwoChapterBook( "<h1>One</h1><p>hello</p><h2 id='ford'>Ford</h2><p>Water</p><h2 id='bank'>Bank</h2><p>Sand</p>", "<h1>Two</h1><p>Road</p><h2 id='camp'>Camp</h2><p>Fire</p>" );
        Pump( book.ReplaceDocumentSourceAsync( "nav.xhtml", XhtmlOpen + contents + "</body></html>" ) );
        var ( studio, draft, baseline ) = OpenWithDraft( book, "hello", "x" );
        foreach ( var document in new[] { "second.xhtml", "book.xhtml" } )
        {
            studio.ActivateBookSource( BookSide.Revision, document );
            Execute( studio, view );
        }

        var list = Find<ListBox>( studio, "StudioContentsList" );
        // The first entry of the file is marked from the start, so the second one is the first to choose.
        ( string Label, string Path, string Text )[] places = [ ( "The bank", "book.xhtml", "Bank" ), ( "The ford", "book.xhtml", "Ford" ), ( "The camp", "second.xhtml", "Camp" ) ];
        foreach ( var place in places )
        {
            Go( place.Label );
            CheckAt( place );
        }

        // A missing place opens its file, a missing file opens nothing; both are named.
        Go( "Lost place" );
        Assert.Equal( ( "second.xhtml", Missing( "Lost place", "second.xhtml#gone" ) ), ( studio.State.ActivePath, studio.GlobalStatus.Text ) );
        Go( "Lost file" );
        Assert.Equal( ( "second.xhtml", Missing( "Lost file", "lost.xhtml" ) ), ( studio.State.ActivePath, studio.GlobalStatus.Text ) );
        Assert.Equal( "Lost place", Marked() );
        SaveCapture( studio, $"win19-729-missing-target-{view}.png" );
        foreach ( var place in places.Reverse() )
        {
            Execute( studio, "contents-back" );
            Pump( studio.WhenIdleAsync() );
            CheckAt( place );
        }

        Assert.True( DraftAndBookKept( studio, draft, baseline ), "Following the contents changed the draft or the book" );
        studio.CloseTestSession();
        return;

        string? Marked() => ( ( list.SelectedItem as ListBoxItem )?.Tag as ContentsTarget )?.Label;

        static string Missing( string label, string target ) => UiText.Format( ControlsText.TwoPartDetail, UiText.Format( NavigationText.ContentsMissingAnchor, label ), target );

        void Go( string label )
        {
            list.SelectedItem = list.Items.OfType<ListBoxItem>().Single( row => ( ( ContentsTarget ) row.Tag! ).Label == label );
            Dispatcher.UIThread.RunJobs();
            Pump( studio.WhenIdleAsync() );
        }

        void CheckAt( ( string Label, string Path, string Text ) place )
        {
            Assert.Equal( ( place.Label, place.Path ), ( Marked(), studio.State.ActivePath ) );
            if ( view == "view-code" )
            {
                var code = studio.Views[ BookSide.Revision ].Editors[ place.Path ];
                Assert.StartsWith( place.Text + "</h2>", code.Text[ code.CaretOffset .. ], StringComparison.Ordinal );
            }
            else
            {
                Assert.Equal( place.Text.ToLowerInvariant(), studio.State.ViewFor( BookSide.Revision, place.Path ).Selection?.Active.ElementId );
            }
        }
    }
}
