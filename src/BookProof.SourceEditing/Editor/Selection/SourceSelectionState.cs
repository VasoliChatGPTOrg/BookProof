using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The session, book and draft revision a source command read.</summary>
public record SourceSnapshot( EditingSession Session, Book Book, SourceBuffer Buffer, string Text, int Revision )
{
    public bool DraftUnchanged => Buffer.Revision == Revision && Buffer.Draft == Text;
}

/// <summary>A snapshot of the active Code editor with its caret and selection.</summary>
public sealed record SourceContext( EditingSession Session, Book Book, SourceBuffer Buffer, NativeCodeEditor Editor, string Text, int Revision, int Caret, int Start, int Length )
    : SourceSnapshot( Session, Book, Buffer, Text, Revision )
{
    public int Anchor => SourceSelection.FromOffsets( Caret, Start, Length ).Anchor;
}

public sealed record ContentSelection( SourceSnapshot Source, SourceSelection Range, DocumentSelection? Design, DocumentLocation? Position );

/// <summary>The live editor information needed to capture a command target and check it after asynchronous work.</summary>
public interface ISourceSelectionHost
{
    EditingSession Session { get; }
    bool CanApply { get; }
    bool PdfFocused { get; }

    void BeginCodeEdit();

    NativeCodeEditor EditorFor( SourceBuffer buffer );

    bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor );

    int Offset( SourceBuffer buffer, DocumentLocation location );
}

/// <summary>Captures Code and Design selections and rejects results that no longer belong to the active source.</summary>
public sealed class SourceSelectionState( ISourceSelectionHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    /// <summary>Whether the reader works in the Code of the active source, in its pane or beside it (#623).</summary>
    public bool UsesCode => State.Editor == EditorView.Code || State.ActivePath is { } path &&
        ( State.ViewBeside( State.ActiveSide, path ) is not null || State.Editor == EditorView.Split && State.ViewFor( State.ActiveSide, path ).ActiveSubview == EditorView.Code );

    /// <summary>Keep the direction of the semantic selection and the ordered offsets the Code view restores.</summary>
    public ParagraphSelection? SetResult( SourceBuffer buffer, SourceStructureResult result, Func<SourceBuffer, int, DocumentLocation> locate )
    {
        var view = State.ViewInUse( buffer.Side, buffer.Path );
        view.Selection = new( locate( buffer, result.Anchor ), locate( buffer, result.Active ) );
        view.Position = view.Selection.Active;
        view.SelectionStart = Math.Min( result.Anchor, result.Active );
        view.SelectionEnd = Math.Max( result.Anchor, result.Active );
        return view.Position.BlockIndex is { } index ? new( buffer.Side, buffer.Path, index, buffer.Revision ) : null;
    }

    public bool ActiveHtml => !host.PdfFocused && Session.BookFor( State.ActiveSide )?.FindDocument( State.ActivePath ) is not null;

    public SourceSnapshot CaptureSource( SourceBuffer buffer ) => new( Session, Session.BookFor( buffer.Side )!, buffer, buffer.Draft, buffer.Revision );

    /// <summary>Captures the active Code source for an edit, which supersedes pending synchronization and change navigation.</summary>
    public SourceContext CaptureCode()
    {
        host.BeginCodeEdit();
        return ReadSourceContext();
    }

    /// <summary>Reads the active Code source and selection without cancelling anything, for presentation such as command state.</summary>
    private SourceContext ReadSourceContext()
    {
        var book = Session.BookFor( State.ActiveSide )!;
        var buffer = Session.Open( State.ActiveSide, State.ActivePath! );
        return ReadCode( buffer, host.EditorFor( buffer ), book );
    }

    internal SourceContext ReadCode( SourceBuffer buffer, NativeCodeEditor editor, Book book ) =>
        new( Session, book, buffer, editor, buffer.Draft, buffer.Revision, editor.CaretOffset, editor.SelectionStart, editor.SelectionLength );

    /// <summary>Whether the window is open, no file write runs, and the snapshot's session and book are still loaded.</summary>
    public bool IsLive( SourceSnapshot snapshot ) => host.CanApply && ReferenceEquals( Session, snapshot.Session ) &&
        ReferenceEquals( Session.BookFor( snapshot.Buffer.Side ), snapshot.Book );

    /// <summary>Whether the snapshot is live and its resource is still the active source without PDF focus.</summary>
    public bool OwnsSource( SourceSnapshot snapshot ) => IsLive( snapshot ) && !host.PdfFocused && State.ActiveSide == snapshot.Buffer.Side && State.ActivePath == snapshot.Buffer.Path;

    public bool OwnsEditor( SourceContext context ) => OwnsSource( context ) && host.IsCurrent( context.Buffer, context.Editor );

    public bool IsCurrentCode( SourceContext context ) => OwnsEditor( context ) && context.DraftUnchanged &&
        SameSelection( context.Editor, context.Caret, context.Start, context.Length );

    public ContentSelection Capture() => ReadContentSelection( CaptureCode );

    public ( string Path, string Text )[] ReadRevision( Book book, string? path = null )
    {
        var drafts = Session.Buffers.Where( buffer => buffer.Side == BookSide.Revision ).ToDictionary( buffer => buffer.Path, StringComparer.Ordinal );
        List<( string Path, string Text )> sources = [];
        foreach ( var document in book.AllDocuments.Where( document => path is null || document.Path == path ) )
        {
            var draft = drafts.GetValueOrDefault( document.Path );
            if ( draft?.Error is null )
            {
                sources.Add( ( document.Path, draft?.Draft ?? document.Serialize() ) );
            }
        }
        return [ .. sources ];
    }

    /// <summary>The content selection for presentation only: reading it leaves pending navigation running.</summary>
    public ContentSelection Peek() => ReadContentSelection( ReadSourceContext );

    private ContentSelection ReadContentSelection( Func<SourceContext> code )
    {
        var buffer = Session.ActiveBuffer!;
        if ( UsesCode )
        {
            var context = code();
            return new( context, new( context.Anchor, context.Caret ), null, null );
        }
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var selection = view.Selection ?? new( view.Position!, view.Position! );
        return new( CaptureSource( buffer ), DesignSourceRange( buffer, selection ), view.Selection, view.Position );
    }

    public bool IsCurrent( ContentSelection input )
    {
        if ( !OwnsSource( input.Source ) || !input.Source.DraftUnchanged )
            return false;
        if ( input.Source is SourceContext code )
            return UsesCode && IsCurrentCode( code );
        return IsCurrentDesign( input );
    }

    private SourceSelection DesignSourceRange( SourceBuffer buffer, DocumentSelection selection ) =>
        new( host.Offset( buffer, selection.Anchor ), host.Offset( buffer, selection.Active ) );

    public bool IsCurrentDesign( ContentSelection input )
    {
        if ( UsesCode )
            return false;
        var buffer = input.Source.Buffer;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        // The viewport can publish a new position while a dialog owns focus. An explicit selection still owns the edit.
        var selection = DesignSelection( view.Selection, view.Position );
        var captured = DesignSelection( input.Design, input.Position );
        return selection is not null && captured is not null && SameDesignPoint( buffer, captured.Anchor, selection.Anchor ) &&
            SameDesignPoint( buffer, captured.Active, selection.Active );
    }

    private static DocumentSelection? DesignSelection( DocumentSelection? selection, DocumentLocation? position ) =>
        selection ?? ( position is not null ? new( position, position ) : null );

    private bool SameDesignPoint( SourceBuffer buffer, DocumentLocation captured, DocumentLocation current )
    {
        if ( captured.SourceOffset is not null && current.SourceOffset is not null )
            return host.Offset( buffer, captured ) == host.Offset( buffer, current );

        // A rendered paragraph can report its text position without the raw offset restored from Code.
        return host.Offset( buffer, captured with
        {
            SourceOffset = null
        } ) ==
            host.Offset( buffer, current with
            {
                SourceOffset = null
            } );
    }

    public static bool SameSelection( NativeCodeEditor editor, int caret, int start, int length ) =>
        editor.CaretOffset == caret && editor.SelectionStart == start && editor.SelectionLength == length;

    public static SourceSelection TextRange( ContentSelection input )
    {
        if ( input.Source is SourceContext || input.Range.Anchor != input.Range.Active || ( input.Design?.Active ?? input.Position ) is not { } location )
            return input.Range;
        using var model = new DesignDocument( input.Source.Text );
        var offset = model.SourceOffsetAtLocation( location with
        {
            SourceOffset = null
        }, preferPrevious: true );
        return offset is { } caret ? new( caret, caret ) : input.Range;
    }
}
