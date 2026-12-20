using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    public Task ApplySourceTransformationsAsync( IReadOnlyList<SourceFileTransformation> previews, CancellationToken ct = default ) =>
        ApplySourceTransformationsAsync( previews, null, null, ct );

    /// <summary>
    /// Writes previewed transformations as one undoable step for a feature outside Core. <paramref name="validateInputs"/>
    /// reads the staged Revision before anything is written and refuses by throwing; <paramref name="afterWrite"/> edits the
    /// written book within the same step.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">A document changed since the preview, or the edit is refused.</exception>
    public Task ApplySourceTransformationsAsync( IReadOnlyList<SourceFileTransformation> previews, Action<Book>? validateInputs,
        Func<Book, CancellationToken, Task>? afterWrite = null, CancellationToken ct = default )
    {
        if ( previews.Count == 0 )
            return Task.CompletedTask;
        var profile = Project.Profile;
        return RevisionTransactionAsync( async ( book, token ) =>
        {
            validateInputs?.Invoke( book );
            var written = await WriteTransformationsAsync( book, previews, profile, token ).ConfigureAwait( false );
            if ( afterWrite is not null )
            {
                await afterWrite( written.Book, token ).ConfigureAwait( false );
            }
            return written;
        },
            ProjectsErrors.SourceTransformationChanged,
            ct );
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
                    throw new BookOperationRefusedException( ProjectsErrors.SourceTransformationChanged );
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
