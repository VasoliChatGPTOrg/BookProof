namespace Vipl.BookProof.Reading;

/// <summary>The note text and color a reader gives an annotation.</summary>
public sealed record AnnotationNoteChoice( string? Note, string Color );

/// <summary>Owns the pending note dialog for one view. The editing session owns all history.</summary>
public sealed class AnnotationSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;
    private Func<bool>? _pending;

    /// <summary>The palette and direct ribbon fields share one project edit. Replaying the current setting is a no-op.</summary>
    public bool ChangeDisplay( Func<AnnotationDisplay, AnnotationDisplay> change )
    {
        if ( _session is not { } session )
            return false;
        var display = session.Workspace.AnnotationDisplay;
        var next = change( display );
        if ( next == display )
            return false;
        session.Workspace.AnnotationDisplay = next;
        session.Touch();
        return true;
    }

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // A later Undo can restore the same records. It cannot revive a retired prompt.
        if ( _pending?.Invoke() == false )
        {
            _pending = null;
        }
    }

    public void Dispose()
    {
        _pending = null;
        _session = null;
    }

    public bool Owns( ReadingAnnotation annotation ) =>
        _session?.Workspace.Annotations.Any( item => ReferenceEquals( item, annotation ) ) == true;

    public bool Owns( BlockInk ink ) => _session is { } session && ink.Strokes.All( stroke => session.Workspace.Ink.Contains( stroke ) );

    /// <summary>Anchor the mark to the selection that opened the dialog, including on a read-only original.</summary>
    public Task<ReadingAnnotation?> AddAsync( AnnotationKind kind, SourceBuffer source, string text, int anchor, int active,
        Func<ReadingAnnotation, Task<AnnotationNoteChoice?>> prompt )
    {
        if ( _session is not { } session || !ReferenceEquals( session.FindBuffer( source.Side, source.Path ), source ) )
            return Task.FromResult<ReadingAnnotation?>( null );
        var color = session.Workspace.AnnotationDisplay.Color ?? ( kind == AnnotationKind.Underline ? "blue" : "yellow" );
        var annotation = ReadingAnnotations.Create( kind, color, source.Side, source.Path, text, anchor, active, null, session.BookFor( source.Side )?.Name );
        return ApplyAsync( session, annotation, source, prompt );
    }

    public Task<ReadingAnnotation?> EditAsync( ReadingAnnotation annotation, Func<ReadingAnnotation, Task<AnnotationNoteChoice?>> prompt )
        => _session is { } session && Owns( annotation )
            ? ApplyAsync( session, annotation, null, prompt )
            : Task.FromResult<ReadingAnnotation?>( null );

    public bool Remove( ReadingAnnotation annotation )
    {
        if ( _session is not { } session || !Owns( annotation ) )
            return false;
        var expected = session.Workspace.Annotations;
        return Commit( session, expected, expected.Remove( annotation ) );
    }

    /// <summary>Removes all ink of one block as one Undo step.</summary>
    public bool Remove( BlockInk ink )
    {
        if ( _session is not { } session || !Owns( ink ) )
            return false;
        session.ChangeInk( session.Workspace.Ink, session.Workspace.Ink.RemoveRange( ink.Strokes ) );
        return true;
    }

    private async Task<ReadingAnnotation?> ApplyAsync( EditingSession session, ReadingAnnotation annotation, SourceBuffer? source,
        Func<ReadingAnnotation, Task<AnnotationNoteChoice?>> prompt )
    {
        var expected = session.Workspace.Annotations;
        if ( source is not null && annotation.Kind != AnnotationKind.Note )
            return Commit( session, expected, expected.Add( annotation ) ) ? annotation : null;

        var book = session.BookFor( annotation.Side );
        var revision = source?.Revision;
        var current = () => ReferenceEquals( book, session.BookFor( annotation.Side ) ) &&
            session.Workspace.Annotations == expected &&
            ( source is null || source.Revision == revision && ReferenceEquals( source, session.FindBuffer( source.Side, source.Path ) ) );
        _pending = current;
        try
        {
            if ( await prompt( annotation ) is not { } choice || !ReferenceEquals( _pending, current ) || !current() )
                return null;

            var updated = source is null
                ? ReadingAnnotations.Edit( expected, annotation.Id, item => WithNote( item, choice ) )
                : expected.Add( WithNote( annotation, choice ) );
            return Commit( session, expected, updated ) ? updated.First( item => item.Id == annotation.Id ) : null;
        }
        finally
        {
            if ( ReferenceEquals( _pending, current ) )
            {
                _pending = null;
            }
        }
    }

    private static ReadingAnnotation WithNote( ReadingAnnotation item, AnnotationNoteChoice choice ) => item with
    {
        Note = string.IsNullOrWhiteSpace( choice.Note ) ? null : choice.Note.Trim(),
        Color = choice.Color,
        Kind = !string.IsNullOrWhiteSpace( choice.Note ) && item.Kind == AnnotationKind.Highlight ? AnnotationKind.Note : item.Kind
    };

    private bool Commit( EditingSession session, ImmutableArray<ReadingAnnotation> expected, ImmutableArray<ReadingAnnotation> updated )
    {
        session.ChangeAnnotations( expected, updated );
        return ReferenceEquals( session, _session ) && session.Workspace.Annotations == updated;
    }
}
