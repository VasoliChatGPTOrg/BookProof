using System.Collections.Immutable;
using Vipl.BookProof.Notes;
using Vipl.BookProof.Notes.Localization;
using Vipl.BookProof.RichContent.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite
{
    private const string NoteMarkup = "<p xmlns:epub='http://www.idpf.org/2007/ops'>Alpha<a id='r1' epub:type='noteref' href='#n1'>4</a></p>"
        + "<aside xmlns:epub='http://www.idpf.org/2007/ops' id='n1' epub:type='footnote'><p>One</p><a epub:type='backlink' href='#r1'>4</a></aside>";

    // #646, #471 and #632. RichContent owns the six note and index handlers. Renumbering depends on the revision only,
    // writing depends on the content position, and removal first needs the caret in a footnote (ribbon-v8.2 Footnote tab).
    [ Fact( DisplayName = "Note and index commands separate the revision, the content position and the footnote context" ) ]
    public async Task ApparatusCommandTargets()
    {
        using var workspace = await WorkspaceAsync( NoteMarkup );
        var router = workspace.Router;
        string[] writing = [ "insert-footnote", "insert-endnote", "insert-index-entry", "insert-index" ];
        workspace.Select( "Alpha" );
        Assert.Equal( ControlsText.SelectMatchingDocumentObject, await router.ExecuteAsync( "footnote-remove" ) );
        workspace.EditRefusal = "read-only";
        Assert.All( writing, id => Assert.Equal( "read-only", router.Unavailable( id ) ) );
        Assert.Equal( ControlsText.SelectMatchingDocumentObject, router.Unavailable( "footnote-remove" ) );
        Assert.Empty( workspace.Shown() );
        await AssertAsksAsync( workspace, "footnote-renumber", "numbering" );
        workspace.Select( "4</a></p>" );
        Assert.Equal( "read-only", router.Unavailable( "footnote-remove" ) );
        workspace.EditRefusal = null;
        await AssertAsksAsync( workspace, "footnote-remove", ControlsText.Format( RichContentText.RemoveFootnoteAndBody, "4", Chapter, "One" ) );
        await AssertAsksAsync( workspace, "insert-footnote", "note in " + Chapter );
        await AssertAsksAsync( workspace, "insert-endnote", NotesErrors.FootnoteCaretRequired );
        workspace.Select( "Alpha" );
        await AssertAsksAsync( workspace, "insert-endnote", "note in " + Chapter );
        await AssertAsksAsync( workspace, "insert-index", RichContentText.NoIndexTerms );
        workspace.Select( "Alpha", "ha<a" );
        await AssertAsksAsync( workspace, "insert-index-entry", "index entry lph" );
        workspace.Session = new();
        Assert.Equal( ControlsText.OpenARevisionEPUBFirst, router.Unavailable( "footnote-renumber" ) );
    }

    // #340 (95955eae4) and #581. The preview reads the committed revision. A book without numbered notes asks nothing, an answer for another
    // revision or another session is refused, and the accepted numbers are one Undo step.
    [ Fact( DisplayName = "Renumbering asks with the proposed labels, commits them once and refuses an answer for a changed book" ) ]
    public async Task RenumbersAfterReview()
    {
        using var plain = await WorkspaceAsync( "<p>No notes</p>" );
        Assert.Equal( [ NotesErrors.NoNumberedFootnotes ], await RenumberAsync( plain ) );

        using var workspace = await WorkspaceAsync( NoteMarkup );
        var session = workspace.Session;
        var source = workspace.Book.GetDocumentSource( Chapter );
        Assert.Equal( [ "numbering" ], await RenumberAsync( workspace ) );
        workspace.Answer = _ =>
        {
            workspace.Session = new();
            return ImmutableHashSet<string>.Empty;
        };
        Assert.Equal( [ "numbering", RichContentText.FootnoteEditContextChanged ], await RenumberAsync( workspace ) );
        workspace.Session = session;
        workspace.Answer = _ =>
        {
            session.Touch();
            return ImmutableHashSet<string>.Empty;
        };
        Assert.Equal( [ "numbering", RichContentText.FootnoteEditContextChanged ], await RenumberAsync( workspace ) );
        Assert.False( session.CanUndo );

        workspace.Answer = asked =>
        {
            var preview = Assert.IsType<FootnoteNumberingPreview>( asked );
            Assert.True( preview is { Changed: 1, Labels: [ { Current: "4", Proposed: "1" } ] } );
            return ImmutableHashSet<string>.Empty;
        };
        Assert.Equal( [ "numbering", "refresh", ControlsText.Format( RichContentText.FootnotesRenumbered, 1 ) ], await RenumberAsync( workspace ) );
        Assert.Equal( source.Replace( ">4</a>", ">1</a>", StringComparison.Ordinal ), workspace.Book.GetDocumentSource( Chapter ) );
        await CheckOnlyEditUndoneAsync( session, Chapter, source, TestContext.Current.CancellationToken );
        return;

        static async Task<string[]> RenumberAsync( CommandWorkspace workspace )
        {
            Assert.Null( await workspace.Router.ExecuteAsync( ApparatusCommands.Renumber ) );
            return workspace.Shown();
        }
    }
}
