namespace BookProof.Core;

public sealed record ParagraphSelection( BookSide Side, string Path, int Index, int Revision );

public sealed partial class EditingSession
{
    public Task ApplyStyleAsync( ParagraphSelection selection, string styleId, CancellationToken ct = default )
    {
        if ( selection.Side != BookSide.Revision )
        {
            throw new InvalidOperationException( ErrorText.TheOriginalIsReadOnly );
        }

        var buffer = Open( selection.Side, selection.Path );
        if ( buffer.Revision != selection.Revision )
        {
            throw new InvalidOperationException( ErrorText.TheParagraphSelectionIsStaleSelectItAgain );
        }

        if ( buffer.Error is not null )
        {
            throw new InvalidDataException( ErrorText.FixTheXHTMLDraftBeforeApplyingAParagraphStyle );
        }

        var style = BookStyles.Catalog( Project.After! ).FirstOrDefault( s => s.Id == styleId ) ?? throw new InvalidDataException( ErrorText.TheNamedStyleNoLongerExists );
        return StyleTransactionAsync( book => BookStyles.Apply( book, selection.Path, selection.Index, style ), ct );
    }

    public Task ModifyStyleAsync( NamedStyle style, CancellationToken ct = default )
    {
        var validated = BookStyles.Validate( style );
        return StyleTransactionAsync( book => BookStyles.Save( book, validated ), ct );
    }

    private Task StyleTransactionAsync( Action<Book> edit, CancellationToken ct ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        edit( book );
        return Task.CompletedTask;
    }, ErrorText.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
}
