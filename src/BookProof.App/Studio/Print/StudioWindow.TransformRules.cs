using System.Text;
using Vipl.BookProof.Automation.Localization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string TextRulesCommand = "print-text-rules";
    private const string AddTextRuleCommand = "print-add-rule";
    private const string CssRulesCommand = "print-css-rules";
    private const string HtmlRulesCommand = "print-html-rules";
    private const string MoveElementsCommand = "print-move-elements";

    /// <summary>
    /// The project's text transform rules (#585). The editor starts from them and keeps them when the user confirms a review
    /// for the current revision, even if a changed draft prevents applying it. They are saved with the project as a rules file
    /// and, as the owner decided on 2026-12-10, in the user data settings, from which a project without text rules starts.
    /// </summary>
    internal TransformRuleSet TransformRules
    {
        get => State.TextTransformRules is { } text ? TransformRuleFile.Parse( text ) : UserRules( library => library.Text, TransformRuleFile.Parse, TransformRuleSet.Empty );
        private set
        {
            State.TextTransformRules = KeepRulesFile( State.TextTransformRules, value.Rules.IsEmpty ? null : TransformRuleFile.Serialize( value ) );
            KeepUserRules( library => library with
            {
                Text = State.TextTransformRules
            } );
        }
    }

    /// <summary>The project's CSS transform rules, kept and saved like the text rules.</summary>
    internal CssTransformRuleSet CssTransformRules
    {
        get => State.CssTransformRules is { } text ? CssTransformRuleFile.Parse( text ) : UserRules( library => library.Css, CssTransformRuleFile.Parse, CssTransformRuleSet.Empty );
        private set
        {
            State.CssTransformRules = KeepRulesFile( State.CssTransformRules, value.Rules.IsEmpty ? null : CssTransformRuleFile.Serialize( value ) );
            KeepUserRules( library => library with
            {
                Css = State.CssTransformRules
            } );
        }
    }

    /// <summary>The project's HTML transform rules, kept and saved like the text rules.</summary>
    internal HtmlTransformRuleSet HtmlTransformRules
    {
        get => State.HtmlTransformRules is { } text ? HtmlTransformRuleFile.Parse( text ) : UserRules( library => library.Html, HtmlTransformRuleFile.Parse, HtmlTransformRuleSet.Empty );
        private set
        {
            State.HtmlTransformRules = KeepRulesFile( State.HtmlTransformRules, value.Rules.IsEmpty ? null : HtmlTransformRuleFile.Serialize( value ) );
            KeepUserRules( library => library with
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
        if ( kind( _runtime.RuleLibrary.Read() ) is not { } text )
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

    /// <summary>Keeps the project's rules of one kind as the person's rules of that kind; a failed write leaves the previous file.</summary>
    private void KeepUserRules( Func<UserRuleLibrary, UserRuleLibrary> change ) => _runtime.RuleLibrary.Keep( change );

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
        while ( _nextRuleEditor is { } kind && !_closed )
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

    /// <summary>The rules files every rule editor imports and exports (#585), through the window's pickers and storage.</summary>
    private RuleFiles RuleFiles => new( OpenRulesFileAsync, SaveRulesFileAsync );

    private async Task<( string Name, string Text )?> OpenRulesFileAsync()
    {
        if ( await PickLiveAsync( AutomationText.TransformRulesImport, [ FilePatterns.TransformRulesPattern ] ) is not { } path || _closed )
            return null;
        var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None );
        return ( Path.GetFileName( path ), Encoding.UTF8.GetString( bytes.AsSpan() ) );
    }

    private async Task<string?> SaveRulesFileAsync( string serialized )
    {
        if ( await SaveLivePathAsync( FilePatterns.TransformRulesFileName, FilePatterns.TransformRulesPattern ) is not { } path || _closed )
            return null;
        await Storage.WriteTransformRulesAsync( serialized, path, ProtectedFileInputs() );
        return Path.GetFileName( path );
    }

    private void RegisterTransformRuleCommands()
    {
        _commandRouter.Register( TextRulesCommand, () => OpenRuleEditorAsync( EditTransformRulesAsync( TextRulesCommand, false ) ), RevisionUnavailable );
        _commandRouter.Register( AddTextRuleCommand, () => OpenRuleEditorAsync( EditTransformRulesAsync( AddTextRuleCommand, true ) ), RevisionUnavailable );
        _commandRouter.Register( CssRulesCommand, () => OpenRuleEditorAsync( EditCssRulesAsync() ), RevisionUnavailable );
        _commandRouter.Register( HtmlRulesCommand, () => OpenRuleEditorAsync( EditHtmlRulesAsync() ), RevisionUnavailable );
        _commandRouter.Register( MoveElementsCommand, MoveElementsAsync, RevisionUnavailable );
    }

    /// <summary>
    /// Opens the transform rule editor (#454) over the Revision. Its dry runs read copies of the Revision with its valid drafts
    /// and change nothing; the accepted changes it returns are written as one undoable step only if every document they
    /// change still reads as it did in the dry run, so a draft or document changed meanwhile refuses them unwritten.
    /// </summary>
    private Task EditTransformRulesAsync( string command, bool addRule ) => EditRulesAsync( command,
        async ( session, documents ) =>
    {
        var request = new TransformRulesRequest( TransformRules, addRule, documents, session.PreviewTextTransformsAsync, Files: RuleFiles, Tabs: RuleTabs( AutomationStageKind.Text ) );
        if ( await Dialogs.TransformRulesAsync( this, request ) is not { } choice )
            return null;
        return new( () => TransformRules = choice.Rules,
            ct => session.ApplyTextTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            UiText.TransformRulesApplied );
    } );

    /// <summary>
    /// Opens the CSS rule editor (#455) over the Revision under the same guards as the text rule editor: a dry run changes
    /// nothing, and the accepted style changes are written as one undoable step only while their documents still read as they did.
    /// </summary>
    private Task EditCssRulesAsync() => EditRulesAsync( CssRulesCommand,
        async ( session, documents ) =>
    {
        var request = new CssRulesRequest( CssTransformRules, documents, session.PreviewCssTransformsAsync, Files: RuleFiles,
            InlineStylesRefused: !session.Project.Profile.AllowInlineStyles, Tabs: RuleTabs( AutomationStageKind.Css ) );
        if ( await Dialogs.CssRulesAsync( this, request ) is not { } choice )
            return null;
        return new( () => CssTransformRules = choice.Rules,
            ct => session.ApplyCssTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            UiText.CssRulesApplied );
    } );

    /// <summary>
    /// Opens the HTML rule editor (#456) over the Revision under the same guards as the other rule editors: a dry run
    /// changes nothing, and the accepted structural changes are written as one undoable step only while their documents
    /// still read as they did.
    /// </summary>
    private Task EditHtmlRulesAsync() => EditRulesAsync( HtmlRulesCommand,
        async ( session, documents ) =>
    {
        var request = new HtmlRulesRequest( HtmlTransformRules, documents, session.PreviewHtmlTransformsAsync, Files: RuleFiles, Tabs: RuleTabs( AutomationStageKind.Html ) );
        if ( await Dialogs.HtmlRulesAsync( this, request ) is not { } choice )
            return null;
        return new( () => HtmlTransformRules = choice.Rules,
            ct => session.ApplyHtmlTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, ct ),
            choice.Changes.Accepted.Count,
            UiText.HtmlRulesApplied );
    } );

    /// <summary>
    /// Opens the move editor (#601) over the Revision under the same guards as the rule editors: its dry runs change nothing,
    /// and the plan it returns is written as one undoable step only while no document refuses it and every document it changes
    /// still reads as it did.
    /// </summary>
    private Task MoveElementsAsync() => EditRulesAsync( MoveElementsCommand,
        async ( session, _ ) =>
    {
        if ( await Dialogs.MoveElementsAsync( this, new( session.PreviewHtmlMoveAsync ) ) is not { } plan )
            return null;
        return new( null,
            async ct =>
            {
                await session.ApplyHtmlMoveAsync( plan, ct );
                return plan.Changes;
            },
            plan.Findings.Sum( finding => finding.Moved.Length ),
            UiText.MoveElementsApplied );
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
    private Task EditRulesAsync( string command, Func<EditingSession, ImmutableArray<string>, Task<RuleEditorOutcome?>> edit ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var session = Session;
        var book = session.Project.After!;
        if ( await edit( session, [ .. book.AllDocuments.Select( document => document.Path ) ] ) is not { } outcome )
            return;
        if ( !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, session.Project.After ) )
        {
            GlobalStatus.Text = ErrorText.SourceTransformationChanged;
            return;
        }

        outcome.KeepRules?.Invoke();
        try
        {
            var written = await outcome.Apply( work.Token );
            if ( written.IsEmpty )
            {
                GlobalStatus.Text = AutomationText.TransformRulesNothingWritten;
                return;
            }

            await RefreshAfterDraftEditAsync();
            GlobalStatus.Text = UiText.Format( outcome.AppliedStatus, outcome.Accepted, written.Length );
        }
        catch ( BookOperationRefusedException refused )
        {
            GlobalStatus.Text = refused.Message;
        }
    } );
}
