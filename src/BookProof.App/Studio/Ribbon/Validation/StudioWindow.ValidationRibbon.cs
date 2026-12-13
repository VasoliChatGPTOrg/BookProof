using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string EpubCheckCommand = "validation-epubcheck";
    private const string CancelValidationCommand = "validation-cancel";
    private const string FamilyCountSeparator = " · ";

    /// <summary>The validation state of the committed revision as the Validation ribbon counts it.</summary>
    private readonly TextBlock _validationCounter = Text( "", StudioClasses.Muted );

    /// <summary>
    /// How many findings of each rule family the same validation lists, beside the severity counter. It wraps to two lines,
    /// and its tooltip and accessible name keep every family when a long list is trimmed.
    /// </summary>
    private readonly TextBlock _validationFamilyCounter = FamilyCounter();

    private Control CreateValidationField( ValidationRibbonField field ) => field switch
    {
        ValidationRibbonField.Language => LanguageMenu(),
        ValidationRibbonField.SeverityCount => Named( "StudioValidationCounter", _validationCounter ),
        ValidationRibbonField.CategoryCount => Named( "StudioValidationCategoryCounter", _validationFamilyCounter ),
        ValidationRibbonField.CategoryMenu =>
            RibbonIconMenu( UiText.RibbonProblemCategory, "layers", ValidationCategoryMenu.Choices() ),
        _ => throw new ArgumentOutOfRangeException( nameof( field ) )
    };

    private static TextBlock FamilyCounter()
    {
        var counter = Text( "", StudioClasses.Muted );
        counter.Classes.Add( StudioClasses.ValidationFamilyCounter );
        return counter;
    }

    private void RegisterValidationRibbonCommands()
    {
        ProblemFilterCommands.Register( _commandRouter, _problems, RevisionUnavailable );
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
