namespace Vipl.BookProof.App.Editing.Clipboard;

internal interface IWorkspaceClipboard
{
    Task<ClipboardContent> ReadAsync( Window owner, CancellationToken ct );

    /// <summary>Puts plain text on the clipboard, such as a quotation with its reference locator (#608).</summary>
    Task WriteTextAsync( Window owner, string text );
}
