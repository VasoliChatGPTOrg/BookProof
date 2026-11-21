namespace BookProof.Core;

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
}
