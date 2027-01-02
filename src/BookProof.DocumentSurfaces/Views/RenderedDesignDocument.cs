using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

public sealed class RenderedDesignDocument( SourceBuffer buffer, Book? book ) : IDisposable
{
    private int _revision = buffer.Revision;

    public SourceBuffer Buffer { get; } = buffer;

    public DesignDocument Model { get; } = new( buffer.ValidPreview, book, buffer.Path );

    public DesignImages Images { get; } = new( book, buffer.Path );

    public Dictionary<int, Control> Blocks { get; } = [];

    /// <summary>What the document shows in the flow, in order.</summary>
    public IReadOnlyList<Control> Items { get; set; } = [];

    /// <summary>The number of flow items before those of the document.</summary>
    public int FirstItem { get; set; }

    /// <summary>Where the texts of the document stand in the compared text; null while no comparison is shown.</summary>
    public IReadOnlyDictionary<IText, TextSegment>? Places { get; set; }

    /// <summary>The places whose differences are marked. The last valid preview of an invalid draft shows none: no comparison can have that draft.</summary>
    public IReadOnlyDictionary<IText, TextSegment>? MarkedPlaces => Buffer.Error is null ? Places : null;

    /// <summary>The pictures that stand between the blocks.</summary>
    public Dictionary<IElement, Control> Pictures { get; } = new( ReferenceEqualityComparer.Instance );

    /// <summary>What the chapter begins with in the flow (#414): the line that names it in the whole book, otherwise its first item, which can be a picture.</summary>
    public Control? Opening { get; set; }

    /// <summary>The blocks and pictures of the document with the controls that show them, which are what a reader can draw on.</summary>
    public IEnumerable<( IElement Element, Control Host )> InkHosts => Blocks.Select( block => ( Model.Blocks[ block.Key ], block.Value ) )
        .Concat( Pictures.Select( picture => ( picture.Key, picture.Value ) ) );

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

    /// <summary>
    /// Scrolls to the given share of a block. Without <paramref name="offBand"/> reading columns show the whole band that holds it (#434), and the beginning of the first
    /// block shows what the chapter opens with. In a comparison and in columns the text leads: the line that names the chapter can end the column before it.
    /// </summary>
    public Control? ScrollDesignBlock( ScrollViewer? scroll, int index, double fraction, bool offBand = true )
    {
        if ( scroll is not { Content: DocumentFlowPanel flow } )
            return null;
        var opening = !offBand && index == 0 && fraction <= 0 && Opening?.GetVisualAncestors().Contains( flow ) == true ? Opening : null;
        var target = flow.TextLeads ? ShownBlock( scroll, index ) ?? opening : opening ?? ShownBlock( scroll, index );
        if ( target is not null )
        {
            flow.ShowBlock( scroll, target, fraction, offBand );
        }

        return target;
    }

    /// <summary>A block in the flow of a viewport. A deferred paragraph is realized, so that it is measured on its laid-out height.</summary>
    private Control? ShownBlock( ScrollViewer? scroll, int index ) =>
        scroll is { Content: DocumentFlowPanel flow } && RealizeBlock( index ) is { } target && target.GetVisualAncestors().Contains( flow ) ? target : null;

    /// <summary>
    /// The Design viewport offset that shows a block with the given share of it above the viewport, within the scrollable range. With space left the viewport
    /// begins before the block, in the empty space after the <paramref name="blocks"/> of the pane that stand above it.
    /// </summary>
    public double? DesignBlockOffset( ScrollViewer? scroll, int index, double fraction, double spaceLeft, IEnumerable<Control> blocks )
    {
        if ( ShownBlock( scroll, index ) is not { } target )
            return null;
        var flow = ( DocumentFlowPanel ) scroll!.Content!;
        var top = target.TranslatePoint( default, flow )?.Y ?? 0;
        var offset = top + fraction * target.Bounds.Height - ( spaceLeft > 0 ? spaceLeft * flow.SpaceBefore( top, blocks ) : 0 );
        return Math.Clamp( offset, 0, Math.Max( 0, scroll.Extent.Height - scroll.Viewport.Height ) );
    }

    public bool IsOpen { get; private set; } = true;

    public bool IsCurrent => IsOpen && _revision == Buffer.Revision;

    /// <summary>The reader's marks of one kind as this document shows them, kept until the marks, the book or the text changes.</summary>
    private sealed record Projection<TMark, TShown>( ImmutableArray<TMark> Marks, string? BookName, ImmutableArray<TShown> Shown );

    private Projection<ReadingAnnotation, AnnotationSpan>? _annotations;
    private Projection<InkStroke, PlacedInk>? _ink;

    public void AcceptRevision()
    {
        _revision = Buffer.Revision;
        ForgetProjections();
    }

    /// <summary>Deferred paragraphs and margin notes share the same projection until the draft or annotation list changes.</summary>
    public ImmutableArray<AnnotationSpan> AnnotationSpans( EditingSession session ) => Projected( ref _annotations, session, session.Workspace.Annotations,
        ( marks, book ) => AnnotationSpan.Project( Model, ReadingAnnotations.In( marks, Buffer.Side, Buffer.Path, book ) ) );

    /// <summary>The strokes on the blocks and pictures of this document in the order they were drawn. A stroke whose text is gone is not shown.</summary>
    public ImmutableArray<PlacedInk> Ink( EditingSession session ) => Projected( ref _ink,
        session,
        session.Workspace.Ink,
        ( marks, book ) => PlacedInk.Project( Model, InkHosts, ReadingInk.In( marks, Buffer.Side, Buffer.Path, book ) ) );

    private ImmutableArray<TShown> Projected<TMark, TShown>( ref Projection<TMark, TShown>? projection, EditingSession session, ImmutableArray<TMark> marks,
        Func<ImmutableArray<TMark>, string?, IEnumerable<TShown>> project )
    {
        if ( !session.Workspace.AnnotationDisplay.Shown || marks.IsEmpty )
        {
            projection = null;
            return [];
        }

        var name = session.BookFor( Buffer.Side )?.Name;
        if ( projection is null || projection.Marks != marks || projection.BookName != name )
        {
            projection = new( marks, name, [ .. project( marks, name ) ] );
        }
        return projection.Shown;
    }

    private void ForgetProjections()
    {
        _annotations = null;
        _ink = null;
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
        ForgetProjections();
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
        HoldingRoutedEventArgs? hold = null;
        DesignTextClick.Attach( display, canEdit, EditAt );
        display.AddHandler( KeyDownEvent, EditSelection, RoutingStrategies.Tunnel, true );
        Holding += EditHeldWord;
        return;

        bool EditAt( Point point )
        {
            var offset = DesignTextSelection.EditorOffsetAt( display, point );
            OpenAtOffsets( offset, offset );
            return true;
        }

        // The display selects a word that a finger holds. When the finger leaves, the paragraph opens, and its text box takes the same gesture, for which it
        // selects the word and shows its own handles (#573).
        void EditHeldWord( object? sender, HoldingRoutedEventArgs args )
        {
            if ( args.HoldingState == HoldingState.Started )
            {
                hold = display.IsVisible && canEdit() ? args : null;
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
