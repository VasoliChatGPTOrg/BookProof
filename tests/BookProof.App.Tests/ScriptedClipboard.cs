namespace Vipl.BookProof.App.Tests;

internal sealed class ScriptedClipboard : IWorkspaceClipboard
{
    internal ClipboardContent Content { get; set; } = new( null, null );
    internal Func<Task<ClipboardContent>>? Read { get; set; }
    internal int Reads { get; private set; }

    public Task<ClipboardContent> ReadAsync( Window owner, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        Reads ++;
        return Read?.Invoke() ?? Task.FromResult( Content );
    }
}
