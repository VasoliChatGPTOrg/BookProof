namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The long operations of this window that the status bar reports and cancels.</summary>
    internal WorkProgress Work { get; } = new();

    /// <summary>What a wait for this window covers (TD-87, #640). Each feature registers its own background work here.</summary>
    private WorkspaceActivity Activity => field ??= new( Work, Events, () => CommandTask );

    /// <inheritdoc cref="WorkspaceActivity.Pending" />
    internal IReadOnlyList<string> PendingWork => Activity.Pending;

    /// <summary>Completes once no command, event handler, background work or reported operation runs.</summary>
    internal Task WhenIdleAsync() => Activity.WhenIdleAsync();

    /// <summary>Completes once the window is idle and no feature owes the delayed follow-up of an edit or a move.</summary>
    internal Task WhenSettledAsync() => Activity.WhenSettledAsync();

    private StatusPanel BuildStatus()
    {
        StatusPanel status = new( _names,
            _runtime.StatusItems,
            FindingsText.ValidationPending,
            Announcer.Region,
            // Code, Split and Design belong to each pane's own header; the status bar keeps synchronization only.
            Row( AlignmentMenu.StatusButton() ),
            Work );
        Track( "validation", status.ValidationStatus );
        status.SaveState.Bind( TextBlock.TextProperty, SaveLabel.GetObservable( TextBlock.TextProperty ) );
        // AttachActions wires the click once for every tracked button, including the status bar.
        Track( "drafts", status.Drafts );
        Track( "toggle-panel:issues", status.Issues );
        Track( "zoom-reset", status.ResetZoom );
        return status;
    }
}
