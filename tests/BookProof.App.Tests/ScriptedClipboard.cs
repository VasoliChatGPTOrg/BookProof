using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.App.Tests;

internal sealed class ScriptedClipboard : IWorkspaceClipboard
{
    internal ClipboardContent Content { get; set; } = new( null, null );
    internal Func<Task<ClipboardContent>>? Read { get; set; }
    internal int Reads { get; private set; }

    /// <summary>The texts written, in order; #608 quotations are copied through it.</summary>
    internal List<string> Written { get; } = [];

    public Task<ClipboardContent> ReadAsync( Window owner, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        Reads ++;
        return Read?.Invoke() ?? Task.FromResult( Content );
    }

    public Task WriteTextAsync( Window owner, string text )
    {
        Written.Add( text );
        return Task.CompletedTask;
    }
}
