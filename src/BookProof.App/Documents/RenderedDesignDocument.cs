using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using IPointer = Avalonia.Input.IPointer;

namespace Vipl.BookProof.App.Documents;

internal sealed class RenderedDesignDocument( SourceBuffer buffer, Book? book ) : IDisposable
{
    private int _revision = buffer.Revision;

    internal SourceBuffer Buffer { get; } = buffer;

    internal DesignDocument Model { get; } = new( buffer.ValidPreview, book, buffer.Path );

    internal DesignImages Images { get; } = new( book, buffer.Path );

    internal Dictionary<int, Control> Blocks { get; } = [];

    internal bool IsOpen { get; private set; } = true;

    internal bool IsCurrent => IsOpen && _revision == Buffer.Revision;

    internal void AcceptRevision() => _revision = Buffer.Revision;

    internal bool OwnsControl( int index, Control control )
    {
        var block = Blocks.GetValueOrDefault( index );
        if ( block is DeferredDesignParagraph deferred )
        {
            block = deferred.Child;
        }
        return ReferenceEquals( block, control ) || block is EditableDesignParagraph paragraph &&
            ( ReferenceEquals( paragraph.Display, control ) || ReferenceEquals( paragraph.Editor, control ) );
    }

    public void Dispose()
    {
        if ( !IsOpen )
            return;
        IsOpen = false;
        Images.Dispose();
        Model.Dispose();
    }
}

internal sealed class EditableDesignParagraph : Grid
{
    internal SelectableTextBlock Display { get; }
    internal TextBox Editor { get; }

    private readonly Func<int, int?, int> _editingOffset;

    internal EditableDesignParagraph( SelectableTextBlock display, TextBox editor, Func<bool> canEdit, Func<int, int?, int> editingOffset )
    {
        _editingOffset = editingOffset;
        Display = display;
        Editor = editor;
        Tag = display.Tag;
        Children.Add( display );
        Children.Add( editor );
        ToolTip.SetTip( this, UiText.EditDesignParagraphHelp );
        AutomationProperties.SetHelpText( display, UiText.EditDesignParagraphHelp );
        ( IPointer Pointer, int Offset )? click = null;
        display.AddHandler( PointerPressedEvent, RememberPress, RoutingStrategies.Tunnel, true );
        display.AddHandler( PointerReleasedEvent, EditAtPointer, RoutingStrategies.Bubble, true );
        display.AddHandler( KeyDownEvent, EditSelection, RoutingStrategies.Tunnel, true );
        return;

        void RememberPress( object? sender, PointerPressedEventArgs args )
        {
            click = args.KeyModifiers == KeyModifiers.None && args.GetCurrentPoint( display ).Properties.IsLeftButtonPressed && canEdit()
                ? ( args.Pointer, DesignTextSelection.EditorOffsetAt( display, args.GetPosition( display ) ) ) : null;
        }

        void EditAtPointer( object? sender, PointerReleasedEventArgs args )
        {
            var press = click;
            click = null;
            if ( args.Handled || press is not { } start || start.Pointer != args.Pointer || args.InitialPressMouseButton != MouseButton.Left ||
                args.KeyModifiers != KeyModifiers.None || display.SelectionStart != display.SelectionEnd || !canEdit() )
                return;
            var offset = DesignTextSelection.EditorOffsetAt( display, args.GetPosition( display ) );
            if ( start.Offset != offset )
                return;
            OpenAtOffsets( offset, offset );
            args.Handled = true;
        }

        void EditSelection( object? sender, KeyEventArgs args )
        {
            if ( args.Key != Key.F2 || args.KeyModifiers != KeyModifiers.None || !canEdit() )
                return;
            var anchor = DesignTextSelection.EditorOffset( display, display.SelectionStart );
            var caret = DesignTextSelection.EditorOffset( display, display.SelectionEnd );
            OpenAtOffsets( anchor, caret );
            args.Handled = true;
        }
    }

    internal static SelectableTextBlock? DisplayOf( Control? target ) => target is EditableDesignParagraph editable ? editable.Display : target as SelectableTextBlock;

    internal void OpenEditor( int anchor, int caret, int? anchorSource = null, int? caretSource = null ) =>
        OpenAtOffsets( _editingOffset( anchor, anchorSource ), _editingOffset( caret, caretSource ) );

    private void OpenAtOffsets( int anchor, int caret )
    {
        Display.IsVisible = false;
        Editor.IsVisible = true;
        Editor.Focus();
        Editor.CaretIndex = caret;
        Editor.SelectionStart = anchor;
        Editor.SelectionEnd = caret;
    }
}
