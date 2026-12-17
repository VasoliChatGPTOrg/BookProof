using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// Promoting local formatting to named styles in an editing session: updating a style from the selected paragraphs and
/// creating a style from them. Each preview changes nothing; each change is one undoable revision transaction that
/// refuses when the book, the paragraph or its source changed since the preview was read.
/// </summary>
public static class StylePromotionSession
{
    extension( EditingSession session )
    {
        /// <summary>Offers the local properties of the selected paragraphs for promotion to their named style.</summary>
        public StyleUpdatePreview PreviewStyleUpdate( ParagraphSelection selection, string styleId, DocumentSelection? range = null, CancellationToken ct = default )
        {
            session.CheckParagraphSelection( selection );
            var book = session.Project.After!;
            var source = session.Open( selection.Side, selection.Path ).Draft;
            var style = BookStyles.Catalog( book ).FirstOrDefault( candidate => candidate.Id == styleId )
                ?? throw new InvalidDataException( StyleEngineErrors.TheNamedStyleNoLongerExists );
            if ( range is not null && ( range.Anchor.Side != selection.Side || range.Active.Side != selection.Side ||
                range.Anchor.Path != selection.Path || range.Active.Path != selection.Path ) )
            {
                throw new InvalidDataException( FormattingText.StyleUpdateRequiresMatchingParagraphs );
            }

            var inputs = StylePromotion.Preview( book, source, selection, range, style, ct );
            using var model = new DesignDocument( source, book, selection.Path );
            var paragraphs = model.SelectedBlockIndices( range, selection.Index ).Length;
            var consumers = book.AllDocuments.Sum( document => document.Dom.QuerySelectorAll( style.Selector ).Length );
            return new( session.Id, session.ChangeVersion, BookRevision.Capture( book ), selection, inputs, paragraphs, consumers );
        }

        /// <summary>Saves the chosen offered properties in the style and removes the local declarations they make redundant.</summary>
        public Task UpdateStyleFromSelectionAsync( StyleUpdatePreview preview, IReadOnlyDictionary<string, string> properties, CancellationToken ct = default )
        {
            var selection = preview.Selection;
            var buffer = session.Open( selection.Side, selection.Path );
            if ( preview.SessionId != session.Id || preview.Version != session.ChangeVersion || !preview.Revision.MatchesCurrent( session.Project.After ) ||
                buffer.Revision != selection.Revision || buffer.Draft != preview.Inputs.Source )
            {
                throw new BookOperationRefusedException( StyleEngineErrors.StyleUpdateTargetChanged );
            }

            var changes = DirectFormatting.ValidateProperties( properties );
            if ( changes.Keys.Any( property => !preview.Properties.Any( offered => offered.Property == property ) ) )
            {
                throw new InvalidDataException( FormattingText.StyleUpdateChooseOfferedProperties );
            }

            var inputs = preview.Inputs;
            var profile = session.Project.Profile;
            return session.EditRevisionAsync( ( book, token ) => StylePromotion.ApplyAsync( book, inputs, changes, profile, token ), StyleEngineErrors.StyleUpdateTargetChanged, ct );
        }

        /// <summary>Proposes a new style from the local formatting of the selected paragraphs without changing the book.</summary>
        public StyleSeed PreviewStyleFromSelection( ParagraphSelection selection, string name, DocumentSelection? range = null, CancellationToken ct = default )
        {
            session.CheckParagraphSelection( selection );
            return StyleSeeds.Propose( session.Project.After!, session.Open( selection.Side, selection.Path ).Draft, selection, range, session.ChangeVersion, name, ct );
        }

        /// <summary>
        /// Saves the proposed style with the chosen local values as one undoable transaction, after checking that the book and the
        /// paragraph's source are still the ones the proposal was read from. The paragraphs keep their current formatting.
        /// </summary>
        public async Task<NamedStyle> CreateStyleFromSelectionAsync( StyleSeed seed, string name, IReadOnlyDictionary<string, string> chosen, CancellationToken ct = default )
        {
            var selection = seed.Selection;
            var buffer = session.Open( selection.Side, selection.Path );
            if ( seed.Version != session.ChangeVersion || buffer.Revision != selection.Revision || buffer.Draft != seed.Source )
            {
                throw new BookOperationRefusedException( StyleEngineErrors.StyleUpdateTargetChanged );
            }

            var values = DirectFormatting.ValidateProperties( chosen );
            NamedStyle? created = null;
            await session.EditRevisionAsync( book => created = StyleSeeds.Create( book, seed, name, values ), StyleEngineErrors.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
            return created!;
        }
    }
}
