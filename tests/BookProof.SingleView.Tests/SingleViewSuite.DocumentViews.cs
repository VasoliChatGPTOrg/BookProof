using Avalonia.Controls.Primitives;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.SingleView.Tests;

// #623 ("secondary view can choose Code/Split/Design independently", "Verify … SingleView behavior"). A phone and a tablet show the window of a document inside the one view.
internal sealed partial class SingleViewSuite
{
    internal void DocumentViewsByTouch( int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        LoadSections( studio );
        // A phone on its side has room for two views once the ribbon is folded and the document has the place of the panels.
        string[] room = height < width / 2 ? [ "collapse-ribbon", "maximize-editor" ] : [];
        foreach ( var command in room.Concat( [ "mode-edit", "current-html", "view-code", height > width ? "split-document-down" : "split-document-right" ] ) )
        {
            Await( studio.ExecuteAsync( command ) );
        }

        Settle( view );
        foreach ( var shown in new[] { EditorView.Design, EditorView.Split, EditorView.Code } )
        {
            CheckTargets( studio.EditorHost );
            Tap( view, OnScreen( studio.EditorHost.GetVisualDescendants().OfType<ToggleButton>().Single( choice => choice.Name == "StudioSecondView" + shown ) ).Center );
            Settle( view );
            Assert.Equal( shown, Assert.Single( studio.State.DocumentSplits ).View );
            Assert.Equal( shown != EditorView.Design, studio.SecondDocumentView is { Bounds.Height: > 0 } );
            Assert.Equal( shown != EditorView.Code, studio.EditorHost.GetVisualDescendants().OfType<ScrollViewer>().Any( design => design is { Name: "StudioSecondDesignView", Bounds.Height: > 0 } ) );
            CheckReport( view );
            report?.Add( view, $"single-view-second-{shown}-{width}-{height}".ToLowerInvariant(), "single-view", "light" );
        }

        // The floating document is a panel in front of the workspace here. Its command returns it, and the panel does not outlive it.
        Await( studio.ExecuteAsync( "float-document" ) );
        Settle( view );
        var window = studio.FloatingDocumentWindow!;
        Assert.True( studio.FloatingDocumentView!.TextArea.IsKeyboardFocusWithin && OnScreen( window ).Width <= width && OnScreen( window ).Bottom <= height,
            $"The document stands at {OnScreen( window )} of a view of {width} × {height}" );
        CheckTargets( window );
        CheckReport( view );
        report?.Add( view, $"single-view-floating-document-{width}-{height}", "single-view", "light" );
        Tap( view, OnScreen( window.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Tag, DocumentPaneCommands.Redock ) ) ).Center );
        Settle( view );
        Assert.True( studio is { FloatingDocumentWindow: null, State.FloatingDocument: null } && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.IsKeyboardFocusWithin,
            "The document did not return to the pane with the keyboard" );
    } );
    }
}
