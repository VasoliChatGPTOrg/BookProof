using Avalonia.Input;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private EditorClipboard ClipboardCommands => field ??= new( new DesignRangeHost( this ), Views, DesignRanges,
        CommandRefused, ContentEditingUnavailable, UiText.Lookup, WriteDesignRangeAsync );

    private void RegisterClipboardCommands() => ClipboardCommands.Register( _commandRouter );

    private void AttachPasteShortcuts() => ClipboardCommands.AttachPasteShortcuts( this, Events );

    private async Task WriteDesignRangeAsync( SourceBuffer buffer, string selected, int? start, int? end )
    {
        var clipboard = Clipboard ?? throw new InvalidOperationException( UiText.ClipboardUnavailable );
        var item = new DataTransferItem();
        item.SetText( selected );
        if ( buffer.Error is null && start is { } anchor && end is { } active &&
            SourceParagraphKeys.CopyBlockMarkup( buffer.Draft, anchor, active ) is { } html )
        {
            item.Set( DataFormat.CreateStringPlatformFormat( OperatingSystem.IsMacOS() ? "public.html" : "text/html" ), html );
        }
        var data = new DataTransfer();
        data.Add( item );
        await clipboard.SetDataAsync( data );
    }
}
