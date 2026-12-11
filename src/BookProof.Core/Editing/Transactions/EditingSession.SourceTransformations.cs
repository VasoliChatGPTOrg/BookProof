namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    public Task ApplySourceTransformationsAsync( IReadOnlyList<SourceFileTransformation> previews, CancellationToken ct = default ) =>
        ApplySourceTransformationsAsync( previews, null, ct );

    private Task ApplySourceTransformationsAsync( IReadOnlyList<SourceFileTransformation> previews, Action<Book>? validateInputs, CancellationToken ct )
    {
        if ( previews.Count == 0 )
            return Task.CompletedTask;
        var profile = Project.Profile;
        return RevisionTransactionAsync( ( book, token ) =>
        {
            validateInputs?.Invoke( book );
            return WriteTransformationsAsync( book, previews, profile, token );
        }, ErrorText.SourceTransformationChanged, ct );
    }

    /// <summary>Writes previewed transformations into the staged Revision, refusing any whose document changed since the preview.</summary>
    private static async Task<RevisionEdit> WriteTransformationsAsync( Book book, IReadOnlyList<SourceFileTransformation> previews, ValidationProfile profile,
        CancellationToken token )
    {
        {
            var edited = new List<SourceFileTransformation>();
            foreach ( var preview in previews )
            {
                token.ThrowIfCancellationRequested();
                if ( book.FindDocument( preview.Path ) is null || book.GetDocumentSource( preview.Path ) != preview.Before )
                {
                    throw new BookOperationRefusedException( ErrorText.SourceTransformationChanged );
                }
                if ( preview.Before != preview.After )
                {
                    edited.Add( preview );
                }
            }
            var findings = EditConformance.Findings( book, profile, token );
            var updated = await book.ApplyTextSourcesAsync( edited.Select( preview => new TextResourceEdit( preview.Path, preview.After ) ), token ).ConfigureAwait( false );
            EditConformance.ThrowIfIntroduced( findings, updated, profile, token );
            return new RevisionEdit( updated, [ .. edited ] );
        }
    }
}
