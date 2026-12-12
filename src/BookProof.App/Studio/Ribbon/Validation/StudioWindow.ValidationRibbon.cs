namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string EpubCheckCommand = "validation-epubcheck";
    private const string CancelValidationCommand = "validation-cancel";
    private const string FamilyCountSeparator = " · ";

    /// <summary>The severity each filter command lists in the Problems panel; null lists every severity.</summary>
    private static readonly Dictionary<string, FindingLevel?> ProblemFilterCommands = new( StringComparer.Ordinal )
    {
        [ "problem-filter-all" ] = null,
        [ "problem-filter-errors" ] = FindingLevel.Error,
        [ "problem-filter-warnings" ] = FindingLevel.Warning,
        [ "problem-filter-suggestions" ] = FindingLevel.Suggestion
    };

    /// <summary>The commands of this ribbon whose availability follows the open revision.</summary>
    private static string[] ValidationRibbonCommands => [ .. ProblemFilterCommands.Keys, .. ValidationCategoryCommands.Ids, EpubCheckCommand, CancelValidationCommand ];

    /// <summary>The validation state of the committed revision as the Validation ribbon counts it.</summary>
    private readonly TextBlock _validationCounter = Text( "", StudioClasses.Muted );

    /// <summary>
    /// How many findings of each rule family the same validation lists, beside the severity counter. It wraps to two lines,
    /// and its tooltip and accessible name keep every family when a long list is trimmed.
    /// </summary>
    private readonly TextBlock _validationFamilyCounter = FamilyCounter();

    /// <summary>
    /// The shared Validation ribbon of the checking workspaces. Each kind of check keeps its own command and result: the
    /// internal validation of the committed revision, the syntax of the active source, the accessibility audit, EPUBCheck
    /// (not included, and said so) and the print preflight. The findings and report commands act on the one validation
    /// result the Problems panel lists, so every workspace that shows this ribbon reaches the same state.
    /// </summary>
    private TabItem ValidationRibbonTab() => RibbonTab( StudioRibbonTab.Validation,
        UiText.Validation,
        Group( UiText.RibbonChecks,
            0,
            RibbonLarge( "validation", UiText.ValidateCommittedRevision, "validation" ),
            Column( RibbonSmall( CancelValidationCommand, UiText.Cancel, "close" ), RibbonSmall( "validate-active-source", UiText.RibbonValidateSource, "code" ) ),
            Column( RibbonSmall( "accessibility-audit", UiText.RibbonAccessibilityAudit, "eye" ), RibbonSmall( EpubCheckCommand, UiText.RibbonEpubCheck, "reviewed" ) ),
            Column( PrintSmall( "print-preflight" ) ) ),
        Group( UiText.RibbonFindings,
            0,
            RibbonLarge( "focus-validation", UiText.RibbonProblems, "warning" ),
            Column( Row( IconCommand( "problem-previous", UiText.RibbonPreviousProblem, "previous" ),
                IconCommand( "problem-next", UiText.RibbonNextProblem, "next" ),
                RibbonIconMenu( UiText.RibbonProblemSeverity,
                    "filter",
                    ( UiText.AllSeverities, "problem-filter-all" ),
                    ( UiText.ErrorsFilter, "problem-filter-errors" ),
                    ( UiText.WarningsFilter, "problem-filter-warnings" ),
                    ( UiText.SuggestionsFilter, "problem-filter-suggestions" ) ),
                RibbonIconMenu( UiText.RibbonProblemCategory, "layers", ValidationCategoryCommands.Choices() ) ),
                Named( "StudioValidationCounter", _validationCounter ) ),
            Named( "StudioValidationCategoryCounter", _validationFamilyCounter ) ),
        Group( UiText.RibbonValidationProfiles,
            1,
            ValidationProfileAndReport() ) );

    /// <summary>The validation profile and report menus, shared by the EPUB ribbon's Validation group and this ribbon.</summary>
    private StackPanel ValidationProfileAndReport() => Column(
        RibbonMenu( UiText.ValidationProfileCommand, "settings", ( UiText.RibbonEpub3, "validation-epub3" ), ( UiText.RibbonEpub2, "validation-epub2" ), ( UiText.RibbonCustom, "validation-profile" ) ),
        RibbonMenu( UiText.RibbonExportReport, "export-epub", ( UiText.Html, "report-html" ), ( UiText.RibbonJson, "report" ), ( UiText.ChangeAspectText, "report-text" ) ) );

    private static TextBlock FamilyCounter()
    {
        var counter = Text( "", StudioClasses.Muted );
        counter.Classes.Add( StudioClasses.ValidationFamilyCounter );
        return counter;
    }

    private void RegisterValidationRibbonCommands()
    {
        _commandRouter.Register( [ .. ProblemFilterCommands.Keys ], id => _problems.Filter = ProblemFilterCommands[ id ], _ => RevisionUnavailable() );
        _commandRouter.Register( [ .. ValidationCategoryCommands.Ids ],
            id => _problems.SetCategory( ValidationCategoryCommands.TryFind( id, out var family ) ? family : null ),
            _ => RevisionUnavailable() );
        // EPUBCheck is a separate validator that this build does not include; the command says so instead of passing a book.
        _commandRouter.Register( EpubCheckCommand, () => GlobalStatus.Text = UiText.EpubCheckUnavailable, () => UiText.EpubCheckUnavailable );
        _commandRouter.Register( CancelValidationCommand, CancelValidation, () => Work.IsRunning( WorkKind.Validating ) ? null : UiText.NoValidationRunning );
        Work.Changed += ShowValidationCancelAvailability;
    }

    /// <summary>
    /// Stops the running validation. Its result is discarded, so the Problems list, the counters and the report keep the
    /// last completed validation with its own state: stale stays stale and nothing unvalidated is reported as passed.
    /// </summary>
    private void CancelValidation()
    {
        if ( !Work.Cancel( WorkKind.Validating ) )
            return;
        UpdateValidationStatus();
        GlobalStatus.Text = UiText.ValidationCanceled;
    }

    private void ShowValidationCancelAvailability()
    {
        foreach ( var control in Commands.GetValueOrDefault( CancelValidationCommand ) ?? [] )
        {
            control.IsEnabled = CommandUnavailable( CancelValidationCommand ) is null;
        }
    }

    /// <summary>
    /// Whether a severity or category filter command names the choice the Problems panel lists now; null for other commands.
    /// </summary>
    private bool? ProblemFilterState( string id )
    {
        if ( ProblemFilterCommands.TryGetValue( id, out var level ) )
            return _problems.Filter == level;
        return ValidationCategoryCommands.TryFind( id, out var family ) ? _problems.IsCategorySelected( family ) : null;
    }

    /// <summary>
    /// Counts the findings of the registry's validation result by rule family, with the stale state of the severity counter,
    /// so a result that drafts or changes outdated is never shown as current. Nothing is counted without a completed result.
    /// </summary>
    private void ShowValidationFamilyCounts( ValidationState state, bool stale )
    {
        var counts = state.Phase is ValidationPhase.NoRevision or ValidationPhase.Failed ? []
            : RuleFamilyCount.For( CurrentValidationFindings().Select( finding => finding.Row.Family ) );
        var text = string.Join( FamilyCountSeparator, counts.Select( count => UiText.Format( UiText.ValidationFamilyCount, count.Family, count.Count ) ) );
        _validationFamilyCounter.Text = text;
        _validationFamilyCounter.IsVisible = text.Length > 0;
        _validationFamilyCounter.Classes.Set( StudioClasses.ValidationStale, stale );
        Describe( _validationFamilyCounter, UiText.Format( UiText.ValidationFamilyCountsName, text ) );
    }
}
