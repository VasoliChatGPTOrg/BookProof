using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

/// <summary>
/// The state a source command reads before it awaits a dialog or background work, and the checks that decide whether
/// its result may still be applied: the same session, book and active resource, no file write or PDF focus, an
/// unchanged draft and, for Code commands, the same editor, caret and selection.
/// </summary>
public sealed partial class StudioWindow
{
    /// <summary>The session, book and draft revision a source command read.</summary>
    private record SourceSnapshot( EditingSession Session, Book Book, SourceBuffer Buffer, string Text, int Revision )
    {
        internal bool DraftUnchanged => Buffer.Revision == Revision && Buffer.Draft == Text;
    }

    /// <summary>A snapshot of the active Code editor with its caret and selection.</summary>
    private sealed record SourceContext( EditingSession Session, Book Book, SourceBuffer Buffer, NativeCodeEditor Editor, string Text, int Revision, int Caret, int Start, int Length )
        : SourceSnapshot( Session, Book, Buffer, Text, Revision )
    {
        internal int Anchor => Length == 0 ? Caret : Caret <= Start ? Start + Length : Start;
    }

    private SourceSnapshot CaptureSource( SourceBuffer buffer ) => new( Session, Session.BookFor( buffer.Side )!, buffer, buffer.Draft, buffer.Revision );

    /// <summary>Captures the active Code source for an edit, which supersedes pending synchronization and change navigation.</summary>
    private SourceContext CaptureSourceContext()
    {
        CancelSynchronization();
        CancelChangeNavigation();
        return ReadSourceContext();
    }

    /// <summary>Reads the active Code source and selection without cancelling anything, for presentation such as command state.</summary>
    private SourceContext ReadSourceContext()
    {
        var book = Session.BookFor( State.ActiveSide )!;
        var buffer = Session.Open( State.ActiveSide, State.ActivePath! );
        var editor = Views[ buffer.Side ].Editors[ buffer.Path ];
        return new( Session, book, buffer, editor, buffer.Draft, buffer.Revision, editor.CaretOffset, editor.SelectionStart, editor.SelectionLength );
    }

    /// <summary>Whether the window is open, no file write runs, and the snapshot's session and book are still loaded.</summary>
    private bool SourceLive( SourceSnapshot snapshot ) => !_closed && !FileWriteInProgress && ReferenceEquals( Session, snapshot.Session ) &&
        ReferenceEquals( Session.BookFor( snapshot.Buffer.Side ), snapshot.Book );

    /// <summary>Whether the snapshot is live and its resource is still the active source without PDF focus.</summary>
    private bool OwnsSource( SourceSnapshot snapshot ) => SourceLive( snapshot ) && !_pdfFocused && State.ActiveSide == snapshot.Buffer.Side && State.ActivePath == snapshot.Buffer.Path;

    private bool CurrentSourceOwner( SourceContext context ) => OwnsSource( context ) && Views.IsCurrent( context.Buffer, context.Editor );

    private bool CurrentSourceContext( SourceContext context ) => CurrentSourceOwner( context ) && context.DraftUnchanged &&
        SameSelection( context.Editor, context.Caret, context.Start, context.Length );

    private static bool SameSelection( NativeCodeEditor editor, int caret, int start, int length ) =>
        editor.CaretOffset == caret && editor.SelectionStart == start && editor.SelectionLength == length;
}
