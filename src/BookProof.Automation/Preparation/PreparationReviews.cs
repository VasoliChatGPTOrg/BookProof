using Vipl.BookProof.PrintModel;
using Vipl.BookProof.Projects.Localization;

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
    private const string TextRulesCommand = "print-text-rules";
    private const string AddTextRuleCommand = "print-add-rule";
    private const string CssRulesCommand = "print-css-rules";
    private const string HtmlRulesCommand = "print-html-rules";
    private const string MoveElementsCommand = "print-move-elements";

    private const string NormalizeTextCommand = "print-normalize-text";
    private const string HeuristicsCommand = "print-heuristics";
    private const string DetectChaptersCommand = "print-detect-chapters";
    private const string PageBreakRulesCommand = "print-page-break-rules";

    public void Register<T>( CommandRegistry<T> router, Func<string?> unavailable ) where T : ICommandDeclaration
    {
        router.Register( TextRulesCommand, () => OpenRuleEditorAsync( TextRulesCommand, AutomationStageKind.Text ), unavailable );
        router.Register( AddTextRuleCommand, () => OpenRuleEditorAsync( AddTextRuleCommand, AutomationStageKind.Text ), unavailable );
        router.Register( CssRulesCommand, () => OpenRuleEditorAsync( CssRulesCommand, AutomationStageKind.Css ), unavailable );
        router.Register( HtmlRulesCommand, () => OpenRuleEditorAsync( HtmlRulesCommand, AutomationStageKind.Html ), unavailable );
        router.Register( MoveElementsCommand, MoveElementsAsync, unavailable );
        router.Register( NormalizeTextCommand, NormalizeTextAsync, unavailable );
        router.Register( HeuristicsCommand, ReviewHeuristicsAsync, unavailable );
        router.Register( DetectChaptersCommand, () => ReviewStructureAsync( DetectChaptersCommand ), unavailable );
        router.Register( PageBreakRulesCommand, () => ReviewStructureAsync( PageBreakRulesCommand ), unavailable );
    }

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    /// <summary>Stage dialogs share the rule file services but never apply a preview or save project rules.</summary>
    public async Task<AutomationStage?> ChooseStageRulesAsync( AutomationStageKind kind, AutomationStage? stage, int stageCount )
    {
        var session = Session;
        if ( host.Closed || session.Project.After is not { } book )
            return null;
        ImmutableArray<string> documents = [ .. book.AllDocuments.Select( document => document.Path ) ];
        var name = stage?.Name ?? ControlsText.Format( ControlsText.NumberedName, AutomationPanel.AutomationKindTitle( kind ), stageCount + 1 );
        return kind switch
        {
            AutomationStageKind.Css => await host.CssRulesAsync( new( stage?.CssRules ?? CssTransformRuleSet.Empty, documents, session.PreviewCssTransformsAsync, true, files,
                !session.Project.Profile.AllowInlineStyles ) ) is { } css
                ? AutomationStage.Of( name, css.Rules )
                : null,
            AutomationStageKind.Move => await host.MoveElementsAsync( new( session.PreviewHtmlMoveAsync, stage?.MoveRule, true ) ) is { } move
                ? AutomationStage.Of( name, move.Rule with
                {
                    Name = name
                } )
                : null,
            AutomationStageKind.Html => await host.HtmlRulesAsync( new( stage?.HtmlRules ?? HtmlTransformRuleSet.Empty, documents, session.PreviewHtmlTransformsAsync, true, files ) ) is { } html
                ? AutomationStage.Of( name, html.Rules )
                : null,
            _ => await host.TransformRulesAsync( new( stage?.TextRules ?? TransformRuleSet.Empty, stage is null, documents, session.PreviewTextTransformsAsync, true, files ) ) is { } text
                ? AutomationStage.Of( name, text.Rules )
                : null
        };
    }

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

    private void KeepTabRules( AutomationStageKind shown, string rulesFile )
    {
        switch ( shown )
        {
            case AutomationStageKind.Css:
                CssTransformRules = CssTransformRuleFile.Parse( rulesFile );
                break;
            case AutomationStageKind.Html:
                HtmlTransformRules = HtmlTransformRuleFile.Parse( rulesFile );
                break;
            case AutomationStageKind.Text:
            case AutomationStageKind.Move:
                TransformRules = TransformRuleFile.Parse( rulesFile );
                break;
            default:
                throw new ArgumentOutOfRangeException( nameof( shown ), shown, null );
        }
    }

    /// <summary>The tab choice belongs to one dialog. Only its original session can keep rules or open another tab.</summary>
    private Task OpenRuleEditorAsync( string command, AutomationStageKind first ) => EditRulesAsync( command,
        async ( session, documents, current ) =>
    {
        var shown = first;
        var addRule = command == AddTextRuleCommand;
        while ( true )
        {
            ( AutomationStageKind Next, string Rules )? pending = null;
            RuleKindTabs tabs = new( shown, ( next, rules ) => pending = ( next, rules ) );
            var outcome = shown switch
            {
                AutomationStageKind.Css => await EditCssRulesAsync( session, documents, tabs ),
                AutomationStageKind.Html => await EditHtmlRulesAsync( session, documents, tabs ),
                _ => await EditTransformRulesAsync( session, documents, tabs, addRule )
            };
            if ( pending is not { } selection )
                return outcome;
            if ( !current() )
                return null;

            KeepTabRules( shown, selection.Rules );
            shown = selection.Next;
            addRule = false;
            if ( host.CommandRefused( shown switch
            {
                AutomationStageKind.Css => CssRulesCommand,
                AutomationStageKind.Html => HtmlRulesCommand,
                _ => TextRulesCommand
            } ) )
                return null;
        }
    } );

    /// <summary>
    /// Opens the transform rule editor (#454) over the Revision. Its dry runs read copies of the Revision with its valid drafts
    /// and change nothing; the accepted changes it returns are written as one undoable step only if every document they
    /// change still reads as it did in the dry run, so a draft or document changed meanwhile refuses them unwritten.
    /// </summary>
    private async Task<RuleEditorOutcome?> EditTransformRulesAsync( EditingSession session, ImmutableArray<string> documents, RuleKindTabs tabs, bool addRule )
    {
        var request = new TransformRulesRequest( TransformRules, addRule, documents, session.PreviewTextTransformsAsync, Files: files, Tabs: tabs );
        if ( await host.TransformRulesAsync( request ) is not { } choice )
            return null;
        return new( () => TransformRules = choice.Rules,
            ct => session.ApplyTextTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            AutomationText.TransformRulesApplied );
    }

    /// <summary>
    /// Opens the CSS rule editor (#455) over the Revision under the same guards as the text rule editor: a dry run changes
    /// nothing, and the accepted style changes are written as one undoable step only while their documents still read as they did.
    /// </summary>
    private async Task<RuleEditorOutcome?> EditCssRulesAsync( EditingSession session, ImmutableArray<string> documents, RuleKindTabs tabs )
    {
        var request = new CssRulesRequest( CssTransformRules, documents, session.PreviewCssTransformsAsync, Files: files,
            InlineStylesRefused: !session.Project.Profile.AllowInlineStyles, Tabs: tabs );
        if ( await host.CssRulesAsync( request ) is not { } choice )
            return null;
        return new( () => CssTransformRules = choice.Rules,
            ct => session.ApplyCssTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            AutomationText.CssRulesApplied );
    }

    /// <summary>
    /// Opens the HTML rule editor (#456) over the Revision under the same guards as the other rule editors: a dry run
    /// changes nothing, and the accepted structural changes are written as one undoable step only while their documents
    /// still read as they did.
    /// </summary>
    private async Task<RuleEditorOutcome?> EditHtmlRulesAsync( EditingSession session, ImmutableArray<string> documents, RuleKindTabs tabs )
    {
        var request = new HtmlRulesRequest( HtmlTransformRules, documents, session.PreviewHtmlTransformsAsync, Files: files, Tabs: tabs );
        if ( await host.HtmlRulesAsync( request ) is not { } choice )
            return null;
        return new( () => HtmlTransformRules = choice.Rules,
            ct => session.ApplyHtmlTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            AutomationText.HtmlRulesApplied );
    }

    /// <summary>
    /// Opens the move editor (#601) over the Revision under the same guards as the rule editors: its dry runs change nothing,
    /// and the plan it returns is written as one undoable step only while no document refuses it and every document it changes
    /// still reads as it did.
    /// </summary>
    private Task MoveElementsAsync() => EditRulesAsync( MoveElementsCommand,
        async ( session, _, _ ) =>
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
    private Task EditRulesAsync( string command, Func<EditingSession, ImmutableArray<string>, Func<bool>, Task<RuleEditorOutcome?>> edit ) => host.RunAsync( async work =>
    {
        if ( host.CommandRefused( command ) )
            return;
        var session = Session;
        var book = session.Project.After!;

        if ( await edit( session, [ .. book.AllDocuments.Select( document => document.Path ) ], Current ) is not { } outcome || !Current() )
            return;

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

        return;

        bool Current()
        {
            if ( !work.IsCurrent || host.Closed )
                return false;
            if ( ReferenceEquals( session, Session ) && ReferenceEquals( book, session.Project.After ) )
                return true;
            host.Report( ProjectsErrors.SourceTransformationChanged );
            return false;
        }
    } );

    /// <summary>The print profile's output settings that suggest where a text normalization review starts.</summary>
    private const string TransliterateSetting = "transliterate", PunctuationSetting = "punctuation";

    /// <summary>
    /// Opens the text normalization review (#451) over the Revision, starting from the normalization the print profile
    /// suggests. Its previews read copies of the Revision with its valid drafts and change nothing; the accepted changes are
    /// written as one undoable step only while every document they change still reads as it did in the preview.
    /// </summary>
    private Task NormalizeTextAsync() => EditRulesAsync( NormalizeTextCommand,
        async ( session, _, _ ) =>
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
    private Task ReviewHeuristicsAsync() => EditRulesAsync( HeuristicsCommand,
        async ( session, _, _ ) =>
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
    private async Task ReviewStructureAsync( string command )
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
