using Vipl.BookProof.EditorSurfaces;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    // #12 ("lazy loading/virtualization for large books while retaining selections and accurate locations as visible blocks are recycled").
    [ AvaloniaFact( DisplayName = "Large Design books recycle paragraphs and retain selections in both flows and resource scopes" ) ]
    public void LargeDesignBooksRecycleParagraphs()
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
        var studio = OpenRevision( book );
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
                    Assert.True( flow.DeferredBlocks.Count >= 240, "A large resource did not use deferred paragraphs" );
                    Assert.True( flow.DeferredBlocks.Count( block => block.Child is not null ) < flow.DeferredBlocks.Count / 2,
                        "The viewport created controls for most of the book" );
                    if ( scope == "entire-epub" )
                    {
                        var boundaries = flow.Children.OfType<TextBlock>()
                            .Where( label => label.Classes.Contains( "studio-design-resource-boundary" ) )
                            .Select( label => ( label.Tag as DocumentLocation )?.Path );
                        Assert.True( paths.All( boundaries.Contains ), "The whole-book view lost a resource boundary" );
                    }

                    var entries = pane.DesignBlocks.Where( item => item.Key.Path == path ).ToArray();
                    var matches = entries.Where( item => item.Value.Tag is DocumentLocation { ElementId: "virtual-0" } ).ToArray();
                    Assert.True( matches.Length == 1,
                        $"Virtual target missing in {flowMode}/{scope}/{path}; active {studio.State.ActivePath}; " +
                        string.Join( ", ",
                            entries.Take( 8 ).Select( item => $"{item.Key.Index}: {item.Value.GetType().Name}/{item.Value.Tag}" ) ) );
                    var entry = matches[ 0 ];
                    Assert.True( pane.TryGetDesignBlock( entry.Key, out var target ) );
                    var paragraph = ( EditableDesignParagraph ) target;
                    var host = ( DeferredDesignParagraph ) paragraph.Parent!;
                    pane.ScrollDesignBlock( path, entry.Key.Index, 0 );
                    paragraph.OpenEditor( 7, 3 );
                    paragraph.Editor.Text += " Remember this edit.";
                    paragraph.OpenEditor( 7, 3 );
                    var buffer = studio.Session.Open( BookSide.Revision, path );
                    var draft = buffer.Draft;
                    var selection = studio.State.ViewFor( BookSide.Revision, path ).Selection;
                    LeaveParagraph( studio, pane, host );
                    // The commands ask for the selection again after the typing pause. The question whether Copy can run made the controls of the
                    // recycled paragraph again, and they stayed outside the viewport. On a busy machine that happened before this wait looked.
                    Settle( studio );
                    Assert.Equal( ( null, DocumentSurfacesText.OpenTheParagraphToCutText ), ( studio.CommandUnavailable( "copy" ), studio.CommandUnavailable( "cut" ) ) );
                    Assert.True( host.Child is null, "A question about the commands made the controls of a recycled paragraph" );
                    paragraph.Editor.Text += " Retired control edit";
                    Assert.True( buffer.Draft == draft, "A retired paragraph changed the shared draft" );

                    pane.ScrollDesignBlock( path, entry.Key.Index, 0 );
                    WaitForUi( () => host.Child is EditableDesignParagraph );
                    var restored = ( EditableDesignParagraph ) host.Child!;
                    Assert.True( restored.Editor.Text!.Contains( "Remember this edit.", StringComparison.Ordinal ) );
                    Assert.True( studio.State.ViewFor( BookSide.Revision, path ).Selection == selection, "Recycling changed the semantic selection" );
                    Assert.True( restored.Display is { SelectionStart: 7, SelectionEnd: 3 } );
                }
            }
        }
        Assert.True( Preserved( book, baseline ), "Virtualization changed committed book resources" );
    }

    // #12 ("retaining selections … as visible blocks are recycled"). The proofing panel shows the selected text. It read the text from the controls of the
    // paragraph, so a paragraph that left the viewport got its controls back for every refresh of the status.
    [ AvaloniaFact( DisplayName = "The proofing panel keeps the selected text when its paragraph leaves the viewport" ) ]
    public void RecycledParagraphKeepsItsSelectedText()
    {
        var paragraphs = string.Concat( Enumerable.Range( 0, 240 ).Select( index => $"<p id='virtual-{index}'>Virtual paragraph {index} of a long chapter.</p>" ) );
        var studio = OpenRevisionSource( $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Long</title></head><body>{paragraphs}</body></html>" );
        Execute( studio, "panel-issues", "view-design" );
        Settle( studio );
        var pane = studio.Views[ BookSide.Revision ];
        var paragraph = DesignParagraphWithId( studio, "virtual-0" );
        var host = ( DeferredDesignParagraph ) paragraph.Parent!;
        paragraph.OpenEditor( 8, 17 );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Assert.True( Shown(), "The panel does not show the selected text" );

        LeaveParagraph( studio, pane, host );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Assert.True( Shown(), "The panel lost the selected text" );
        Assert.Null( host.Child );
        studio.CloseTestSession();
        return;

        bool Shown() => studio.GetVisualDescendants().OfType<TextBlock>().Any( text => text is { IsEffectivelyVisible: true, Text: "paragraph" } );
    }

    /// <summary>Moves the focus away and scrolls to the end, so that the viewport recycles the paragraph.</summary>
    private static void LeaveParagraph( StudioWindow studio, BookPaneViews pane, DeferredDesignParagraph host )
    {
        studio.ZoomSlider.Focus();
        pane.DesignScroll!.Offset = new( 0, pane.DesignScroll.Extent.Height );
        WaitForUi( () => host.Child is null );
    }
}
