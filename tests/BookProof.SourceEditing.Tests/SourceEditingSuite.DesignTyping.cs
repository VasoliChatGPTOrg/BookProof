using Vipl.BookProof.BlockEditing.Localization;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #344, #347 and #581. A paragraph key edits the source at the caret, and typing goes on in the result. A key without a
    // neighbour to join does nothing, and one that is refused says why and leaves the draft and the caret.
    [ Fact( DisplayName = "Paragraph keys break and join at the caret and typing goes on only after an edit" ) ]
    public async Task EditsParagraphsFromKeys()
    {
        var ( host, buffer, view ) = await TypingAsync( "<p>First</p><p>Second</p>" );
        using var shown = host;
        var typing = new DesignTyping( host );
        PlaceCaret( buffer, view, "st</p>" );
        await typing.BreakAsync( false );
        Assert.Contains( "<p>Fir</p><p>st</p><p>Second</p>", buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ SourceEditingText.DesignParagraphBreakInserted, "resume" ], host.Shown() );
        Assert.Equal( buffer.Draft.IndexOf( "st</p>", StringComparison.Ordinal ), view.Position?.SourceOffset );

        await typing.MergeAsync( buffer.Draft.IndexOf( "<p>st", StringComparison.Ordinal ), true );
        Assert.Contains( "<p>First</p><p>Second</p>", buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ SourceEditingText.DesignParagraphsMerged, "resume" ], host.Shown() );

        await typing.BreakAsync( true );
        Assert.Contains( "<p>Fir<br", buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ SourceEditingText.DesignSoftBreakInserted, "resume" ], host.Shown() );

        var draft = buffer.Draft;
        await typing.MergeAsync( draft.IndexOf( "<p>Second", StringComparison.Ordinal ), false );
        Assert.Empty( host.Shown() );
        host.Unavailable = "read-only";
        await typing.BreakAsync( false );
        Assert.Equal( [ "read-only" ], host.Shown() );
        host.Unavailable = null;
        await typing.MergeAsync( draft.IndexOf( "Second", StringComparison.Ordinal ), true );
        Assert.Equal( [ BlockEditingErrors.DesignParagraphMergeUnavailable ], host.Shown() );
        Assert.Equal( draft, buffer.Draft );
    }

    // #348 and #581. A range across paragraphs is one edit of the draft. A range that cannot be joined keeps its text.
    [ Fact( DisplayName = "Typing over a range across paragraphs replaces it once and refuses a range it cannot join" ) ]
    public async Task ReplacesRangesFromKeys()
    {
        var ( host, buffer, view ) = await TypingAsync( "<p>First</p><p>Second</p><h2>Title</h2>" );
        using var shown = host;
        var typing = new DesignTyping( host );
        SelectText( buffer, view, "st</p><p>Sec" );
        await typing.ReplaceRangeAsync( "e f" );
        Assert.Contains( "<p>Fire fond</p><h2>Title</h2>", buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ SourceEditingText.DesignRangeEdited, "status", "resume" ], host.Shown() );

        SelectText( buffer, view, "fond</p><h2>Ti" );
        var draft = buffer.Draft;
        await typing.BreakRangeAsync( false );
        Assert.Equal( [ BlockEditingErrors.DesignBlockRangeUnavailable ], host.Shown() );
        Assert.Equal( draft, buffer.Draft );
    }

    private static async Task<( DesignHost Host, SourceBuffer Buffer, DocumentViewState View )> TypingAsync( string body )
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( Path, body ) ) );
        session.Workspace.Editor = EditorView.Design;
        var buffer = session.Open( BookSide.Revision, Path );
        return ( new( session ), buffer, session.Workspace.ViewFor( buffer.Side, Path ) );
    }

    private static void PlaceCaret( SourceBuffer buffer, DocumentViewState view, string before )
    {
        DocumentLocation caret = new( buffer.Side, buffer.Path )
        {
            SourceOffset = buffer.Draft.IndexOf( before, StringComparison.Ordinal )
        };
        view.Selection = new( caret, caret );
        view.Position = caret;
    }
}
