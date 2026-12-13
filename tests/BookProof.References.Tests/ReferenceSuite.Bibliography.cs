using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    private async Task BibliographyChecks()
    {
        // #393, #659: a package consumer can preview a draft without Studio. A record whose last citation
        // disappeared is omitted unless the reader explicitly chose it as an additional entry.
        await Test( "Caret bibliography reads current chapter drafts and respects explicit inclusions",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession();
                var chapter = session.Open( BookSide.Revision, "a.xhtml" );
                var draft = chapter.Draft.Replace( "(Nikolić 2020)", "", StringComparison.Ordinal );
                session.UpdateDraft( chapter, draft );
                var version = session.ChangeVersion;
                var preview = await BibliographyPreview.PrepareAsync( session, chapter.Path );
                Check( preview is { CitationCount: 2, Bibliography: { Entries.Length: 1, Unresolved: 1 } } &&
                       preview.Bibliography.Heading == ReferenceUiText.BibliographyDefaultHeading &&
                       preview.Introduction.Contains( chapter.Path, StringComparison.Ordinal ) );
                Check( session.ChangeVersion == version && chapter.Draft == draft && chapter.Modified );

                session.ChangeCitations( library, library with
                {
                    Bibliography = new( "Извори", 3 )
                    {
                        AdditionalItems = [ NikolicRecord ]
                    }
                } );
                var included = await BibliographyPreview.PrepareAsync( session, chapter.Path );
                Check( included is { CitationCount: 2, Bibliography: { Heading: "Извори", HeadingLevel: 3, Entries.Length: 2, Unresolved: 1 } } );
            } );

        // #392, #393, #659: placement without a caret reports the last editable chapter. A second request
        // must report the existing generated document without editing the book or the history.
        await Test( "A standalone bibliography preview names the destination and refuses a second generated document",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession();
                const BibliographyPlacement placement = BibliographyPlacement.OwnDocument;
                session.ChangeCitations( library, library with
                {
                    Bibliography = new( "Izvori", Placement: placement )
                } );
                var preview = await BibliographyPreview.PrepareAsync( session, null );
                Check( preview.Introduction.Contains( "b.xhtml", StringComparison.Ordinal ) && preview.CitationCount == 3 );
                var path = await session.PlaceBibliographyAsync( preview.Bibliography, placement );
                var version = session.ChangeVersion;
                try
                {
                    await BibliographyPreview.PrepareAsync( session, null );
                }
                catch ( BookOperationRefusedException refused )
                {
                    Check( refused.Message == ErrorText.Format( ErrorText.BibliographyAlreadyGenerated, path ) && session.ChangeVersion == version );
                    return;
                }
                Check( false, "The second bibliography preview was allowed" );
            } );

        // #393 and #659 (5bb213d6). Confirmation must keep the previewed entries and return
        // the heading to the editor without touching its draft, including when the caret moved.
        await Test( "Bibliography confirmation belongs to the retained caret", ConfirmBibliographyAtCaret );

        // #392, #393 and #648. A project switch or cancellation invalidates the outstanding dialog.
        // A late response must neither place a section nor publish a status in the new view.
        await Test( "Retiring a bibliography preview leaves both documents unchanged", RetireBibliographyPreview );

        // #392, #393 and #659. Only a confirmed placement creates an Undo step. Report a duplicate
        // before opening a second heading dialog, just as the editor did in 5bb213d6.
        await Test( "Whole-book bibliography placement confirms once and undoes in one step", ConfirmBibliographyPlacement );
    }

    private static async Task ConfirmBibliographyAtCaret()
    {
        var ( session, _ ) = await StyledCitationSession();
        var chapter = session.Open( BookSide.Revision, "a.xhtml" );
        var version = session.ChangeVersion;
        var current = true;
        var caret = new BibliographyCaret( chapter.Path, () => current );
        var workflow = new BibliographyWorkflow( () => session,
            preview =>
        {
            Check( preview.CitationCount == 3 && preview.Introduction.Contains( chapter.Path, StringComparison.Ordinal ) );
            return Task.FromResult<string?>( "Извори" );
        } );
        var result = await workflow.RunAsync( caret );
        Check( result is { AtCaret: { Heading: "Извори", Entries.Length: 2 }, Placed: false, Message: null } );

        var moved = new BibliographyWorkflow( () => session, _ =>
        {
            current = false;
            return Task.FromResult<string?>( "Izvori" );
        } );
        Check( await moved.RunAsync( caret ) == new BibliographyResult( ReferenceUiText.BibliographyContextChanged ) );
        Check( await workflow.RunAsync( caret ) == default );
        Check( session.ChangeVersion == version && !chapter.Modified );
    }

    private static async Task RetireBibliographyPreview()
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
        Check( await replaced.RunAsync( null ) == default && active != session && active.HistoryCount == 0 );

        var changed = new BibliographyWorkflow( () => session, _ =>
        {
            session.Touch();
            return Task.FromResult<string?>( "Sources" );
        } );
        Check( await changed.RunAsync( null ) == new BibliographyResult( ReferenceUiText.BibliographyContextChanged ) );

        using var cancellation = new CancellationTokenSource();
        var cancelled = new BibliographyWorkflow( () => session, _ =>
        {
            cancellation.Cancel();
            return Task.FromResult<string?>( "Sources" );
        } );
        Check( await cancelled.RunAsync( null, cancellation.Token ) == default );
        Check( session.HistoryCount == history && ReferenceEquals( active.Project.After, session.Project.After ) );
        Check( BibliographyGeneration.GeneratedIn( session.Project.After! ) is null );
    }

    private static async Task ConfirmBibliographyPlacement()
    {
        foreach ( var placement in new[] { BibliographyPlacement.EndOfBook, BibliographyPlacement.OwnDocument } )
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
            Check( await workflow.RunAsync( null ) == default && session.HistoryCount == history );
            var result = await workflow.RunAsync( null );
            var book = session.Project.After!;
            var path = BibliographyGeneration.GeneratedIn( book ) ?? "";
            Check( path.Length > 0 && book.GetDocumentSource( path ).Contains( "Извори", StringComparison.Ordinal ) );
            Check( placement == BibliographyPlacement.EndOfBook ? path == "b.xhtml" : path != "b.xhtml" );
            Check( result is { Placed: true, AtCaret: null, Message: not null } && result.Message.Contains( path, StringComparison.Ordinal ) );
            var duplicate = await workflow.RunAsync( null );
            Check( duplicate == new BibliographyResult( ErrorText.Format( ErrorText.BibliographyAlreadyGenerated, path ) ) );
            Check( prompts == 2 && session.HistoryCount == history + 1 );
            await session.UndoAsync();
            Check( BibliographyGeneration.GeneratedIn( session.Project.After! ) is null );
        }
    }
}
