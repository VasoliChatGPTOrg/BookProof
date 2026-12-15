using Avalonia.Controls.Templates;

namespace Vipl.BookProof.EpubStructure;

/// <summary>The words of the publication dashboard (#465).</summary>
public static class PublicationReadinessText
{
    public static string Row( PublicationCheck check ) => ControlsText.Format( EpubStructureText.PublicationReadinessRow, Level( check.Level ), Label( check.Kind ), Detail( check ) );

    public static string Summary( PublicationReadiness readiness ) => readiness switch
    {
        { CanExport: false } => ControlsText.Format( EpubStructureText.PublicationReadinessBlocked, readiness.Blocking ),
        { Attention: > 0 } => ControlsText.Format( EpubStructureText.PublicationReadinessAttention, readiness.Attention ),
        _ => EpubStructureText.PublicationReadinessReady
    };

    private static string Level( PublicationCheckLevel level ) => level switch
    {
        PublicationCheckLevel.Ready => EpubStructureText.PublicationLevelReady,
        PublicationCheckLevel.Attention => EpubStructureText.PublicationLevelAttention,
        _ => EpubStructureText.PublicationLevelBlocking
    };

    private static string Label( PublicationCheckKind kind ) => kind switch
    {
        PublicationCheckKind.Format => EpubStructureText.PublicationCheckRevision,
        PublicationCheckKind.Drafts => EpubStructureText.PublicationCheckDrafts,
        PublicationCheckKind.Title => EpubStructureText.PublicationCheckTitle,
        PublicationCheckKind.Language => ControlsText.Language,
        PublicationCheckKind.Identifier => EpubStructureText.PublicationCheckIdentifier,
        PublicationCheckKind.Creator => EpubStructureText.PublicationCheckCreator,
        PublicationCheckKind.Cover => EpubStructureText.PublicationCheckCover,
        PublicationCheckKind.Contents => EpubStructureText.PublicationCheckContents,
        _ => ControlsText.Validation
    };

    private static string Detail( PublicationCheck check ) => check.Finding switch
    {
        PublicationFinding.Present => check.Value ?? EpubStructureText.PublicationFindingListed,
        PublicationFinding.Missing => EpubStructureText.PublicationFindingMissing,
        PublicationFinding.NotAnEpub => ControlsText.OpenARevisionEPUBFirst,
        PublicationFinding.NoDrafts => EpubStructureText.PublicationFindingNoDrafts,
        PublicationFinding.PendingDrafts => ControlsText.Format( EpubStructureText.PublicationFindingPendingDrafts, check.Count ),
        PublicationFinding.InvalidDrafts => ControlsText.Format( EpubStructureText.PublicationFindingInvalidDrafts, check.Count ),
        PublicationFinding.ValidationCurrent => EpubStructureText.PublicationFindingValidationCurrent,
        PublicationFinding.ValidationWarnings => ControlsText.Format( EpubStructureText.PublicationFindingValidationWarnings, check.Count ),
        PublicationFinding.ValidationErrors => ControlsText.Format( EpubStructureText.PublicationFindingValidationErrors, check.Count ),
        PublicationFinding.ValidationBlocksExport => ControlsText.Format( EpubStructureText.PublicationFindingValidationBlocks, check.Count ),
        PublicationFinding.ValidationFailed => ControlsText.Format( EpubStructureText.PublicationFindingValidationFailed, check.Value ?? "" ),
        PublicationFinding.ValidationNotRun => EpubStructureText.PublicationFindingValidationNotRun,
        PublicationFinding.ValidationStale => EpubStructureText.PublicationFindingValidationStale,
        _ => ControlsText.Format( EpubStructureText.PublicationFindingValidationAwaitsDrafts, check.Count )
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
    public PublicationReadinessDialog( PublicationReadiness readiness, Func<PublicationCheck, string?> settlingCommand, string exportCommand )
    {
        Classes.Add( StudioClasses.PublicationReadinessDialog );
        Title = EpubStructureText.PublicationReadinessCommandTitle;
        var checks = Forms.Register( "PublicationReadinessChecks",
            new ListBox
            {
                ItemsSource = readiness.Checks.Select( check => new DialogOption<PublicationCheck>( check, PublicationReadinessText.Row( check ) ) ).ToArray(),
                ItemTemplate = new FuncDataTemplate<DialogOption<PublicationCheck>?>( ( option, _ ) => WrappedText( option?.ToString() ?? "" ) )
            },
            EpubStructureText.PublicationReadinessChecks );

        var close = Forms.ActionButton( "PublicationReadinessClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;
        var settle = Forms.ActionButton( "PublicationReadinessSettle", EpubStructureText.PublicationReadinessSettle, () => Close( Chosen() ) );
        var export = Forms.ActionButton( "PublicationReadinessExport", ControlsText.ExportEPUB, () => Close( exportCommand ) );
        export.IsEnabled = readiness.CanExport;
        checks.SelectionChanged += ( _, _ ) => settle.IsEnabled = Chosen() is not null;
        checks.SelectedIndex = Math.Max( 0, readiness.Checks.ToList().FindIndex( check => check.Level != PublicationCheckLevel.Ready ) );
        settle.IsEnabled = Chosen() is not null;
        Content = ChoiceForm(
            [
                DialogTitle( EpubStructureText.PublicationReadinessCommandTitle ),
                WrappedText( EpubStructureText.PublicationReadinessHelp ),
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
