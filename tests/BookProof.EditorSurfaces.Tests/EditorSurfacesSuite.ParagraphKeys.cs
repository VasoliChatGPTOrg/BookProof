using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.DocumentSurfaces;
using Xunit;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite
{
    // #344, #347 and #581. Only a break and a join at the edge of a paragraph leave the text box, which keeps every other key and
    // all keys of preformatted text. They edit the draft that the paragraph was drawn from, so an older drawing swallows them.
    [ AvaloniaFact( DisplayName = "Paragraph keys reach the source only at the edge of a paragraph of the current draft" ) ]
    public async Task RoutesParagraphKeys()
    {
        var session = RevisionSession( await ChapterBook( ( First.Path, "<p>Alpha</p><pre>Code</pre>" ) ) );
        var buffer = session.Open( Side, First.Path );
        using RenderedDesignDocument document = new( buffer, session.BookFor( Side ) );
        var host = new RangeHost( session );
        DesignRangeController ranges = new( host, new(), new( error => throw error ) );
        var opening = buffer.Draft.IndexOf( "<p>", StringComparison.Ordinal );
        var taken = false;
        var paragraph = Paragraph( 0 );
        Select( 0, 0 );
        Assert.True( Press( Key.Back ) );
        Assert.False( Press( Key.Delete ) );
        Select( 5, 5 );
        Assert.False( Press( Key.Back ) );
        Assert.True( Press( Key.Delete ) );
        Select( 0, 5 );
        Assert.False( Press( Key.Delete ) );
        Assert.False( Press( Key.Enter, KeyModifiers.Control ) );
        Assert.True( Press( Key.Enter ) );
        Assert.True( Press( Key.Enter, KeyModifiers.Shift ) );
        Assert.Equal( [ $"join before {opening}", $"join after {opening}", "break", "soft break" ], TakeShown( host.Edits ) );

        host.UsesCode = true;
        Assert.True( Press( Key.Enter ) );
        host.UsesCode = false;
        paragraph.IsReadOnly = true;
        Assert.True( Press( Key.Enter ) );
        paragraph.IsReadOnly = false;
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Alpha", "Beta", StringComparison.Ordinal ) );
        Assert.True( Press( Key.Enter ) );
        paragraph = Paragraph( 1 );
        Assert.False( Press( Key.Enter ) );
        Assert.Empty( host.Edits );
        return;

        DesignParagraphTextBox Paragraph( int index )
        {
            var element = document.Model.Blocks[ index ];
            DesignParagraphTextBox box = new( element, new SelectableTextBlock(), false );
            // The text box itself needs a running platform, so no key goes further than this. The handler that was added last runs first.
            box.AddHandler( InputElement.KeyDownEvent, ( _, args ) => ( taken, args.Handled ) = ( args.Handled, true ), RoutingStrategies.Tunnel, true );
            ranges.AttachParagraph( box, document, element );
            return box;
        }

        void Select( int start, int end )
        {
            paragraph.CaretIndex = end;
            paragraph.SelectionStart = start;
            paragraph.SelectionEnd = end;
        }

        bool Press( Key key, KeyModifiers modifiers = KeyModifiers.None )
        {
            paragraph.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = key,
                KeyModifiers = modifiers
            } );
            return taken;
        }
    }
}
