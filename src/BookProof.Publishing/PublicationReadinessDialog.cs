using Avalonia.Controls.Templates;

namespace Vipl.BookProof.Publishing;

/// <summary>The words of the publication dashboard (#465).</summary>
public static class PublicationReadinessText
{
    public static string Row( PublicationCheck check ) => ControlsText.Format( PublishingText.PublicationReadinessRow,
        Level( check.Level ),
        Label( check.Kind ),
        check.Warnings == 0 ? Detail( check ) : ControlsText.Format( PublishingText.PublicationFindingBesideWarnings, Detail( check ), check.Warnings ) );

    public static string Summary( PublicationReadiness readiness ) => readiness switch
    {
        { CanExport: false } => ControlsText.Format( PublishingText.PublicationReadinessBlocked, readiness.Blocking ),
        { Attention: > 0 } => ControlsText.Format( PublishingText.PublicationReadinessAttention, readiness.Attention ),
        _ => PublishingText.PublicationReadinessReady
    };

    private static string Level( PublicationCheckLevel level ) => level switch
    {
        PublicationCheckLevel.Ready => PublishingText.PublicationLevelReady,
        PublicationCheckLevel.Attention => PublishingText.PublicationLevelAttention,
        _ => PublishingText.PublicationLevelBlocking
    };

    private static string Label( PublicationCheckKind kind ) => kind switch
    {
        PublicationCheckKind.Format => PublishingText.PublicationCheckRevision,
        PublicationCheckKind.Drafts => PublishingText.PublicationCheckDrafts,
        PublicationCheckKind.Title => PublishingText.PublicationCheckTitle,
        PublicationCheckKind.Language => ControlsText.Language,
        PublicationCheckKind.Identifier => PublishingText.PublicationCheckIdentifier,
        PublicationCheckKind.Creator => PublishingText.PublicationCheckCreator,
        PublicationCheckKind.Cover => PublishingText.PublicationCheckCover,
        PublicationCheckKind.Contents => PublishingText.PublicationCheckContents,
        _ => ControlsText.Validation
    };

    private static string Detail( PublicationCheck check ) => check.Finding switch
    {
        PublicationFinding.Present => check.Value ?? PublishingText.PublicationFindingListed,
        PublicationFinding.Missing => PublishingText.PublicationFindingMissing,
        PublicationFinding.NotAnEpub => ControlsText.OpenARevisionEPUBFirst,
        PublicationFinding.NoDrafts => PublishingText.PublicationFindingNoDrafts,
        PublicationFinding.PendingDrafts => ControlsText.Format( PublishingText.PublicationFindingPendingDrafts, check.Count ),
        PublicationFinding.InvalidDrafts => ControlsText.Format( PublishingText.PublicationFindingInvalidDrafts, check.Count ),
        PublicationFinding.ValidationCurrent => PublishingText.PublicationFindingValidationCurrent,
        PublicationFinding.ValidationWarnings => ControlsText.Format( PublishingText.PublicationFindingValidationWarnings, check.Count ),
        PublicationFinding.ValidationErrors => ControlsText.Format( PublishingText.PublicationFindingValidationErrors, check.Count ),
        PublicationFinding.ValidationBlocksExport => ControlsText.Format( PublishingText.PublicationFindingValidationBlocks, check.Count ),
        PublicationFinding.ValidationFailed => ControlsText.Format( PublishingText.PublicationFindingValidationFailed, check.Value ?? "" ),
        PublicationFinding.ValidationNotRun => PublishingText.PublicationFindingValidationNotRun,
        PublicationFinding.ValidationStale => PublishingText.PublicationFindingValidationStale,
        _ => ControlsText.Format( PublishingText.PublicationFindingValidationAwaitsDrafts, check.Count )
    };
}

/// <summary>
/// The publication dashboard (#465): each readiness check as one row. It changes nothing itself; it closes with the
/// identifier of the existing command that settles the chosen check, or of the EPUB export, or with null. The host
/// names those commands, because they belong to several modules.
/// </summary>
public sealed class PublicationReadinessDialog : DialogView
{
    /// <param name="readiness">The checks to show.</param>
    /// <param name="settlingCommand">The command that settles a check, or null where nothing can be done from the dashboard.</param>
    /// <param name="exportCommand">The command that exports the EPUB.</param>
    public PublicationReadinessDialog( PublicationReadiness readiness, Func<PublicationCheck, string?> settlingCommand, string? exportCommand )
    {
        Classes.Add( StudioClasses.PublicationReadinessDialog );
        Title = PublishingText.PublicationReadinessCommandTitle;
        var checks = Forms.Register( "PublicationReadinessChecks",
            new ListBox
            {
                ItemsSource = readiness.Checks.Select( check => new DialogOption<PublicationCheck>( check, PublicationReadinessText.Row( check ) ) ).ToArray(),
                ItemTemplate = new FuncDataTemplate<DialogOption<PublicationCheck>?>( ( option, _ ) => WrappedText( option?.ToString() ?? "" ) )
            },
            PublishingText.PublicationReadinessChecks );

        var close = Forms.ActionButton( "PublicationReadinessClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;
        var settle = Forms.ActionButton( "PublicationReadinessSettle", PublishingText.PublicationReadinessSettle, () => Close( Chosen() ) );
        var export = Forms.ActionButton( "PublicationReadinessExport", ControlsText.ExportEPUB, () => Close( exportCommand ) );
        export.IsEnabled = readiness.CanExport && exportCommand is not null;
        checks.SelectionChanged += ( _, _ ) => settle.IsEnabled = Chosen() is not null;
        checks.SelectedIndex = Math.Max( 0, readiness.FirstUnsettled );
        settle.IsEnabled = Chosen() is not null;
        Content = ChoiceForm(
            [
                DialogTitle( PublishingText.PublicationReadinessCommandTitle ),
                WrappedText( PublishingText.PublicationReadinessHelp ),
                Forms.Register( "PublicationReadinessSummary", WrappedText( PublicationReadinessText.Summary( readiness ) ) )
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

        string? Chosen() => ( checks.SelectedItem as DialogOption<PublicationCheck> )?.Value is { } check ? settlingCommand( check ) : null;
    }
}
