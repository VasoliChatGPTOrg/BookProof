namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>
    /// Replaces the bytes of a binary image or font in the revision at its own path as one undoable transaction.
    /// References and the manifest keep naming the same resource, so nothing else changes.
    /// </summary>
    public Task ReplaceResourceAsync( string path, ImmutableArray<byte> bytes, CancellationToken ct = default )
        => RevisionTransactionAsync( ( book, _ ) =>
        {
            var resource = book.GetResource( path );
            ResourceReplacement.Validate( resource, book.Resources[ path ].AsSpan(), bytes.AsSpan() );
            book.Resources[ path ] = bytes;
            return Task.CompletedTask;
        },
            ErrorText.Format( ErrorText.TheRevisionChangedBeforeWasReplaced, path ),
            ct );
}
