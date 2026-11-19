namespace BookProof.App.Documents;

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

    internal EditableDesignParagraph( SelectableTextBlock display, TextBox editor )
    {
        Display = display;
        Editor = editor;
        Tag = display.Tag;
        Children.Add( display );
        Children.Add( editor );
    }

    internal static SelectableTextBlock? DisplayOf( Control? target ) => target is EditableDesignParagraph editable ? editable.Display : target as SelectableTextBlock;

    internal void OpenEditor()
    {
        Display.IsVisible = false;
        Editor.IsVisible = true;
        Editor.Focus();
    }

    internal void OpenEditor( int anchor, int caret )
    {
        OpenEditor();
        Editor.CaretIndex = caret;
        Editor.SelectionStart = anchor;
        Editor.SelectionEnd = caret;
    }
}
