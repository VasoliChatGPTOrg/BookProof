namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    private readonly Guid _styleUpdateSessionId = Guid.NewGuid();

    public StyleUpdatePreview PreviewStyleUpdate( ParagraphSelection selection, string styleId, DocumentSelection? range = null, CancellationToken ct = default )
    {
        CheckParagraphSelection( selection );
        var book = Project.After!;
        var source = Open( selection.Side, selection.Path ).Draft;
        var style = BookStyles.Catalog( book ).FirstOrDefault( candidate => candidate.Id == styleId )
            ?? throw new InvalidDataException( ErrorText.TheNamedStyleNoLongerExists );
        if ( range is not null && ( range.Anchor.Side != selection.Side || range.Active.Side != selection.Side ||
            range.Anchor.Path != selection.Path || range.Active.Path != selection.Path ) )
        {
            throw new InvalidDataException( ErrorText.StyleUpdateRequiresMatchingParagraphs );
        }

        var inputs = StylePromotion.Preview( book, source, selection, range, style, ct );
        using var model = new DesignDocument( source, book, selection.Path );
        var paragraphs = model.SelectedBlockIndices( range, selection.Index ).Length;
        var consumers = book.AllDocuments.Sum( document => document.Dom.QuerySelectorAll( style.Selector ).Length );
        return new( _styleUpdateSessionId, ChangeVersion, BookRevision.Capture( book ), selection, inputs, paragraphs, consumers );
    }

    public Task UpdateStyleFromSelectionAsync( StyleUpdatePreview preview, IReadOnlyDictionary<string, string> properties, CancellationToken ct = default )
    {
        var selection = preview.Selection;
        if ( preview.SessionId != _styleUpdateSessionId || preview.Version != ChangeVersion || !preview.Revision.MatchesCurrent( Project.After ) ||
            Open( selection.Side, selection.Path ).Revision != selection.Revision || Open( selection.Side, selection.Path ).Draft != preview.Inputs.Source )
        {
            throw new BookOperationRefusedException( ErrorText.StyleUpdateTargetChanged );
        }

        var changes = DirectFormatting.ValidateProperties( properties );
        if ( changes.Keys.Any( property => !preview.Properties.Any( offered => offered.Property == property ) ) )
        {
            throw new InvalidDataException( ErrorText.StyleUpdateChooseOfferedProperties );
        }

        var inputs = preview.Inputs;
        var profile = Project.Profile;
        return RevisionTransactionAsync( ( book, token ) => StylePromotion.ApplyAsync( book, inputs, changes, profile, token ), ErrorText.StyleUpdateTargetChanged, ct );
    }

    /// <summary>Proposes a new style from the local formatting of the selected paragraphs without changing the book.</summary>
    public StyleSeed PreviewStyleFromSelection( ParagraphSelection selection, string name, DocumentSelection? range = null, CancellationToken ct = default )
    {
        CheckParagraphSelection( selection );
        return StyleSeeds.Propose( Project.After!, Open( selection.Side, selection.Path ).Draft, selection, range, ChangeVersion, name, ct );
    }

    /// <summary>
    /// Saves the proposed style with the chosen local values as one undoable transaction, after checking that the book and the
    /// paragraph's source are still the ones the proposal was read from. The paragraphs keep their current formatting.
    /// </summary>
    public async Task<NamedStyle> CreateStyleFromSelectionAsync( StyleSeed seed, string name, IReadOnlyDictionary<string, string> chosen, CancellationToken ct = default )
    {
        var selection = seed.Selection;
        if ( seed.Version != ChangeVersion || Open( selection.Side, selection.Path ).Revision != selection.Revision || Open( selection.Side, selection.Path ).Draft != seed.Source )
        {
            throw new BookOperationRefusedException( ErrorText.StyleUpdateTargetChanged );
        }

        var values = DirectFormatting.ValidateProperties( chosen );
        NamedStyle? created = null;
        await StyleTransactionAsync( book => created = StyleSeeds.Create( book, seed, name, values ), ct ).ConfigureAwait( false );
        return created!;
    }
}
