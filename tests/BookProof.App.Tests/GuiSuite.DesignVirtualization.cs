internal sealed partial class GuiSuite
{
    private void DesignVirtualization()
    {
        Test( "Large Design books recycle paragraphs and retain selections in both flows and resource scopes",
            () =>
        {
            var book = NavigationBook();
            var paths = new[] { "book.xhtml", "second.xhtml" };
            foreach ( var path in paths )
            {
                var paragraphs = string.Join( "\n", Enumerable.Range( 0, 240 )
                    .Select( index => $"<p id='virtual-{index}'>Virtual paragraph {index} in {path}. Text stays in its own resource.</p>" ) );
                var source = book.GetDocumentSource( path ).Replace( "</body>", paragraphs + "</body>" );
                Pump( book.ReplaceDocumentSourceAsync( path, source ) );
            }
            var baseline = Snapshot( book );
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            foreach ( var flowMode in new[] { "continuous", "pages" } )
            {
                foreach ( var scope in new[] { "current-html", "entire-epub" } )
                {
                    foreach ( var path in paths )
                    {
                        Execute( studio, "view-design", flowMode, scope );
                        studio.ActivateBookSource( BookSide.Revision, path );
                        Pump( studio.RefreshLiveAsync( false ) );
                        var pane = studio.Views[ BookSide.Revision ];
                        var flow = pane.DesignFlow!;
                        WaitForUi( () => flow.DeferredBlocks.Any( block => block.Child is not null ) );
                        Check( flow.DeferredBlocks.Count >= 240, "A large resource did not use deferred paragraphs" );
                        Check( flow.DeferredBlocks.Count( block => block.Child is not null ) < flow.DeferredBlocks.Count / 2,
                            "The viewport created controls for most of the book" );
                        if ( scope == "entire-epub" )
                        {
                            var boundaries = flow.Children.OfType<TextBlock>()
                                .Where( label => label.Classes.Contains( "studio-design-resource-boundary" ) )
                                .Select( label => ( label.Tag as DocumentLocation )?.Path );
                            Check( paths.All( path => boundaries.Contains( path ) ), "The whole-book view lost a resource boundary" );
                        }

                        var entries = pane.DesignBlocks.Where( item => item.Key.Path == path ).ToArray();
                        var matches = entries.Where( item => item.Value.Tag is DocumentLocation { ElementId: "virtual-0" } ).ToArray();
                        Check( matches.Length == 1,
                            $"Virtual target missing in {flowMode}/{scope}/{path}; active {studio.State.ActivePath}; " +
                            string.Join( ", ",
                                entries.Take( 8 ).Select( item => $"{item.Key.Index}: {item.Value.GetType().Name}/{item.Value.Tag}" ) ) );
                        var entry = matches[ 0 ];
                        Check( pane.TryGetDesignBlock( entry.Key, out var target ) );
                        var paragraph = ( EditableDesignParagraph ) target!;
                        var host = ( DeferredDesignParagraph ) paragraph.Parent!;
                        pane.ScrollDesignBlock( path, entry.Key.Index, 0 );
                        paragraph.OpenEditor( 7, 3 );
                        paragraph.Editor.Text += " Remember this edit.";
                        paragraph.OpenEditor( 7, 3 );
                        var buffer = studio.Session.Open( BookSide.Revision, path );
                        var draft = buffer.Draft;
                        var selection = studio.State.ViewFor( BookSide.Revision, path ).Selection;
                        studio.ZoomSlider.Focus();
                        pane.DesignScroll!.Offset = new( 0, pane.DesignScroll.Extent.Height );
                        WaitForUi( () => host.Child is null );
                        paragraph.Editor.Text += " Retired control edit";
                        Check( buffer.Draft == draft, "A retired paragraph changed the shared draft" );

                        pane.ScrollDesignBlock( path, entry.Key.Index, 0 );
                        WaitForUi( () => host.Child is EditableDesignParagraph );
                        var restored = ( EditableDesignParagraph ) host.Child!;
                        Check( restored.Editor.Text!.Contains( "Remember this edit.", StringComparison.Ordinal ) );
                        Check( studio.State.ViewFor( BookSide.Revision, path ).Selection == selection, "Recycling changed the semantic selection" );
                        Check( restored.Display.SelectionStart == 7 && restored.Display.SelectionEnd == 3 );
                    }
                }
            }
            Check( Preserved( book, baseline ), "Virtualization changed committed book resources" );
            studio.CloseTestSession();
        } );
    }
}
