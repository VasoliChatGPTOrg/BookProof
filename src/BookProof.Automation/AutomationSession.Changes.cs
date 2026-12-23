namespace Vipl.BookProof.Automation;

public sealed partial class AutomationSession
{
    /// <summary>
    /// Rejects one change of the shown dry run, or accepts it again (#598, owner decision of 2026-12-10). The plan runs again
    /// with the new choice, so each later stage reads the text the accepted changes leave; the reconsidered run becomes the
    /// shown one and lists what it no longer proposes and what it newly proposes. Apply then writes exactly that run.
    /// </summary>
    /// <returns>The reconsidered run, or null when the dry run, the plan or the Revision changed meanwhile.</returns>
    public async Task<AutomationPreview?> ChooseChangeAsync( AutomationChange change, bool accepted )
    {
        ArgumentNullException.ThrowIfNull( change );
        if ( CurrentPreview is not { } publication || _apply.IsRunning )
            return null;
        var preview = publication.Result;
        if ( !preview.Changes.Contains( change ) && !preview.Rejected.Contains( change ) )
            return null;
        var rejected = accepted ? preview.Rejected.Remove( change ) : preview.Rejected.Add( change );
        if ( rejected.SetEquals( preview.Rejected ) )
            return preview;

        using var work = _run.Begin();
        var token = work.Token;
        try
        {
            var next = await Task.Run( () => preview.Reconsider( rejected, token ), token );
            if ( !work.IsCurrent || !ReferenceEquals( CurrentPreview, publication ) )
                return null;
            _publication = publication with
            {
                Result = next
            };
            return next;
        }
        catch ( OperationCanceledException ) when ( token.IsCancellationRequested )
        {
            return null;
        }
    }
}
