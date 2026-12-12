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
    }
}
