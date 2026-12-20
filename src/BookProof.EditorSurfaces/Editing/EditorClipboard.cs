using Avalonia.Input;
using Avalonia.Interactivity;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Resolve clipboard commands against the workspace selection even when a ribbon button owns focus.</summary>
public sealed class EditorClipboard( IDesignRangeHost host,
    DocumentViews views,
    DesignRangeController ranges,
    Func<string, bool> refused,
    Func<string?> unavailable,
    Func<string, string> text,
    Func<SourceBuffer, string, int?, int?, Task> write )
{
    private SourceBuffer? ActiveBuffer => host.Session.FindBuffer( host.Session.Workspace.ActiveSide, host.Session.Workspace.ActivePath );

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration =>
        router.Register( [ "cut", "copy" ], id => CopySelectedTextAsync( id == "cut" ), id => ClipboardSelectionUnavailable( id == "cut" ) );

    public string? SelectedText => SelectedTextControl() switch
    {
        NativeCodeEditor editor => editor.SelectedText,
        TextBox box => box.SelectedText,
        SelectableTextBlock display => display.SelectedText,
        _ => null
    };

    /// <summary>
    /// The control that holds the active text selection: the Code editor, or the Design paragraph's open editor or its display.
    /// Ribbon buttons take focus when clicked, so the selection is found from the workspace rather than from the focused control.
    /// </summary>
    private Control? SelectedTextControl()
    {
        if ( ActiveBuffer is not { } buffer )
            return null;
        if ( host.UsesCode )
            return views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var editor ) && editor.SelectionLength > 0 ? editor : null;
        if ( host.Session.Workspace.ViewFor( buffer.Side, buffer.Path ).Selection?.Active.BlockIndex is not { } index
            || !views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var block ) || block is not EditableDesignParagraph paragraph )
            return null;
        if ( paragraph.Editor.IsVisible )
            return paragraph.Editor.SelectionStart != paragraph.Editor.SelectionEnd ? paragraph.Editor : null;
        return paragraph.Display.SelectionStart != paragraph.Display.SelectionEnd ? paragraph.Display : null;
    }

    /// <summary>Why the selection cannot be copied or cut: nothing is selected, or Cut would change a read-only source or a closed paragraph.</summary>
    private string? ClipboardSelectionUnavailable( bool cut ) =>
        ranges.Current is not null ? cut ? unavailable() : null : SelectedTextControl() switch
        {
            null => text( "SelectTextToCopyOrCut" ),
            _ when cut && ActiveBuffer is { ReadOnly: true } => text( "SelectAWritableRevisionXHTMLResourceFirst" ),
            SelectableTextBlock when cut => text( "OpenTheParagraphToCutText" ),
            _ => null
        };

    private async Task CopySelectedTextAsync( bool cut )
    {
        if ( refused( cut ? "cut" : "copy" ) )
            return;
        if ( ranges.Current is { } range && ActiveBuffer is { } buffer )
        {
            await CopyDesignRangeAsync( buffer, range, cut );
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
        host.Report( cut ? text( "SelectionCut" ) : text( "SelectionCopied" ) );
    }

    private async Task CopyDesignRangeAsync( SourceBuffer buffer, DocumentSelection range, bool cut )
    {
        var model = views[ buffer.Side ].SourceModel( buffer, host.Session.BookFor( buffer.Side ) );
        if ( RangeText( model, range ) is not { } selected )
            return;
        var revision = buffer.Revision;
        await write( buffer, selected.Text, selected.Anchor, selected.Active );
        if ( !cut )
        {
            host.Report( text( "SelectionCopied" ) );
            return;
        }
        if ( ReferenceEquals( ActiveBuffer, buffer ) && buffer.Revision == revision && ranges.Current == range )
        {
            await ranges.ReplaceAsync( "" );
        }
    }

    public static ( string Text, int? Anchor, int? Active )? RangeText( DesignDocument model, DocumentSelection range )
    {
        var reverse = range.Direction == SelectionDirection.Backward;
        var first = reverse ? range.Active : range.Anchor;
        var last = reverse ? range.Anchor : range.Active;
        if ( first.BlockIndex is not { } start || last.BlockIndex is not { } end || start < 0 || end >= model.Blocks.Count )
            return null;

        var lines = new List<string>();
        for ( var index = start; index <= end; index ++ )
        {
            var block = model.Blocks[ index ];
            var text = DesignDocument.EditingText( block );
            var from = index == start ? model.EditingOffset( block, first.TextOffset, first.SourceOffset ) : 0;
            var until = index == end ? model.EditingOffset( block, last.TextOffset, last.SourceOffset ) : text.Length;
            lines.Add( text[ Math.Clamp( from, 0, text.Length ) .. Math.Clamp( until, 0, text.Length ) ] );
        }

        return ( string.Join( Environment.NewLine, lines ), model.SourceOffsetAtLocation( first ), model.SourceOffsetAtLocation( last, preferPrevious: true ) );
    }

    public void AttachPasteShortcuts( Control owner, EventWork events )
    {
        owner.AddHandler( InputElement.KeyDownEvent,
            ( _, args ) => events.Start( async () =>
        {
            var paste = args.Key == Key.V && ShortcutConvention.Current.IsCommand( args.KeyModifiers ) && !args.KeyModifiers.HasFlag( KeyModifiers.Alt ) ||
                args is { Key: Key.Insert, KeyModifiers: KeyModifiers.Shift };
            if ( !paste || host.UsesCode || views[ host.Session.Workspace.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await host.ExecuteAsync( "paste" );
        } ),
            RoutingStrategies.Tunnel );
        owner.AddHandler( TextBox.PastingFromClipboardEvent,
            ( _, args ) => events.Start( async () =>
        {
            if ( args.Source is not DesignParagraphTextBox )
                return;
            args.Handled = true;
            await host.ExecuteAsync( "paste" );
        } ),
            RoutingStrategies.Bubble );
    }
}
