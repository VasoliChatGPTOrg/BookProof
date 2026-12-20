using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

/// <summary>
/// The one policy for pending source drafts when committed Revision content changes. A correction, a structure or style
/// transaction and Apply commit valid drafts in the same step. An invalid draft, or a draft whose saved source changed under it,
/// refuses the change and names its file. Undo and Redo usually wait for drafts to be resolved; a selected-draft transaction
/// can restore a snapshot while drafts remain if their baseline sources match on both sides of the history step.
/// </summary>
public static class DraftPolicy
{
    /// <summary>Why a Revision change cannot commit the pending drafts with it, or null when every pending draft is valid.</summary>
    public static string? RevisionChangeBlocked( IEnumerable<SourceBuffer> buffers ) =>
        buffers.FirstOrDefault( buffer => buffer is { Modified: true, Error: not null } ) is { } invalid
            ? ErrorText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, invalid.Path )
            : null;

    /// <summary>Why Undo and Redo of committed changes wait, naming the drafted files, or null when no draft is pending.</summary>
    public static string? HistoryBlocked( IEnumerable<SourceBuffer> buffers )
    {
        string[] drafted = [ .. buffers.Where( buffer => buffer.Modified ).Select( buffer => buffer.Path ) ];
        return drafted.Length == 0 ? null : ErrorText.Format( ProjectsErrors.ApplyOrDiscardTheDraftsOfBeforeUndoRedo, string.Join( ", ", drafted ) );
    }

    /// <summary>The refusal for a draft whose saved source changed after the draft began.</summary>
    public static string Conflict( string path ) => ErrorText.Format( ProjectsErrors.DraftConflictInReloadOrDiscardTheDraft, path );
}
