namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The command a dashboard or overview was closed with, running after that dialog's own command; tests wait for it.</summary>
    internal Task FollowUpCommandTask { get; private set; } = Task.CompletedTask;

    /// <summary>Runs <paramref name="command"/> once the command that asked for it has returned, since commands do not nest.</summary>
    private async Task RunAfterCurrentCommandAsync( string command )
    {
        await Task.Yield();
        if ( !_closed )
        {
            await ExecuteAsync( command );
        }
    }

    private Func<Task>? AttachPublishing()
    {
#if BOOKPROOF_PUBLISHING
        ContentRefreshing += ShowPublicationPanel;
        Closed += ( _, _ ) => _publicationPanel?.Dispose();
        return ShowPublicationReadinessAsync;
#else
        return null;
#endif
    }

#if BOOKPROOF_PUBLISHING
    /// <summary>The readiness of the committed revision with the validation state of the live session.</summary>
    internal PublicationReadiness ReadPublicationReadiness() => PublicationReadiness.Read( Session.Project.After, _analysis.StateFor( Session ), Session.Project.Profile );

    /// <summary>
    /// Shows the publication dashboard (#465) and then runs the existing command it was closed with: the one that
    /// settles the chosen check, or the EPUB export. The dashboard has no engine of its own, so every refusal,
    /// confirmation and draft rule of those commands applies unchanged.
    /// </summary>
    private async Task ShowPublicationReadinessAsync()
    {
        var readiness = ReadPublicationReadiness();
        GlobalStatus.Text = UiText.Format( PublishingText.PublicationReadinessShown, PublicationReadinessText.Summary( readiness ) );
        if ( await Dialogs.PublicationReadinessAsync( this, readiness ) is { } command && !_closed )
        {
            FollowUpCommandTask = RunAfterCurrentCommandAsync( command );
        }
    }
#endif
}
