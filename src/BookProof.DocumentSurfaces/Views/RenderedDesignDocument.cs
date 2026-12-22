using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using IPointer = Avalonia.Input.IPointer;

namespace Vipl.BookProof.DocumentSurfaces;

public sealed class RenderedDesignDocument( SourceBuffer buffer, Book? book ) : IDisposable
{
    private int _revision = buffer.Revision;

    public SourceBuffer Buffer { get; } = buffer;

    public DesignDocument Model { get; } = new( buffer.ValidPreview, book, buffer.Path );

    public DesignImages Images { get; } = new( book, buffer.Path );

    public Dictionary<int, Control> Blocks { get; } = [];

    public IEnumerable<( ( string Path, int Index ) Key, Control Value )> DesignBlocks => Blocks.Select( block => ( ( Buffer.Path, block.Key ),
        block.Value is DeferredDesignParagraph { Child: { } child } ? child : block.Value ) );

    public Control? RealizeBlock( int index )
    {
        var block = Blocks.GetValueOrDefault( index );
        if ( block is not DeferredDesignParagraph deferred )
            return block;
        var unloaded = deferred.Child is null;
        block = deferred.Realize();
        if ( unloaded )
        {
            deferred.UpdateLayout();
        }
        return block;
    }

    public Control? ScrollDesignBlock( ScrollViewer? scroll, int index, double fraction )
    {
        if ( scroll is null || DesignBlockOffset( scroll, index, fraction ) is not { } offset )
            return null;
        scroll.Offset = new( scroll.Offset.X, offset );
        var target = RealizeBlock( index );
        if ( target is not null && scroll.Content is DocumentFlowPanel flow && offset < scroll.Extent.Height - scroll.Viewport.Height )
        {
            flow.RememberColumnBlock( target, fraction );
        }
        return target;
    }

    /// <summary>
    /// The Design viewport offset that shows a block with the given share of it above the viewport, within the scrollable
    /// range; it realizes a deferred paragraph so the offset is measured on its laid-out height.
    /// </summary>
    public double? DesignBlockOffset( ScrollViewer? scroll, int index, double fraction )
    {
        if ( scroll is not { Content: DocumentFlowPanel flow } ||
             RealizeBlock( index ) is not { } target || !target.GetVisualAncestors().Contains( flow ) )
            return null;
        var offset = ( target.TranslatePoint( default, flow )?.Y ?? 0 ) + fraction * target.Bounds.Height;
        return Math.Clamp( offset, 0, Math.Max( 0, scroll.Extent.Height - scroll.Viewport.Height ) );
    }

    public bool IsOpen { get; private set; } = true;

    public bool IsCurrent => IsOpen && _revision == Buffer.Revision;

    private sealed record Projection( ImmutableArray<ReadingAnnotation> Annotations, string? BookName, ImmutableArray<AnnotationSpan> Spans );

    private Projection? _projection;

    public void AcceptRevision()
    {
        _revision = Buffer.Revision;
        _projection = null;
    }

    /// <summary>Deferred paragraphs and margin notes share the same projection until the draft or annotation list changes.</summary>
    public ImmutableArray<AnnotationSpan> AnnotationSpans( EditingSession session )
    {
        var workspace = session.Workspace;
        if ( !workspace.AnnotationDisplay.Shown || workspace.Annotations.IsEmpty )
        {
            _projection = null;
            return [];
        }

        var name = session.BookFor( Buffer.Side )?.Name;
        if ( _projection is { } cached && cached.Annotations == workspace.Annotations && cached.BookName == name )
            return cached.Spans;
        var marks = ReadingAnnotations.In( workspace.Annotations, Buffer.Side, Buffer.Path, name );
        _projection = new( workspace.Annotations, name, [ .. AnnotationSpan.Project( Model, Buffer.Side, Buffer.Path, marks ) ] );
        return _projection.Spans;
    }

    public bool OwnsControl( int index, Control control )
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
        _projection = null;
        Images.Dispose();
        Model.Dispose();
    }
}

public sealed class EditableDesignParagraph : Grid
{
    public SelectableTextBlock Display { get; }
    public TextBox Editor { get; }

    private readonly Func<int, int?, int> _editingOffset;

    public EditableDesignParagraph( SelectableTextBlock display, TextBox editor, Func<bool> canEdit, Func<int, int?, int> editingOffset )
    {
        _editingOffset = editingOffset;
        Display = display;
        Editor = editor;
        Tag = display.Tag;
        Children.Add( display );
        Children.Add( editor );
        ToolTip.SetTip( this, DocumentSurfacesText.EditDesignParagraphHelp );
        AutomationProperties.SetHelpText( display, DocumentSurfacesText.EditDesignParagraphHelp );
        ( IPointer Pointer, int Offset )? click = null;
        HoldingRoutedEventArgs? hold = null;
        display.AddHandler( PointerPressedEvent, RememberPress, RoutingStrategies.Tunnel, true );
        display.AddHandler( PointerReleasedEvent, EditAtPointer, RoutingStrategies.Bubble, true );
        display.AddHandler( KeyDownEvent, EditSelection, RoutingStrategies.Tunnel, true );
        Holding += EditHeldWord;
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
                args.KeyModifiers != KeyModifiers.None || args.Pointer.Type == PointerType.Mouse && display.SelectionStart != display.SelectionEnd || !canEdit() )
                return;
            var offset = DesignTextSelection.EditorOffsetAt( display, args.GetPosition( display ) );
            if ( start.Offset != offset )
                return;
            OpenAtOffsets( offset, offset );
            args.Handled = true;
        }

        // The display selects a word that a finger holds. When the finger leaves, the paragraph opens, and its text box takes the same gesture, for which it
        // selects the word and shows its own handles (#573).
        void EditHeldWord( object? sender, HoldingRoutedEventArgs args )
        {
            if ( args.HoldingState == HoldingState.Started )
            {
                hold = click is not null && canEdit() ? args : null;
                click = null;
                args.Handled |= hold is not null;
                return;
            }

            var held = hold;
            hold = null;
            if ( held is null || args.HoldingState != HoldingState.Completed )
                return;
            OpenAtOffsets( 0, 0 );
            UpdateLayout();
            held.Handled = false;
            editor.RaiseEvent( held );
            editor.RaiseEvent( args );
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

    /// <summary>The display and the in-place editor share the same guides when the user changes a view option.</summary>
    public static void ShowGuides( Control block, bool whitespace, bool formatting )
    {
        if ( DisplayOf( block ) is not DesignTextBlock display )
            return;
        display.Guides = new( whitespace, formatting, display.Guides?.Ink ?? display.Foreground ?? Brushes.Black );
        if ( block is EditableDesignParagraph { Editor: DesignParagraphTextBox editor } )
        {
            editor.Guides = display.Guides;
        }
    }

    public static SelectableTextBlock? DisplayOf( Control? target ) => target is EditableDesignParagraph editable ? editable.Display : target as SelectableTextBlock;

    public void OpenEditor( int anchor, int caret, int? anchorSource = null, int? caretSource = null ) =>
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
