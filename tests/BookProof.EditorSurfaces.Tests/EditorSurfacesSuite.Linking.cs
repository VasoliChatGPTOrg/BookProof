using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces.Localization;
using Vipl.BookProof.Modules;
using Xunit;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite
{
    // The link is older than the recorded history, which has it since 5c2a070c9; #646 gave its command to this module. Only a book that
    // shows Code beside Design has two views to link, and each book keeps its own choice.
    [ AvaloniaFact( DisplayName = "The scrolling of Code and Design is linked for one book at a time and only in Split" ) ]
    public async Task LinksSplitScrolling()
    {
        const string link = "split-scroll-link";
        var session = RevisionSession( await ChapterBook( ( First.Path, "<p>A</p>" ) ) );
        var state = session.Workspace;
        state.ActiveSide = Side;
        state.ActivePath = First.Path;
        LinkHost host = new( session );
        LinkedEditors editors = new( host );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        editors.Register( router );
        Assert.Equal( DocumentSurfacesText.UseSplitInABookSourceToLinkIts, await router.ExecuteAsync( link ) );

        var pane = host.Views[ Side ];
        pane.Editors[ First.Path ] = new TextEditor();
        pane.OpenDesign( session.Open( Side, First.Path ), null ).Blocks.Add( 0, new TextBlock() );
        host.PdfFocused = true;
        Assert.Equal( DocumentSurfacesText.UseSplitInABookSourceToLinkIts, await router.ExecuteAsync( link ) );
        host.PdfFocused = false;
        Assert.True( host.Reported is null && state.IsSplitScrollLinked( Side ) );
        Assert.Null( await router.ExecuteAsync( link ) );
        Assert.Equal( DocumentSurfacesText.CodeAndDesignScrollIndependentlyForThisSource, host.Reported );
        Assert.True( !state.IsSplitScrollLinked( Side ) && state.IsSplitScrollLinked( BookSide.Original ) );
        Assert.Null( await router.ExecuteAsync( link ) );
        Assert.Equal( DocumentSurfacesText.CodeAndDesignScrollingLinkedForThisSource, host.Reported );
        Assert.True( state.IsSplitScrollLinked( Side ) && host.LinkChanges == 2 );
        host.Views.Clear();
    }

    private sealed class LinkHost( EditingSession session ) : ILinkedEditorHost
    {
        public EditingSession Session => session;

        public DocumentViews Views { get; } = new();

        public bool Rendering => false;

        public SuppressionScope Restoring { get; } = new();

        public bool ScrollBlocked => false;

        public bool PdfFocused { get; set; }

        internal string? Reported { get; private set; }

        internal int LinkChanges { get; private set; }

        public void ScrollLinkChanged() => LinkChanges ++;

        public void Report( string message ) => Reported = message;

        public ( int Anchor, int Active ) Capture( TextEditor editor ) => throw new InvalidOperationException();

        public void Restore( TextEditor editor, int anchor, int active ) => throw new InvalidOperationException();

        public void Reveal( TextEditor editor ) => throw new InvalidOperationException();

        public void UpdateLayout() => throw new InvalidOperationException();

        public void RefreshSelection() => throw new InvalidOperationException();

        public void FollowCaret( SourceBuffer buffer, int offset ) => throw new InvalidOperationException();

        public void Moved( BookSide side, bool code ) => throw new InvalidOperationException();

        public void Store( ReadingPosition reading, EditorView renderer, bool logical ) => throw new InvalidOperationException();
    }
}
