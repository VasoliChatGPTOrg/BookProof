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
    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration =>
        router.Register( [ "cut", "copy" ], id => CopySelectedTextAsync( id == "cut" ), id => ClipboardSelectionUnavailable( id == "cut" ) );

    public string? SelectedText => RecycledSelection() is var ( buffer, selection )
        ? selection.Direction is SelectionDirection.None ? null : RangeText( SourceModel( buffer ), selection )?.Text
        : SelectedTextControl() switch
        {
            NativeCodeEditor editor => editor.SelectedText,
            TextBox box => box.SelectedText,
            SelectableTextBlock display => display.SelectedText,
            _ => null
        };

    /// <summary>
    /// The active selection when it is in a paragraph whose controls the viewport recycled. A question about the selection is answered from the workspace then:
    /// the controls that it made again stayed outside the viewport until the reader scrolled.
    /// </summary>
    private ( SourceBuffer Buffer, DocumentSelection Selection )? RecycledSelection() =>
        host is { UsesCode: false, Session.ActiveBuffer: { } buffer }
            && host.Session.Workspace.ViewFor( buffer.Side, buffer.Path ).Selection is { Active.BlockIndex: { } index } selection
            && views[ buffer.Side ].TryGetLaidOutDesignBlock( ( buffer.Path, index ), out var block ) && block is DeferredDesignParagraph { Child: null }
            ? ( buffer, selection ) : null;

    /// <summary>
    /// The control that holds the active text selection: the Code editor, or the Design paragraph's open editor or its display.
    /// Ribbon buttons take focus when clicked, so the selection is found from the workspace rather than from the focused control.
    /// </summary>
    private Control? SelectedTextControl()
    {
        if ( host.Session.ActiveBuffer is not { } buffer )
            return null;
        if ( host.UsesCode )
            return views.CodeInUse( host.Session.Workspace, buffer ) is { SelectionLength: > 0 } editor ? editor : null;
        if ( host.Session.Workspace.ViewFor( buffer.Side, buffer.Path ).Selection?.Active.BlockIndex is not { } index
            || !views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var block ) || block is not EditableDesignParagraph paragraph )
            return null;
        if ( paragraph.Editor.IsVisible )
            return paragraph.Editor.SelectionStart != paragraph.Editor.SelectionEnd ? paragraph.Editor : null;
        return paragraph.Display.SelectionStart != paragraph.Display.SelectionEnd ? paragraph.Display : null;
    }

    /// <summary>Why the selection cannot be copied or cut: nothing is selected, or Cut would change a read-only source or a closed paragraph.</summary>
    private string? ClipboardSelectionUnavailable( bool cut )
    {
        if ( ranges.Current is not null )
            return cut ? unavailable() : null;
        var recycled = RecycledSelection();
        var control = recycled is null ? SelectedTextControl() : null;
        if ( control is null && recycled?.Selection.Direction is null or SelectionDirection.None )
            return text( "SelectTextToCopyOrCut" );
        if ( !cut )
            return null;
        if ( host.Session.ActiveBuffer is { ReadOnly: true } )
            return text( "SelectAWritableRevisionXHTMLResourceFirst" );
        return control is NativeCodeEditor or TextBox ? null : text( "OpenTheParagraphToCutText" );
    }

    private async Task CopySelectedTextAsync( bool cut )
    {
        if ( refused( cut ? "cut" : "copy" ) )
            return;
        if ( ranges.Current is { } range && host.Session.ActiveBuffer is { } buffer )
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
        var model = SourceModel( buffer );
        if ( RangeText( model, range ) is not { } selected )
            return;
        var revision = buffer.Revision;
        await write( buffer, selected.Text, selected.Anchor, selected.Active );
        if ( !cut )
        {
            host.Report( text( "SelectionCopied" ) );
            return;
        }
        if ( ReferenceEquals( host.Session.ActiveBuffer, buffer ) && buffer.Revision == revision && ranges.Current == range )
        {
            await ranges.ReplaceAsync( "" );
        }
    }

    private DesignDocument SourceModel( SourceBuffer buffer ) => views[ buffer.Side ].SourceModel( buffer, host.Session.BookFor( buffer.Side ) );

    private static ( string Text, int? Anchor, int? Active )? RangeText( DesignDocument model, DocumentSelection range )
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
            if ( !paste || host.UsesCode || !views[ host.Session.Workspace.ActiveSide ].HasKeyboard )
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
