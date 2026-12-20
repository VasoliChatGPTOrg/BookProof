using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #393, #659: a package consumer can preview a draft without Studio. A record whose last citation
    // disappeared is omitted unless the reader explicitly chose it as an additional entry.
    [ Fact( DisplayName = "Caret bibliography reads current chapter drafts and respects explicit inclusions" ) ]
    public async Task CaretBibliography()
    {
        var ( session, library ) = await StyledCitationSession();
        var chapter = session.Open( BookSide.Revision, "a.xhtml" );
        var draft = chapter.Draft.Replace( "(Nikolić 2020)", "", StringComparison.Ordinal );
        session.UpdateDraft( chapter, draft );
        var version = session.ChangeVersion;
        var preview = await BibliographyPreview.PrepareAsync( session, chapter.Path, ct: TestContext.Current.CancellationToken );
        Assert.True( preview is { CitationCount: 2, Bibliography: { Entries.Length: 1, Unresolved: 1 } }
            && preview.Bibliography.Heading == ReferenceUiText.BibliographyDefaultHeading
            && preview.Introduction.Contains( chapter.Path, StringComparison.Ordinal ) );
        Assert.True( session.ChangeVersion == version && chapter.Draft == draft && chapter.Modified );
        session.ChangeCitations( library, library with
        {
            Bibliography = new( "Извори", 3 )
            {
                AdditionalItems = [ NikolicRecord ]
            }
        } );
        var included = await BibliographyPreview.PrepareAsync( session, chapter.Path, ct: TestContext.Current.CancellationToken );
        Assert.True( included is { CitationCount: 2, Bibliography: { Heading: "Извори", HeadingLevel: 3, Entries.Length: 2, Unresolved: 1 } } );
    }

    // #392, #393, #659: placement without a caret reports the last editable chapter. A second request
    // must report the existing generated document without editing the book or the history.
    [ Fact( DisplayName = "A standalone bibliography preview names the destination and refuses a second generated document" ) ]
    public async Task StandaloneBibliographyPreview()
    {
        var ( session, library ) = await StyledCitationSession();
        const BibliographyPlacement placement = BibliographyPlacement.OwnDocument;
        session.ChangeCitations( library, library with
        {
            Bibliography = new( "Izvori", Placement: placement )
        } );
        var preview = await BibliographyPreview.PrepareAsync( session, null, ct: TestContext.Current.CancellationToken );
        Assert.True( preview.Introduction.Contains( "b.xhtml", StringComparison.Ordinal ) && preview.CitationCount == 3 );
        var path = await session.PlaceBibliographyAsync( preview.Bibliography, placement, ct: TestContext.Current.CancellationToken );
        var version = session.ChangeVersion;
        try
        {
            await BibliographyPreview.PrepareAsync( session, null, ct: TestContext.Current.CancellationToken );
        }
        catch ( BookOperationRefusedException refused )
        {
            Assert.True( refused.Message == ErrorText.Format( ReferenceUiText.BibliographyAlreadyGenerated, path ) && session.ChangeVersion == version );
            return;
        }

        Assert.Fail( "The second bibliography preview was allowed" );
    }

    // #393 and #659 (5bb213d6). Confirmation must keep the previewed entries and return
    // the heading to the editor without touching its draft, including when the caret moved.
    [ Fact( DisplayName = "Bibliography confirmation belongs to the retained caret" ) ]
    public async Task ConfirmBibliographyAtCaret()
    {
        var ( session, _ ) = await StyledCitationSession();
        var chapter = session.Open( BookSide.Revision, "a.xhtml" );
        var version = session.ChangeVersion;
        var current = true;
        var caret = new BibliographyCaret( chapter.Path, () => current );
        var workflow = new BibliographyWorkflow( () => session,
            preview =>
        {
            Assert.True( preview.CitationCount == 3 && preview.Introduction.Contains( chapter.Path, StringComparison.Ordinal ) );
            return Task.FromResult<string?>( "Извори" );
        } );
        var result = await workflow.RunAsync( caret, ct: TestContext.Current.CancellationToken );
        Assert.True( result is { AtCaret: { Heading: "Извори", Entries.Length: 2 }, Placed: false, Message: null } );
        var moved = new BibliographyWorkflow( () => session, _ =>
        {
            current = false;
            return Task.FromResult<string?>( "Izvori" );
        } );
        Assert.True( await moved.RunAsync( caret, ct: TestContext.Current.CancellationToken ) == new BibliographyResult( ReferenceUiText.BibliographyContextChanged ) );
        Assert.True( await workflow.RunAsync( caret, ct: TestContext.Current.CancellationToken ) == default );
        Assert.True( session.ChangeVersion == version && !chapter.Modified );
    }

    // #392, #393 and #648. A project switch or cancellation invalidates the outstanding dialog.
    // A late response must neither place a section nor publish a status in the new view.
    [ Fact( DisplayName = "Retiring a bibliography preview leaves both documents unchanged" ) ]
    public async Task RetireBibliographyPreview()
    {
        var ( session, library ) = await StyledCitationSession();
        session.ChangeCitations( library, library with
        {
            Bibliography = new( "Sources", Placement: BibliographyPlacement.EndOfBook )
        } );
        var active = session;
        var history = session.HistoryCount;
        var replaced = new BibliographyWorkflow( () => active, _ =>
        {
            active = new( session.Project );
            return Task.FromResult<string?>( "Sources" );
        } );
        Assert.True( await replaced.RunAsync( null, ct: TestContext.Current.CancellationToken ) == default
            && active != session
            && active.HistoryCount == 0 );
        var changed = new BibliographyWorkflow( () => session, _ =>
        {
            session.Touch();
            return Task.FromResult<string?>( "Sources" );
        } );
        Assert.True( await changed.RunAsync( null, ct: TestContext.Current.CancellationToken ) == new BibliographyResult( ReferenceUiText.BibliographyContextChanged ) );
        using var cancellation = new CancellationTokenSource();
        var cancelled = new BibliographyWorkflow( () => session, _ =>
        {
            cancellation.Cancel();
            return Task.FromResult<string?>( "Sources" );
        } );
        Assert.True( await cancelled.RunAsync( null, cancellation.Token ) == default );
        Assert.True( session.HistoryCount == history && ReferenceEquals( active.Project.After, session.Project.After ) );
        Assert.True( BibliographyGeneration.GeneratedIn( session.Project.After!, TestContext.Current.CancellationToken ) is null );
    }

    // #392, #393 and #659. Only a confirmed placement creates an Undo step. Report a duplicate
    // before opening a second heading dialog, just as the editor did in 5bb213d6.
    [ Fact( DisplayName = "Whole-book bibliography placement confirms once and undoes in one step" ) ]
    public async Task ConfirmBibliographyPlacement()
    {
        foreach ( var placement in new[] { BibliographyPlacement.EndOfBook, BibliographyPlacement.OwnDocument }

        )
        {
            var ( session, library ) = await StyledCitationSession();
            session.ChangeCitations( library, library with
            {
                Bibliography = new( "Izvori", Placement: placement )
            } );
            var history = session.HistoryCount;
            var prompts = 0;
            var workflow = new BibliographyWorkflow( () => session, _ =>
            {
                prompts ++;
                return Task.FromResult( prompts == 1 ? null : "Извори" );
            } );
            Assert.True( await workflow.RunAsync( null, ct: TestContext.Current.CancellationToken ) == default && session.HistoryCount == history );
            var result = await workflow.RunAsync( null, ct: TestContext.Current.CancellationToken );
            var book = session.Project.After!;
            var path = BibliographyGeneration.GeneratedIn( book, TestContext.Current.CancellationToken ) ?? "";
            Assert.True( path.Length > 0 && book.GetDocumentSource( path ).Contains( "Извори", StringComparison.Ordinal ) );
            Assert.True( placement == BibliographyPlacement.EndOfBook ? path == "b.xhtml" : path != "b.xhtml" );
            Assert.True( result is { Placed: true, AtCaret: null, Message: not null } && result.Message.Contains( path, StringComparison.Ordinal ) );
            var duplicate = await workflow.RunAsync( null, ct: TestContext.Current.CancellationToken );
            Assert.True( duplicate == new BibliographyResult( ErrorText.Format( ReferenceUiText.BibliographyAlreadyGenerated, path ) ) );
            Assert.True( prompts == 2 && session.HistoryCount == history + 1 );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.True( BibliographyGeneration.GeneratedIn( session.Project.After!, TestContext.Current.CancellationToken ) is null );
        }
    }
}
