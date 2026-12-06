using Avalonia.Input;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private async Task CopyDesignRangeAsync( SourceBuffer buffer, DocumentSelection range, bool cut )
    {
        var clipboard = Clipboard ?? throw new InvalidOperationException( UiText.ClipboardUnavailable );
        var model = SourceLocationModel( buffer );
        var reverse = range.Direction == SelectionDirection.Backward;
        var first = reverse ? range.Active : range.Anchor;
        var last = reverse ? range.Anchor : range.Active;
        if ( first.BlockIndex is not { } start || last.BlockIndex is not { } end || start < 0 || end >= model.Blocks.Count )
            return;

        var lines = new List<string>();
        for ( var index = start; index <= end; index ++ )
        {
            var block = model.Blocks[ index ];
            var text = DesignDocument.EditingText( block );
            var from = index == start ? model.EditingOffset( block, first.TextOffset, first.SourceOffset ) : 0;
            var until = index == end ? model.EditingOffset( block, last.TextOffset, last.SourceOffset ) : text.Length;
            lines.Add( text[ Math.Clamp( from, 0, text.Length ) .. Math.Clamp( until, 0, text.Length ) ] );
        }

        var item = new DataTransferItem();
        item.SetText( string.Join( Environment.NewLine, lines ) );
        if ( buffer.Error is null && model.SourceOffsetAtLocation( first ) is { } anchor &&
            model.SourceOffsetAtLocation( last, preferPrevious: true ) is { } active &&
            SourceParagraphKeys.CopyBlockMarkup( buffer.Draft, anchor, active ) is { } html )
        {
            item.Set( DataFormat.CreateStringPlatformFormat( OperatingSystem.IsMacOS() ? "public.html" : "text/html" ), html );
        }
        var data = new DataTransfer();
        data.Add( item );
        await clipboard.SetDataAsync( data ).ConfigureAwait(false);
        if ( cut && CurrentDesignRange == range )
        {
            await ReplaceDesignRangeAsync( "" ).ConfigureAwait(false);
        }
        else if ( !cut )
        {
            GlobalStatus.Text = UiText.SelectionCopied;
        }
    }
}
