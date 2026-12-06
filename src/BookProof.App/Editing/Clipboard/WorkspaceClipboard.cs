using System.Text;
using Avalonia.Input;

namespace Vipl.BookProof.App.Editing.Clipboard;

/// <summary>Copies text and platform HTML from one short-lived native clipboard transfer.</summary>
internal sealed class WorkspaceClipboard : IWorkspaceClipboard
{
    public async Task<ClipboardContent> ReadAsync( Window owner, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var clipboard = TopLevel.GetTopLevel( owner )?.Clipboard ?? throw new InvalidOperationException( UiText.ClipboardUnavailable );
        using var data = await clipboard.TryGetDataAsync().ConfigureAwait(false);
        if ( data is null )
            return new( null, null );
        var text = await data.TryGetTextAsync().ConfigureAwait(false);
        string? html = null;
        foreach ( var format in data.Formats.Where( format => format.Identifier is "text/html" or "HTML Format" or "public.html" ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( format is DataFormat<string> characters )
            {
                html = await data.TryGetValueAsync( characters ).ConfigureAwait(false);
            }
            else if ( format is DataFormat<byte[]> binary )
            {
                var bytes = await data.TryGetValueAsync( binary ).ConfigureAwait(false);
                if ( bytes is not null )
                {
                    html = Encoding.UTF8.GetString( bytes ).TrimEnd( '\0' );
                }
            }
            if ( html is not null )
                break;
        }
        ct.ThrowIfCancellationRequested();
        return new( text, html );
    }
}
