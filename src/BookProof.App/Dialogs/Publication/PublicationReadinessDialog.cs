using Avalonia.Controls.Templates;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>The words of the publication dashboard and the existing command that settles each check (#465).</summary>
internal static class PublicationReadinessText
{
    internal static string Row( PublicationCheck check ) => UiText.Format( UiText.PublicationReadinessRow, Level( check.Level ), Label( check.Kind ), Detail( check ) );

    internal static string Summary( PublicationReadiness readiness ) => readiness switch
    {
        { CanExport: false } => UiText.Format( UiText.PublicationReadinessBlocked, readiness.Blocking ),
        { Attention: > 0 } => UiText.Format( UiText.PublicationReadinessAttention, readiness.Attention ),
        _ => UiText.PublicationReadinessReady
    };

    /// <summary>The command that settles the check, or null where nothing can be done from the dashboard.</summary>
    internal static string? Command( PublicationCheck check ) => check.Kind switch
    {
        PublicationCheckKind.Format => null,
        PublicationCheckKind.Drafts => check.Finding switch
        {
            PublicationFinding.PendingDrafts => FileCommandRules.Apply,
            PublicationFinding.InvalidDrafts => "drafts",
            _ => null
        },
        PublicationCheckKind.Cover => "book-cover",
        PublicationCheckKind.Contents => "toc",
        PublicationCheckKind.Validation => check.Finding == PublicationFinding.ValidationAwaitsDrafts ? FileCommandRules.Apply : "validation",
        _ => "metadata"
    };

    private static string Level( PublicationCheckLevel level ) => level switch
    {
        PublicationCheckLevel.Ready => UiText.PublicationLevelReady,
        PublicationCheckLevel.Attention => UiText.PublicationLevelAttention,
        _ => UiText.PublicationLevelBlocking
    };

    private static string Label( PublicationCheckKind kind ) => kind switch
    {
        PublicationCheckKind.Format => UiText.PublicationCheckRevision,
        PublicationCheckKind.Drafts => UiText.PublicationCheckDrafts,
        PublicationCheckKind.Title => UiText.PublicationCheckTitle,
        PublicationCheckKind.Language => ControlsText.Language,
        PublicationCheckKind.Identifier => UiText.PublicationCheckIdentifier,
        PublicationCheckKind.Creator => UiText.PublicationCheckCreator,
        PublicationCheckKind.Cover => UiText.PublicationCheckCover,
        PublicationCheckKind.Contents => UiText.PublicationCheckContents,
        _ => UiText.Validation
    };

    private static string Detail( PublicationCheck check ) => check.Finding switch
    {
        PublicationFinding.Present => check.Value ?? UiText.PublicationFindingListed,
        PublicationFinding.Missing => UiText.PublicationFindingMissing,
        PublicationFinding.NotAnEpub => UiText.OpenARevisionEPUBFirst,
        PublicationFinding.NoDrafts => UiText.PublicationFindingNoDrafts,
        PublicationFinding.PendingDrafts => UiText.Format( UiText.PublicationFindingPendingDrafts, check.Count ),
        PublicationFinding.InvalidDrafts => UiText.Format( UiText.PublicationFindingInvalidDrafts, check.Count ),
        PublicationFinding.ValidationCurrent => UiText.PublicationFindingValidationCurrent,
        PublicationFinding.ValidationWarnings => UiText.Format( UiText.PublicationFindingValidationWarnings, check.Count ),
        PublicationFinding.ValidationErrors => UiText.Format( UiText.PublicationFindingValidationErrors, check.Count ),
        PublicationFinding.ValidationBlocksExport => UiText.Format( UiText.PublicationFindingValidationBlocks, check.Count ),
        PublicationFinding.ValidationFailed => UiText.Format( UiText.PublicationFindingValidationFailed, check.Value ?? "" ),
        PublicationFinding.ValidationNotRun => UiText.PublicationFindingValidationNotRun,
        PublicationFinding.ValidationStale => UiText.PublicationFindingValidationStale,
        _ => UiText.Format( UiText.PublicationFindingValidationAwaitsDrafts, check.Count )
    };
}

/// <summary>
/// The publication dashboard (#465): each readiness check as one row. It changes nothing itself; it closes with the
/// identifier of the existing command that settles the chosen check, or of the EPUB export, or with null.
/// </summary>
internal sealed class PublicationReadinessDialog : StudioDialog
{
    internal PublicationReadinessDialog( PublicationReadiness readiness )
    {
        Classes.Add( StudioClasses.PublicationReadinessDialog );
        Title = UiText.PublicationReadinessCommandTitle;
        var checks = Register( "PublicationReadinessChecks",
            new ListBox
            {
                ItemsSource = readiness.Checks.Select( check => new DialogOption<PublicationCheck>( check, PublicationReadinessText.Row( check ) ) ).ToArray(),
                ItemTemplate = new FuncDataTemplate<DialogOption<PublicationCheck>?>( ( option, _ ) => WrappedText( option?.ToString() ?? "" ) )
            },
            UiText.PublicationReadinessChecks );

        var close = ActionButton( "PublicationReadinessClose", ControlsText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        var settle = ActionButton( "PublicationReadinessSettle", UiText.PublicationReadinessSettle, () => Close( Chosen() ) );
        var export = ActionButton( "PublicationReadinessExport", UiText.ExportEPUB, () => Close( FileCommandRules.Export ) );
        export.IsEnabled = readiness.CanExport;
        checks.SelectionChanged += ( _, _ ) => settle.IsEnabled = Chosen() is not null;
        checks.SelectedIndex = Math.Max( 0, readiness.Checks.ToList().FindIndex( check => check.Level != PublicationCheckLevel.Ready ) );
        settle.IsEnabled = Chosen() is not null;
        Content = ChoiceForm(
            [
                DialogTitle( UiText.PublicationReadinessCommandTitle ),
                WrappedText( UiText.PublicationReadinessHelp ),
                Register( "PublicationReadinessSummary", WrappedText( PublicationReadinessText.Summary( readiness ) ) )
            ],
            new DockPanel
            {
                Classes = { StudioClasses.DialogDetailList },
                Children = { checks }
            },
            close,
            settle,
            export );
        return;

        string? Chosen() => ( checks.SelectedItem as DialogOption<PublicationCheck> )?.Value is { } check ? PublicationReadinessText.Command( check ) : null;
    }
}
