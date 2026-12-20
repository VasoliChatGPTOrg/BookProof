using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.References;

/// <summary>The project bibliography and its destination as shown before an insertion is confirmed.</summary>
public sealed record BibliographyPreview( GeneratedBibliography Bibliography, string Introduction, int CitationCount )
{
    public static BibliographySettings Settings( CitationLibrary library ) =>
        library.Bibliography ?? new( ReferenceUiText.BibliographyDefaultHeading );

    /// <summary>
    /// At a caret only the target draft will change. Whole-book placement instead stages every draft with
    /// the transaction's validation policy. Both use the project's citation style and explicit inclusions.
    /// </summary>
    public static async Task<BibliographyPreview> PrepareAsync( EditingSession session, string? caretDocument, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var library = session.Project.Citations;
        var revision = session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );
        var settings = Settings( library );
        var atCaret = settings.Placement == BibliographyPlacement.Caret;
        var destination = atCaret ? caretDocument : revision.Documents.LastOrDefault( document => revision.CanEditSource( document.Path ) )?.Path;
        if ( destination is null )
        {
            throw new BookOperationRefusedException( ReferenceUiText.BibliographyNeedsEditableDocument );
        }

        var ( scope, existing ) = atCaret ? await InspectCaretAsync( session, destination, ct ).ConfigureAwait( false ) :
            await session.InspectBibliographyPlacementAsync( ct ).ConfigureAwait( false );
        return await Task.Run( () =>
        {
            // A caret edit cannot commit a pending deletion in another document. The committed book must
            // also be free of a bibliography; whole-book placement already checked the staged revision.
            var duplicate = atCaret ? BibliographyGeneration.GeneratedIn( revision, ct ) ?? existing : existing;
            if ( duplicate is not null )
            {
                throw new BookOperationRefusedException( ReferenceUiText.Format( ReferenceUiText.BibliographyAlreadyGenerated, duplicate ) );
            }

            var choice = CitationStyles.Choice( library, ct );
            // A bibliography in a document of its own goes into a new document, which takes the book's language.
            var holder = settings.Placement == BibliographyPlacement.OwnDocument ? null : SourceXml.Read( revision.GetDocumentSource( destination ), ct );
            var language = BibliographyGeneration.Language( choice, revision, holder );
            var bibliography = BibliographyGeneration.Prepare( scope, choice, settings.Heading, settings.HeadingLevel, language, ct );
            var intro = settings.Placement switch
            {
                BibliographyPlacement.EndOfBook => ReferenceUiText.BibliographyIntroEndOfBook,
                BibliographyPlacement.OwnDocument => ReferenceUiText.BibliographyIntroOwnDocument,
                _ => ReferenceUiText.BibliographyIntro
            };
            return new BibliographyPreview( bibliography, ReferenceUiText.Format( intro, choice.Option.Title, destination ), scope.Occurrences.Length );
        },
            ct ).ConfigureAwait( false );
    }

    private static async Task<( CitationScope Scope, string? Existing )> InspectCaretAsync( EditingSession session, string destination, CancellationToken ct )
    {
        // Capture both draft inputs before yielding. Insertion checks the target draft itself at the retained caret.
        var scope = session.CollectDraftCitationsAsync( ct );
        var pending = session.FindBibliographyInDraftsAsync( destination, ct );
        await Task.WhenAll( scope, pending ).ConfigureAwait( false );
        return ( await scope, await pending );
    }
}
