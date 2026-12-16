using Vipl.BookProof.PrintModel;

namespace Vipl.BookProof.Automation;

/// <summary>The rule editors' last kept rules of each kind, as rules file texts; a kind never kept is null.</summary>
public sealed record UserRuleLibrary( string? Text = null, string? Css = null, string? Html = null );

public interface IPreparationReviewHost
{
    EditingSession Session { get; }
    bool Closed { get; }
    PrintProfile Profile { get; }
    bool CommandRefused( string command );
    Task RunAsync( Func<LatestOperation.Ticket, Task> workflow );
    void Report( string message );
    Task RefreshAfterDraftEditAsync();
    void ChangeStructure( PrintProfile profile );
    UserRuleLibrary ReadRules();
    void KeepRules( Func<UserRuleLibrary, UserRuleLibrary> change );
    Task<TransformRulesChoice?> TransformRulesAsync( TransformRulesRequest request );
    Task<CssRulesChoice?> CssRulesAsync( CssRulesRequest request );
    Task<HtmlRulesChoice?> HtmlRulesAsync( HtmlRulesRequest request );
    Task<HtmlMovePreview?> MoveElementsAsync( MoveElementsRequest request );
    Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( TextNormalizationRequest request );
    Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( OcrHeuristicsRequest request );
    Task<StructureReviewOptions?> StructureDetectionAsync( StructureDetectionRequest request );
}

/// <summary>Owns rule editing and the review and application of proposed preparation changes.</summary>
public sealed class PreparationReviews( IPreparationReviewHost host, RuleFiles files )
{
    public const string TextRulesCommand = "print-text-rules";
    public const string AddTextRuleCommand = "print-add-rule";
    public const string CssRulesCommand = "print-css-rules";
    public const string HtmlRulesCommand = "print-html-rules";
    public const string MoveElementsCommand = "print-move-elements";

    public const string NormalizeTextCommand = "print-normalize-text";
    public const string HeuristicsCommand = "print-heuristics";
    public const string DetectChaptersCommand = "print-detect-chapters";
    public const string PageBreakRulesCommand = "print-page-break-rules";

    private EditingSession Session => host.Session;
    private WorkspaceState State => Session.Workspace;

    public Task EditTextAsync() => OpenRuleEditorAsync( EditTransformRulesAsync( TextRulesCommand, false ) );

    public Task AddTextRuleAsync() => OpenRuleEditorAsync( EditTransformRulesAsync( AddTextRuleCommand, true ) );

    public Task EditCssAsync() => OpenRuleEditorAsync( EditCssRulesAsync() );

    public Task EditHtmlAsync() => OpenRuleEditorAsync( EditHtmlRulesAsync() );

    /// <summary>
    /// The project's text transform rules (#585). The editor starts from them and keeps them when the user confirms a review
    /// for the current revision, even if a changed draft prevents applying it. They are saved with the project as a rules file
    /// and, as the owner decided on 2026-12-10, in the user data settings, from which a project without text rules starts.
    /// </summary>
    public TransformRuleSet TransformRules
    {
        get => State.TextTransformRules is { } text ? TransformRuleFile.Parse( text ) : UserRules( library => library.Text, TransformRuleFile.Parse, TransformRuleSet.Empty );
        private set
        {
            State.TextTransformRules = KeepRulesFile( State.TextTransformRules, value.Rules.IsEmpty ? null : TransformRuleFile.Serialize( value ) );
            host.KeepRules( library => library with
            {
                Text = State.TextTransformRules
            } );
        }
    }

    /// <summary>The project's CSS transform rules, kept and saved like the text rules.</summary>
    public CssTransformRuleSet CssTransformRules
    {
        get => State.CssTransformRules is { } text ? CssTransformRuleFile.Parse( text ) : UserRules( library => library.Css, CssTransformRuleFile.Parse, CssTransformRuleSet.Empty );
        private set
        {
            State.CssTransformRules = KeepRulesFile( State.CssTransformRules, value.Rules.IsEmpty ? null : CssTransformRuleFile.Serialize( value ) );
            host.KeepRules( library => library with
            {
                Css = State.CssTransformRules
            } );
        }
    }

    /// <summary>The project's HTML transform rules, kept and saved like the text rules.</summary>
    public HtmlTransformRuleSet HtmlTransformRules
    {
        get => State.HtmlTransformRules is { } text ? HtmlTransformRuleFile.Parse( text ) : UserRules( library => library.Html, HtmlTransformRuleFile.Parse, HtmlTransformRuleSet.Empty );
        private set
        {
            State.HtmlTransformRules = KeepRulesFile( State.HtmlTransformRules, value.Rules.IsEmpty ? null : HtmlTransformRuleFile.Serialize( value ) );
            host.KeepRules( library => library with
            {
                Html = State.HtmlTransformRules
            } );
        }
    }

    /// <summary>
    /// The person's kept rules of one kind (#585), or none. A damaged rules file in the user data settings reads as no rules
    /// rather than failing the editor; the project's own rules are read as before.
    /// </summary>
    private TRules UserRules<TRules>( Func<UserRuleLibrary, string?> kind, Func<string, TRules> parse, TRules empty )
    {
        if ( kind( host.ReadRules() ) is not { } text )
            return empty;
        try
        {
            return parse( text );
        }
        catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException or FormatException )
        {
            return empty;
        }
    }

    /// <summary>The file text to keep with the project; the project becomes unsaved only when the text changes.</summary>
    private string? KeepRulesFile( string? kept, string? next )
    {
        if ( kept != next )
        {
            Session.Touch();
        }

        return next;
    }

    /// <summary>The kind a rule editor's tab strip chose (#585); its editor opens once the editor that chose it has closed.</summary>
    private AutomationStageKind? _nextRuleEditor;

    /// <summary>
    /// The tab strip of the rule editor of a kind: choosing another kind keeps the rules shown as the project's rules of the
    /// shown kind, as a confirmed editor keeps them, and opens the chosen kind's editor next. Nothing is applied.
    /// </summary>
    private RuleKindTabs RuleTabs( AutomationStageKind shown ) => new( shown,
        ( chosen, rulesFile ) =>
    {
        switch ( shown )
        {
            case AutomationStageKind.Css:
                CssTransformRules = CssTransformRuleFile.Parse( rulesFile );
                break;
            case AutomationStageKind.Html:
                HtmlTransformRules = HtmlTransformRuleFile.Parse( rulesFile );
                break;
            default:
                TransformRules = TransformRuleFile.Parse( rulesFile );
                break;
        }

        _nextRuleEditor = chosen;
    } );

    /// <summary>
    /// Runs a rule editor, then the editor each tab strip chose in turn, within the one command: nothing between them is applied,
    /// and the command ends with the last editor closed.
    /// </summary>
    private async Task OpenRuleEditorAsync( Task editing )
    {
        await editing;
        while ( _nextRuleEditor is { } kind && !host.Closed )
        {
            _nextRuleEditor = null;
            await ( kind switch
            {
                AutomationStageKind.Css => EditCssRulesAsync(),
                AutomationStageKind.Html => EditHtmlRulesAsync(),
                _ => EditTransformRulesAsync( TextRulesCommand, false )
            } );
        }
    }

    /// <summary>
    /// Opens the transform rule editor (#454) over the Revision. Its dry runs read copies of the Revision with its valid drafts
    /// and change nothing; the accepted changes it returns are written as one undoable step only if every document they
    /// change still reads as it did in the dry run, so a draft or document changed meanwhile refuses them unwritten.
    /// </summary>
    private Task EditTransformRulesAsync( string command, bool addRule ) => EditRulesAsync( command,
        async ( session, documents ) =>
    {
        var request = new TransformRulesRequest( TransformRules, addRule, documents, session.PreviewTextTransformsAsync, Files: files, Tabs: RuleTabs( AutomationStageKind.Text ) );
        if ( await host.TransformRulesAsync( request ) is not { } choice )
            return null;
        return new( () => TransformRules = choice.Rules,
            ct => session.ApplyTextTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            AutomationText.TransformRulesApplied );
    } );

    /// <summary>
    /// Opens the CSS rule editor (#455) over the Revision under the same guards as the text rule editor: a dry run changes
    /// nothing, and the accepted style changes are written as one undoable step only while their documents still read as they did.
    /// </summary>
    private Task EditCssRulesAsync() => EditRulesAsync( CssRulesCommand,
        async ( session, documents ) =>
    {
        var request = new CssRulesRequest( CssTransformRules, documents, session.PreviewCssTransformsAsync, Files: files,
            InlineStylesRefused: !session.Project.Profile.AllowInlineStyles, Tabs: RuleTabs( AutomationStageKind.Css ) );
        if ( await host.CssRulesAsync( request ) is not { } choice )
            return null;
        return new( () => CssTransformRules = choice.Rules,
            ct => session.ApplyCssTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            AutomationText.CssRulesApplied );
    } );

    /// <summary>
    /// Opens the HTML rule editor (#456) over the Revision under the same guards as the other rule editors: a dry run
    /// changes nothing, and the accepted structural changes are written as one undoable step only while their documents
    /// still read as they did.
    /// </summary>
    private Task EditHtmlRulesAsync() => EditRulesAsync( HtmlRulesCommand,
        async ( session, documents ) =>
    {
        var request = new HtmlRulesRequest( HtmlTransformRules, documents, session.PreviewHtmlTransformsAsync, Files: files, Tabs: RuleTabs( AutomationStageKind.Html ) );
        if ( await host.HtmlRulesAsync( request ) is not { } choice )
            return null;
        return new( () => HtmlTransformRules = choice.Rules,
            ct => session.ApplyHtmlTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            AutomationText.HtmlRulesApplied );
    } );

    /// <summary>
    /// Opens the move editor (#601) over the Revision under the same guards as the rule editors: its dry runs change nothing,
    /// and the plan it returns is written as one undoable step only while no document refuses it and every document it changes
    /// still reads as it did.
    /// </summary>
    public Task MoveElementsAsync() => EditRulesAsync( MoveElementsCommand,
        async ( session, _ ) =>
    {
        if ( await host.MoveElementsAsync( new( session.PreviewHtmlMoveAsync ) ) is not { } plan )
            return null;
        return new( null,
            async ct =>
            {
                await session.ApplyHtmlMoveAsync( plan, ct );
                return plan.Changes;
            },
            plan.Findings.Sum( finding => finding.Moved.Length ),
            AutomationText.MoveElementsApplied );
    } );

    /// <summary>
    /// What a rule editor or a reviewed preparation returned: how to keep its rules, if it has any, how to write its accepted
    /// changes, how many they are and the status that reports them.
    /// </summary>
    private sealed record RuleEditorOutcome( Action? KeepRules, Func<CancellationToken, Task<ImmutableArray<SourceFileTransformation>>> Apply, int Accepted, string AppliedStatus );

    /// <summary>
    /// Runs a rule editor over the Revision and writes what it returns. The rules are kept even if a changed draft
    /// prevents applying; a session or Revision replaced while the editor was open refuses the changes unwritten.
    /// </summary>
    private Task EditRulesAsync( string command, Func<EditingSession, ImmutableArray<string>, Task<RuleEditorOutcome?>> edit ) => host.RunAsync( async work =>
    {
        if ( host.CommandRefused( command ) )
            return;
        var session = Session;
        var book = session.Project.After!;
        if ( await edit( session, [ .. book.AllDocuments.Select( document => document.Path ) ] ) is not { } outcome )
            return;
        if ( !work.IsCurrent || host.Closed || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, session.Project.After ) )
        {
            host.Report( ErrorText.SourceTransformationChanged );
            return;
        }

        outcome.KeepRules?.Invoke();
        try
        {
            var written = await outcome.Apply( work.Token );
            if ( written.IsEmpty )
            {
                host.Report( AutomationText.TransformRulesNothingWritten );
                return;
            }

            await host.RefreshAfterDraftEditAsync();
            host.Report( ControlsText.Format( outcome.AppliedStatus, outcome.Accepted, written.Length ) );
        }
        catch ( BookOperationRefusedException refused )
        {
            host.Report( refused.Message );
        }
    } );

    /// <summary>The print profile's output settings that suggest where a text normalization review starts.</summary>
    private const string TransliterateSetting = "transliterate", PunctuationSetting = "punctuation";

    /// <summary>
    /// Opens the text normalization review (#451) over the Revision, starting from the normalization the print profile
    /// suggests. Its previews read copies of the Revision with its valid drafts and change nothing; the accepted changes are
    /// written as one undoable step only while every document they change still reads as it did in the preview.
    /// </summary>
    public Task NormalizeTextAsync() => EditRulesAsync( NormalizeTextCommand,
        async ( session, _ ) =>
    {
        var options = new TextNormalizationOptions( SuggestedNormalization( host.Profile ),
            TextNormalization.IsSerbian( TextNormalization.BookLanguage( session.Project.After!.Metadata ) ) );
        var request = new TextNormalizationRequest( options, session.PreviewTextNormalizationAsync );
        return await host.TextNormalizationAsync( request ) is { } choice ? PreparationOutcome( session, choice, AutomationText.NormalizationApplied ) : null;
    } );

    /// <summary>
    /// Opens the OCR heuristics review (#452) over the Revision, starting from the heuristics the print profile enables, so
    /// every rule is off unless the profile switched heuristic processing and the rule on. Its previews change nothing; the
    /// accepted proposals are written as one undoable step only while every document they change still reads as previewed.
    /// </summary>
    public Task ReviewHeuristicsAsync() => EditRulesAsync( HeuristicsCommand,
        async ( session, _ ) =>
    {
        var request = new OcrHeuristicsRequest( OcrHeuristicOptions.FromProfile( host.Profile ), session.PreviewOcrHeuristicsAsync );
        return await host.OcrHeuristicsAsync( request ) is { } choice
            ? new( null, ct => session.ApplyOcrHeuristicsAsync( choice.Preview, choice.Accepted, ct ), choice.Accepted.Count, AutomationText.HeuristicsApplied )
            : null;
    } );

    /// <summary>
    /// Opens the structure detection review (#453) over the Revision, starting from the print profile's structure settings.
    /// Its previews read copies of the Revision with its valid drafts and change nothing. Structure detection serves only the
    /// print output, so Apply stores the previewed settings in the project's print profile as one step that the inspector's
    /// Undo returns; the book, its drafts, its table of contents and its history are never changed.
    /// </summary>
    public async Task ReviewStructureAsync( string command )
    {
        if ( host.CommandRefused( command ) )
            return;
        var session = Session;
        var request = new StructureDetectionRequest( StructureReviewOptions.Read( host.Profile ), session.PreviewStructureAsync );
        if ( await host.StructureDetectionAsync( request ) is not { } options )
            return;
        if ( host.Closed || !ReferenceEquals( session, Session ) )
        {
            host.Report( AutomationText.StructureSettingsProjectChanged );
            return;
        }

        var profile = host.Profile;
        var edited = options.WriteTo( profile );
        if ( ReferenceEquals( edited, profile ) )
        {
            host.Report( AutomationText.StructureSettingsUnchanged );
            return;
        }

        host.ChangeStructure( edited );
        host.Report( AutomationText.StructureSettingsStored );
    }

    /// <summary>How a reviewed preparation's accepted changes are written: it keeps no rules of its own.</summary>
    private static RuleEditorOutcome PreparationOutcome<TOptions, TFinding>( EditingSession session, PreparationSelection<TOptions, TFinding> choice, string appliedStatus ) =>
        new( null, ct => choice.Preview.ApplyAsync( session, choice.Accepted, ct ), choice.Accepted.Count, appliedStatus );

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
