namespace Vipl.BookProof.App.Editing.Clipboard;

internal interface IWorkspaceClipboard
{
    Task<ClipboardContent> ReadAsync( Window owner, CancellationToken ct );
}
