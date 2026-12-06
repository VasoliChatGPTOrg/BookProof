using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterClipboardCommands() => _commandRouter.Register( [ "cut", "copy" ], id => CopySelectedTextAsync( id == "cut" ), id => ClipboardSelectionUnavailable( id == "cut" ) );

    /// <summary>
    /// The control that holds the active text selection: the Code editor, or the Design paragraph's open editor or its display.
    /// Ribbon buttons take focus when clicked, so the selection is found from the workspace rather than from the focused control.
    /// </summary>
    private Control? SelectedTextControl()
    {
        if ( ActiveBuffer is not { } buffer )
            return null;
        if ( ContentUsesCode )
            return Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var editor ) && editor.SelectionLength > 0 ? editor : null;
        if ( State.ViewFor( buffer.Side, buffer.Path ).Selection?.Active.BlockIndex is not { } index
            || !Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var block ) || block is not EditableDesignParagraph paragraph )
            return null;
        if ( paragraph.Editor.IsVisible )
            return paragraph.Editor.SelectionStart != paragraph.Editor.SelectionEnd ? paragraph.Editor : null;
        return paragraph.Display.SelectionStart != paragraph.Display.SelectionEnd ? paragraph.Display : null;
    }

    /// <summary>Why the selection cannot be copied or cut: nothing is selected, or Cut would change a read-only source or a closed paragraph.</summary>
    private string? ClipboardSelectionUnavailable( bool cut ) =>
        CurrentDesignRange is not null ? ( cut ? ContentEditingUnavailable() : null ) : SelectedTextControl() switch
        {
            null => UiText.SelectTextToCopyOrCut,
            _ when cut && ActiveBuffer is { ReadOnly: true } => UiText.SelectAWritableRevisionXHTMLResourceFirst,
            SelectableTextBlock when cut => UiText.OpenTheParagraphToCutText,
            _ => null
        };

    private async Task CopySelectedTextAsync( bool cut )
    {
        if ( CommandRefused( cut ? "cut" : "copy" ) )
            return;
        if ( CurrentDesignRange is { } range && ActiveBuffer is { } buffer )
        {
            await CopyDesignRangeAsync( buffer, range, cut ).ConfigureAwait(false);
            return;
        }
        switch ( SelectedTextControl() )
        {
            case NativeCodeEditor editor when cut:
                editor.Cut();
                break;
            case NativeCodeEditor editor:
                editor.Copy();
                break;
            case TextBox box when cut:
                box.Cut();
                break;
            case TextBox box:
                box.Copy();
                break;
            case SelectableTextBlock display:
                display.Copy();
                break;
        }
        GlobalStatus.Text = cut ? UiText.SelectionCut : UiText.SelectionCopied;
    }
}
