namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    public Task ApplySourceTransformationsAsync( IReadOnlyList<SourceFileTransformation> previews, CancellationToken ct = default )
    {
        if ( previews.Count == 0 )
            return Task.CompletedTask;
        var profile = Project.Profile;
        return RevisionTransactionAsync( async ( book, token ) =>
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
        },
            ErrorText.SourceTransformationChanged,
            ct );
    }
}
