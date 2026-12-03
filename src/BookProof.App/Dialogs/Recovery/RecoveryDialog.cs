namespace Vipl.BookProof.App.Dialogs.Recovery;

/// <summary>What the user decided about the recovery versions of workspaces that ended without closing.</summary>
internal enum RecoveryAction
{
    Later, Restore, Discard
}

/// <summary>A recovery decision; Restore names the one version the user selected.</summary>
internal sealed record RecoveryDecision( RecoveryAction Action, RecoveryVersion? Version = null );

/// <summary>
/// Lists the recovery versions newest first with their time, book and draft counts. Restore opens the selected
/// version as unsaved work; Discard removes every listed version; closing the dialog keeps them for the next start.
/// </summary>
internal sealed class RecoveryDialog : StudioDialog
{
    internal RecoveryDialog( IReadOnlyList<RecoveryVersion> versions )
    {
        Classes.Add( "studio-recovery-dialog" );
        Title = UiText.RecoverUnsavedWork;
        SizeToContent = SizeToContent.Height;
        var list = Register( "StudioRecoveryVersions",
            new ListBox
            {
                ItemsSource = versions.Select( Caption ).ToArray(),
                SelectedIndex = 0
            },
            UiText.RecoveryVersions );
        var restore = new Button
        {
            Content = UiText.RestoreSelectedVersion,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        var discard = new Button
        {
            Content = UiText.DiscardRecoveryVersions
        };
        var later = new Button
        {
            Content = UiText.DecideLater,
            IsCancel = true
        };
        restore.Click += ( _, _ ) => Close( new RecoveryDecision( RecoveryAction.Restore, versions[ Math.Max( 0, list.SelectedIndex ) ] ) );
        discard.Click += ( _, _ ) => Close( new RecoveryDecision( RecoveryAction.Discard ) );
        later.Click += ( _, _ ) => Close( new RecoveryDecision( RecoveryAction.Later ) );
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                DialogTitle( Title ),
                WrappedText( UiText.RecoveryExplanation ),
                list,
                StudioControls.Row( later, discard, restore )
            }
        };
    }

    /// <summary>A version's local time, book and draft counts, as the list and screen readers present it.</summary>
    internal static string Caption( RecoveryVersion version ) => UiText.Format( UiText.RecoveryVersionCaption,
        version.Created.ToLocalTime(),
        version.ProjectPath is { } project ? Path.GetFileName( project ) : version.RevisionName ?? UiText.UnsavedProject,
        version.Drafts,
        version.InvalidDrafts );
}
