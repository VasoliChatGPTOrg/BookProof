namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NormalizeTextCommand = "print-normalize-text", HeuristicsCommand = "print-heuristics", DetectChaptersCommand = "print-detect-chapters",
        PageBreakRulesCommand = "print-page-break-rules";

    /// <summary>The print profile's output settings that suggest where a text normalization review starts.</summary>
    private const string TransliterateSetting = "transliterate", PunctuationSetting = "punctuation";

    private void RegisterPreparationReviewCommands()
    {
        _commandRouter.Register( NormalizeTextCommand, NormalizeTextAsync, RevisionUnavailable );
        _commandRouter.Register( HeuristicsCommand, ReviewHeuristicsAsync, RevisionUnavailable );
        _commandRouter.Register( DetectChaptersCommand, () => ReviewStructureAsync( DetectChaptersCommand ), RevisionUnavailable );
        _commandRouter.Register( PageBreakRulesCommand, () => ReviewStructureAsync( PageBreakRulesCommand ), RevisionUnavailable );
    }

    /// <summary>
    /// Opens the text normalization review (#451) over the Revision, starting from the normalization the print profile
    /// suggests. Its previews read copies of the Revision with its valid drafts and change nothing; the accepted changes are
    /// written as one undoable step only while every document they change still reads as it did in the preview.
    /// </summary>
    private Task NormalizeTextAsync() => EditRulesAsync( NormalizeTextCommand,
        async ( session, _ ) =>
    {
        var options = new TextNormalizationOptions( SuggestedNormalization( PrintSettings.Profile ),
            TextNormalization.IsSerbian( TextNormalization.BookLanguage( session.Project.After!.Metadata ) ) );
        var request = new TextNormalizationRequest( options, session.PreviewTextNormalizationAsync );
        return await Dialogs.TextNormalizationAsync( this, request ) is { } choice ? PreparationOutcome( session, choice, UiText.NormalizationApplied ) : null;
    } );

    /// <summary>
    /// Opens the OCR heuristics review (#452) over the Revision, starting from the heuristics the print profile enables, so
    /// every rule is off unless the profile switched heuristic processing and the rule on. Its previews change nothing; the
    /// accepted proposals are written as one undoable step only while every document they change still reads as previewed.
    /// </summary>
    private Task ReviewHeuristicsAsync() => EditRulesAsync( HeuristicsCommand,
        async ( session, _ ) =>
    {
        var request = new OcrHeuristicsRequest( OcrHeuristicOptions.FromProfile( PrintSettings.Profile ), session.PreviewOcrHeuristicsAsync );
        return await Dialogs.OcrHeuristicsAsync( this, request ) is { } choice
            ? new( null, ct => session.ApplyOcrHeuristicsAsync( choice.Preview, choice.Accepted, ct ), choice.Accepted.Count, UiText.HeuristicsApplied )
            : null;
    } );

    /// <summary>
    /// Opens the structure detection review (#453) over the Revision, starting from the print profile's structure settings.
    /// Its previews read copies of the Revision with its valid drafts and change nothing. Structure detection serves only the
    /// print output, so Apply stores the previewed settings in the project's print profile as one step that the inspector's
    /// Undo returns; the book, its drafts, its table of contents and its history are never changed.
    /// </summary>
    private async Task ReviewStructureAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var session = Session;
        var request = new StructureDetectionRequest( StructureReviewOptions.Read( PrintSettings.Profile ), session.PreviewStructureAsync );
        if ( await Dialogs.StructureDetectionAsync( this, request ) is not { } options )
            return;
        if ( _closed || !ReferenceEquals( session, Session ) )
        {
            GlobalStatus.Text = UiText.StructureSettingsProjectChanged;
            return;
        }

        var profile = PrintSettings.Profile;
        var edited = options.WriteTo( profile );
        if ( ReferenceEquals( edited, profile ) )
        {
            GlobalStatus.Text = UiText.StructureSettingsUnchanged;
            return;
        }

        ChangePrintProfile( edited, UiText.Format( UiText.PrintSettingsChangeField, PrintSettingText.Category( PrintSettingCategory.StructureDetection ) ) );
        GlobalStatus.Text = UiText.StructureSettingsStored;
    }

    /// <summary>How a reviewed preparation's accepted changes are written: it keeps no rules of its own.</summary>
    private static RuleEditorOutcome PreparationOutcome<TOptions, TFinding>( EditingSession session, PreparationSelection<TOptions, TFinding> choice, string appliedStatus ) =>
        new( null, ct => session.ApplyPreparationAsync( choice.Preview, choice.Accepted, ct ), choice.Accepted.Count, appliedStatus );

    /// <summary>
    /// The normalization the print profile's output settings name, so the review starts where the print would: its
    /// transliteration, then its punctuation style, else Serbian Latin to Cyrillic.
    /// </summary>
    private static TextNormalizationKind SuggestedNormalization( PrintProfile profile ) =>
        ( PrintProfiles.Value( profile, TransliterateSetting ).Text, PrintProfiles.Value( profile, PunctuationSetting ).Text ) switch
        {
            ( "serbian-cyrillic-latin", _ ) => TextNormalizationKind.CyrillicToLatin,
            ( "ascii-lossy", _ ) => TextNormalizationKind.AsciiFolding,
            ( _, "smart-punctuation" ) => TextNormalizationKind.SmartPunctuation,
            ( _, "plain-punctuation" ) => TextNormalizationKind.PlainPunctuation,
            _ => TextNormalizationKind.LatinToCyrillic
        };
}
