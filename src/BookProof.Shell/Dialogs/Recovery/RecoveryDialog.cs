namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>What the user decided about the recovery versions of workspaces that ended without closing.</summary>
public enum RecoveryAction
{
    Later, Restore, Discard
}

/// <summary>A recovery decision; Restore names the one version the user selected.</summary>
public sealed record RecoveryDecision( RecoveryAction Action, RecoveryVersion? Version = null );

/// <summary>
/// Lists the recovery versions newest first with their time, book and draft counts. Restore opens the selected
/// version as unsaved work; Discard removes every listed version; closing the dialog keeps them for the next start.
/// </summary>
public sealed class RecoveryDialog : DialogView
{
    public RecoveryDialog( IReadOnlyList<RecoveryVersion> versions )
    {
        CanResize = true;
        Classes.Add( StudioClasses.RecoveryDialog );
        Title = ShellText.RecoverUnsavedWork;
        SizeToContent = SizeToContent.Height;
        var list = Forms.Register( "StudioRecoveryVersions",
            new ListBox
            {
                ItemsSource = versions.Select( Caption ).ToArray(),
                SelectedIndex = 0
            },
            ShellText.RecoveryVersions );
        var restore = new Button
        {
            Content = ShellText.RestoreSelectedVersion,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        var discard = new Button
        {
            Content = ShellText.DiscardRecoveryVersions
        };
        var later = new Button
        {
            Content = ShellText.DecideLater,
            IsCancel = true
        };
        restore.Click += ( _, _ ) => Close( new RecoveryDecision( RecoveryAction.Restore, versions[ Math.Max( 0, list.SelectedIndex ) ] ) );
        discard.Click += ( _, _ ) => Close( new RecoveryDecision( RecoveryAction.Discard ) );
        later.Click += ( _, _ ) => Close( new RecoveryDecision( RecoveryAction.Later ) );
        Content = ChoiceForm( [ DialogTitle( Title ), WrappedText( ShellText.RecoveryExplanation ) ], list, later, discard, restore );
    }

    /// <summary>A version's local time, book and draft counts, as the list and screen readers present it.</summary>
    public static string Caption( RecoveryVersion version ) => ControlsText.Format( ShellText.RecoveryVersionCaption,
        version.Created.ToLocalTime(),
        version.ProjectPath is { } project ? Path.GetFileName( project ) : version.RevisionName ?? ShellText.UnsavedProject,
        version.Drafts,
        version.InvalidDrafts );
}
