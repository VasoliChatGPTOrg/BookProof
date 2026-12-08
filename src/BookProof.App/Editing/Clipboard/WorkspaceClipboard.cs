using System.Text;
using Avalonia.Input;

namespace Vipl.BookProof.App.Editing.Clipboard;

/// <summary>Reads text and platform HTML from one short-lived native clipboard transfer, and writes plain text.</summary>
internal sealed class WorkspaceClipboard : IWorkspaceClipboard
{
    public async Task<ClipboardContent> ReadAsync( Window owner, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var clipboard = TopLevel.GetTopLevel( owner )?.Clipboard ?? throw new InvalidOperationException( UiText.ClipboardUnavailable );
        using var data = await clipboard.TryGetDataAsync();
        if ( data is null )
            return new( null, null );
        var text = await data.TryGetTextAsync();
        string? html = null;
        foreach ( var format in data.Formats.Where( format => format.Identifier is "text/html" or "HTML Format" or "public.html" ) )
        {
            ct.ThrowIfCancellationRequested();
            switch ( format )
            {
                case DataFormat<string> characters:
                    html = await data.TryGetValueAsync( characters );
                    break;
                case DataFormat<byte[]> binary:
                    var bytes = await data.TryGetValueAsync( binary );
                    if ( bytes is not null )
                    {
                        html = Encoding.UTF8.GetString( bytes ).TrimEnd( '\0' );
                    }
                    break;
            }
            if ( html is not null )
                break;
        }
        ct.ThrowIfCancellationRequested();
        return new( text, html );
    }

    public async Task WriteTextAsync( Window owner, string text )
    {
        var clipboard = TopLevel.GetTopLevel( owner )?.Clipboard ?? throw new InvalidOperationException( UiText.ClipboardUnavailable );
        var item = new DataTransferItem();
        item.SetText( text );
        var data = new DataTransfer();
        data.Add( item );
        await clipboard.SetDataAsync( data );
    }
}
