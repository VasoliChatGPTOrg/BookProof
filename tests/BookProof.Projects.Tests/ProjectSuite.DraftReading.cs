using Vipl.BookProof.Projects.Localization;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // #463: "Use actual shared document session" and "draft preservation". The Structure pane reads the book with its drafts at every pause of the
    // typing. A staged copy of the whole book took up to a second for a large one, so the reading shares what no draft changes.
    [ Fact( DisplayName = "The revision reads with its valid drafts, shares the documents that have none and leaves book and drafts as they are" ) ]
    public async Task RevisionReadsWithItsDrafts()
    {
        var token = TestContext.Current.CancellationToken;
        var session = await TwoDocuments();
        var revision = session.Project.After!;
        Assert.Same( revision, await session.ReadRevisionAsync( ct: token ) );

        var draft = ReplaceRevisionDraftText( session, "one.xhtml", "<p>One</p>", "<p id='draft'>Draft one</p>" );
        var reading = await session.ReadRevisionAsync( ct: token );
        Assert.Equal( draft.Draft, reading.GetDocumentSource( "one.xhtml" ) );
        Assert.Equal( draft.Draft, Book.Decode( reading.Resources[ "one.xhtml" ] ) );
        Assert.Same( revision.FindDocument( "two.xhtml" ), reading.FindDocument( "two.xhtml" ) );
        Assert.Contains( "<p>One</p>", revision.GetDocumentSource( "one.xhtml" ), StringComparison.Ordinal );
        Assert.Same( revision, session.Project.After );
        Assert.False( session.CanUndo );

        // A place that was read earlier opens only while its text stands as it was read.
        Assert.True( session.StillHolds( "one.xhtml", draft.Draft ) && session.StillHolds( "two.xhtml", revision.GetDocumentSource( "two.xhtml" ) ) );
        Assert.False( session.StillHolds( "one.xhtml", revision.GetDocumentSource( "one.xhtml" ) ) || session.StillHolds( "none.xhtml", "" ) );

        var valid = draft.Draft;
        draft.Update( "<html" );
        Assert.False( session.StillHolds( "one.xhtml", valid ) || session.StillHolds( "one.xhtml", draft.Draft ) );
        Assert.Equal( valid, ( await session.ReadRevisionAsync( ct: token ) ).GetDocumentSource( "one.xhtml" ) );
        Assert.Equal( "<html", draft.Draft );
    }

    // #463. A draft of the package decides the reading order before it is applied.
    [ Fact( DisplayName = "A draft of the package sets the reading order that is read, and one without a readable document is refused" ) ]
    public async Task RevisionReadsWithAPackageDraft()
    {
        var token = TestContext.Current.CancellationToken;
        var session = await TwoDocuments();
        var revision = session.Project.After!;
        const string second = "<itemref idref='c1'/>";
        ReplaceRevisionDraftText( session, revision.PackagePath!, "<itemref idref='c0'/>" + second, second );
        Assert.Equal( [ "two.xhtml" ], ( await session.ReadRevisionAsync( ct: token ) ).Documents.Select( document => document.Path ) );

        ReplaceRevisionDraftText( session, revision.PackagePath!, second, "" );
        await Assert.ThrowsAsync<InvalidDataException>( () => session.ReadRevisionAsync( ct: token ) );
        Assert.Equal( [ "one.xhtml", "two.xhtml" ], revision.Documents.Select( document => document.Path ) );
        Assert.Equal( ProjectsErrors.OpenARevisionEPUBFirst, ( await Assert.ThrowsAsync<BookOperationRefusedException>( () => new EditingSession( new() ).ReadRevisionAsync( ct: token ) ) ).Message );
    }

    private static Task<EditingSession> TwoDocuments() => RevisionSession( ( "one.xhtml", "<p>One</p>" ), ( "two.xhtml", "<p>Two</p>" ) );
}
