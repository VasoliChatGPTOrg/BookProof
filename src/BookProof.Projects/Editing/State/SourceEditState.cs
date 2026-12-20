namespace Vipl.BookProof.Projects;

/// <summary>Immutable source facts for draft/history dialogs; syntax status does not claim profile validation.</summary>
public sealed record SourceEditState( BookSide Side, string Path, bool ReadOnly, bool Modified, string? Error,
    int Line, int Column, bool CanUndo, bool CanRedo, int Revision )
{
    public bool SyntaxValid => Error is null;
}

public sealed record PendingChanges( bool ProjectDirty, ImmutableArray<SourceEditState> Drafts )
{
    public int InvalidDrafts => Drafts.Count( draft => !draft.SyntaxValid );

    public bool RequiresSave => ProjectDirty || !Drafts.IsEmpty;
}

public sealed partial class SourceBuffer
{
    public SourceEditState CaptureEditState() => new( Side, Path, ReadOnly, Modified, Error,
        Diagnostic?.Line ?? 1, Diagnostic?.Column ?? 1, CanUndo, CanRedo, Revision );
}

public sealed partial class EditingSession
{
    public PendingChanges CaptureChanges() => new( Dirty,
        [ .. Buffers
            .Where( buffer => buffer.Modified )
            .Select( buffer => buffer.CaptureEditState() ) ] );
}
