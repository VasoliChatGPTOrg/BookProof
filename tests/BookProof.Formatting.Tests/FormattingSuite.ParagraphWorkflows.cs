using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

// The workflows that ask which paragraph properties to change, which left StudioWindow for the Formatting module when
// the module took over its whole domain (#677). They keep the requirements of the issues that introduced them:
//   #218 (74f19d1a) "Separate direct formatting from shared EPUB styles": the paragraph dialog shows the values of the
//        selected paragraphs, applies the answer as one undoable change, and an answer for paragraphs that changed
//        while the dialog was open is reported and not applied;
//   #219 (c13e97b4) "Promote selected local formatting into named styles": the named style takes the chosen local
//        properties and the selection follows the changed document;
//   #247 (ed137d34) "Create a named style from the selection's local properties": the new style becomes the selected
//        style, the paragraphs stay as they were and cancelling leaves the book untouched.
// The window's end-to-end checks of the same commands stay in GuiSuite.DirectFormatting and GuiSuite.StylePromotion;
// these checks hold the workflows without a window.
public sealed partial class FormattingSuite
{
    // #677. Completing a tag change must not move a newer selection back to the edited paragraph.
    [ Fact ]
    public async Task RetagPreservesNewerSelection()
    {
        var ( session, host, _, workflows ) = await ParagraphWorkspace();
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        router.RegisterContentGroup( () => workflows.Register( router, () => true ) );
        host.AfterEdit = () => host.StyleSelection = PromotionParagraph( session, 1 );
        Assert.Null( await router.ExecuteAsync( "paragraph-tag:h2" ) );
        Assert.Equal( PromotionParagraph( session, 1 ), host.StyleSelection );
        Assert.Equal( FormattingText.ParagraphTagChanged, Assert.Single( host.Reports ) );
    }

    // #677, #218. The shared router must recheck the live target and apply one edit to the selected paragraph only.
    [ Theory ]
    [ InlineData( "align-left", CssProperties.TextAlign, "left" ) ]
    [ InlineData( "align-center", CssProperties.TextAlign, "center" ) ]
    [ InlineData( "align-right", CssProperties.TextAlign, "right" ) ]
    [ InlineData( "justify", CssProperties.TextAlign, "justify" ) ]
    [ InlineData( "line-spacing:1.5", CssProperties.LineHeight, "1.5" ) ]
    [ InlineData( "insert-page-break", CssProperties.BreakBefore, "page" ) ]
    [ InlineData( "insert-page-break", CssProperties.PageBreakBefore, "always" ) ]
    public async Task ParagraphCommandTargets( string command, string property, string value )
    {
        var ( session, host, _, workflows ) = await ParagraphWorkspace();
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var writable = false;
        router.RegisterContentGroup( () => workflows.Register( router, () => writable ) );
        var history = session.HistoryCount;
        var other = DirectValue( session.Project.After!, "#two", property );
        Assert.Equal( FormattingText.SelectAWritableRevisionParagraphFirst, await router.ExecuteAsync( command ) );
        Assert.Equal( history, session.HistoryCount );
        writable = true;
        Assert.Null( await router.ExecuteAsync( command ) );
        Assert.Equal( history + 1, session.HistoryCount );
        Assert.Equal( 1, host.Refreshes );
        Assert.Equal( value, DirectValue( session.Project.After!, "#one", property ) );
        Assert.Equal( other, DirectValue( session.Project.After!, "#two", property ) );
    }

    /// <summary>The paragraphs a workflow asked about; a test decides whether they are still current when the answer arrives.</summary>
    private sealed class ParagraphTarget( ParagraphHost host, ParagraphSelection selection ) : IParagraphDialogTarget
    {
        public ParagraphSelection Selection => selection;

        public DocumentSelection? Range => null;

        public DesignDocument Model => new( host.Session.Project.After!.GetDocumentSource( selection.Path ), host.Session.Project.After, selection.Path );

        public bool IsCurrent => host.TargetCurrent;
    }

    /// <summary>A workspace without a window for the paragraph property workflows.</summary>
    private sealed class ParagraphHost : RecordingHost, IParagraphPropertyHost
    {
        internal ParagraphHost( EditingSession session ) : base( session ) => StyleSelection = PromotionParagraph( session );

        internal bool TargetCurrent { get; set; } = true;
        internal HashSet<string> RefusedCommands { get; } = [];
        public IReadOnlyList<ParagraphPropertyCaption> ParagraphProperties { get; } = [ new( CssProperties.FontFamily, "Font" ), new( CssProperties.TextAlign, "Alignment" ) ];

        public bool Refused( string command ) => RefusedCommands.Contains( command );

        public IParagraphDialogTarget CaptureParagraphs() => new ParagraphTarget( this, StyleSelection! );

        public async Task<bool> TryEditParagraphsAsync( Func<Task> edit )
        {
            await edit();
            AfterEdit?.Invoke();
            return true;
        }

        internal Action? AfterEdit { get; set; }
    }

    /// <summary>Answers the paragraph questions as a test scripts them; an unscripted question fails the test.</summary>
    private sealed class ParagraphDialogs : IParagraphPropertyDialogs
    {
        internal Func<ParagraphFormatRequest, ImmutableDictionary<string, string>?>? Properties { get; set; }
        internal Func<StyleUpdatePreview, ImmutableDictionary<string, string>?>? StyleUpdate { get; set; }
        internal Func<StyleSeed, string, StyleFromSelectionChoice?>? StyleFromSelection { get; set; }

        public Task<ImmutableDictionary<string, string>?> PropertiesAsync( ParagraphFormatRequest request ) => Task.FromResult( Scripted( Properties )( request ) );

        public Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( StyleUpdatePreview preview ) => Task.FromResult( Scripted( StyleUpdate )( preview ) );

        public Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( StyleSeed seed, string suggestedName ) => Task.FromResult( Scripted( StyleFromSelection )( seed, suggestedName ) );
    }

    private static readonly ImmutableDictionary<string, string> CenteredParagraph = ImmutableDictionary.CreateRange( StringComparer.Ordinal, [ KeyValuePair.Create( CssProperties.TextAlign, "center" ) ] );
    private static readonly ImmutableDictionary<string, string> MonospaceFont = ImmutableDictionary.CreateRange( StringComparer.Ordinal, [ KeyValuePair.Create( CssProperties.FontFamily, CssFontFamilies.Monospace ) ] );
    /// <summary>The direct formatting fixture with a local font and color on its first paragraph, and a workspace that selects it.</summary>
    private static async Task<( EditingSession Session, ParagraphHost Host, ParagraphDialogs Dialogs, ParagraphPropertyWorkflows Workflows )> ParagraphWorkspace()
    {
        var session = await LocallyFormattedParagraphAsync();
        ParagraphHost host = new( session );
        ParagraphDialogs dialogs = new();
        return ( session, host, dialogs, new( host, dialogs ) );
    }

    /// <summary>Runs the three workflows in turn and tells whether the book and its history stayed as they were.</summary>
    private static async Task<bool> EveryParagraphQuestionKeepsBookAsync( EditingSession session, ParagraphPropertyWorkflows workflows )
    {
        var book = session.Project.After!;
        var history = session.HistoryCount;
        await workflows.EditPropertiesAsync();
        await workflows.UpdateStyleAsync( BookStyles.BodyId );
        await workflows.CreateStyleAsync();
        return ReferenceEquals( book, session.Project.After ) && session.HistoryCount == history;
    }

    // #218: the dialog is asked with the selected paragraphs' current values and its answer is one undoable change.
    [ Fact( DisplayName = "The paragraph properties workflow asks with the selection's values and applies the answer in one undoable step" ) ]
    public async Task ParagraphChanges()
    {
        var ( session, host, dialogs, workflows ) = await ParagraphWorkspace();
        var history = session.HistoryCount;
        ParagraphFormatRequest? asked = null;
        dialogs.Properties = request =>
        {
            asked = request;
            return CenteredParagraph;
        };
        await workflows.EditPropertiesAsync();
        Assert.True( asked is { Paragraphs: 1, Fields.Length: 2 }
            && asked.Fields.Select( field => field.Label ).SequenceEqual( [ "Font", "Alignment" ] )
            && asked.Fields[ 0 ] is { Property: CssProperties.FontFamily, Mixed: false, Value: CssFontFamilies.Monospace },
            "The dialog was not asked with the workspace's captions and the paragraph's own values" );
        var after = session.Project.After!;
        Assert.True( DirectValue( after, "#one", CssProperties.TextAlign ) == "center"
            && DirectValue( after, "#two", CssProperties.TextAlign ) != "center", "The answer did not reach exactly the selected paragraph" );
        Assert.True( session.HistoryCount == history + 1
            && host.Refreshes == 1
            && host.Reports.SequenceEqual( [ FormattingText.DirectParagraphFormattingApplied ] ), "The change was not one reported step: " + string.Join( " | ", host.Reports ) );
        Assert.True( host.StyleSelection!.Revision == session.Open( BookSide.Revision, "a.xhtml" ).Revision, "The selection stayed on the replaced revision of its document" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( DirectValue( session.Project.After!, "#one", CssProperties.TextAlign ) != "center", "One Undo did not take the paragraph change back" );
    }

    // #218, #219, #247: every dialog only answers; a cancelled answer leaves the book, the history and the status alone.
    [ Fact( DisplayName = "A cancelled paragraph, style update or new style question changes neither the book nor its history" ) ]
    public async Task CancelParagraph()
    {
        var ( session, host, dialogs, workflows ) = await ParagraphWorkspace();
        var asked = 0;
        dialogs.Properties = _ => Asked<ImmutableDictionary<string, string>>();
        dialogs.StyleUpdate = _ => Asked<ImmutableDictionary<string, string>>();
        dialogs.StyleFromSelection = ( _, _ ) => Asked<StyleFromSelectionChoice>();
        var kept = await EveryParagraphQuestionKeepsBookAsync( session, workflows );
        Assert.True( kept && asked == 3 && host is { Refreshes: 0, Reports.Count: 0 }, "A cancelled question changed the book or reported a result" );
        return;
        T? Asked<T>()
            where T : class
        {
            asked ++;
            return null;
        }
    }

    // #218 (the paragraph dialog), #219 and #247 share the rule: an answer is applied only to the paragraphs it was asked for.
    [ Fact( DisplayName = "An answer that arrives after its paragraphs changed is reported and applied nowhere" ) ]
    public async Task StaleParagraph()
    {
        var ( session, host, dialogs, workflows ) = await ParagraphWorkspace();
        dialogs.Properties = _ => Late( CenteredParagraph );
        dialogs.StyleUpdate = _ => Late( MonospaceFont );
        dialogs.StyleFromSelection = ( _, _ ) => Late( new StyleFromSelectionChoice( "Accent", MonospaceFont ) );
        var kept = await EveryParagraphQuestionKeepsBookAsync( session, workflows );
        Assert.True( kept
            && host.Refreshes == 0
            && host.SelectedStyleId == BookStyles.BodyId, "A late answer changed the book, the history or the selected style" );
        Assert.True( host.Reports.SequenceEqual( Enumerable.Repeat( FormattingText.DirectParagraphTargetChanged, 3 ) ), "The user was not told why the answer was dropped" );
        return;
        T Late<T>( T answer )
        {
            host.TargetCurrent = false;
            return answer;
        }
    }

    // The commands' availability belongs to the workspace (#218, #219, #247): a refused command asks no question.
    [ Fact( DisplayName = "A refused paragraph command asks nothing and changes nothing" ) ]
    public async Task RefusedParagraph()
    {
        var ( session, host, _, workflows ) = await ParagraphWorkspace();
        host.RefusedCommands.UnionWith( [ ParagraphPropertyWorkflows.PropertiesCommand, StyleCommands.Update, StyleCommands.FromSelection ] );
        Assert.True( await EveryParagraphQuestionKeepsBookAsync( session, workflows )
            && host is { Refreshes: 0, Reports.Count: 0 }, "A refused command reached the book" );
    }

    // #219: the named style receives the checked local properties, its other consumers follow, and the selection moves to the new revision.
    [ Fact( DisplayName = "Updating a named style from the selection gives it the chosen properties and keeps the selection current" ) ]
    public async Task UpdateNamedStyle()
    {
        var ( session, host, dialogs, workflows ) = await ParagraphWorkspace();
        StyleUpdatePreview? offered = null;
        dialogs.StyleUpdate = preview =>
        {
            offered = preview;
            return PromotedFont;
        };
        await workflows.UpdateStyleAsync( BookStyles.BodyId );
        var after = session.Project.After!;
        var named = BookStyles.Catalog( after ).Single( style => style.Id == BookStyles.BodyId );
        Assert.True( offered is { Consumers: 3, Properties.Length: 3 }, "The preview did not offer the paragraph's local properties" );
        Assert.True( named.Properties[ CssProperties.FontFamily ] == CssFontFamilies.Monospace
            && !named.Properties.ContainsKey( CssProperties.Color )
            && DirectValue( after, "#two", CssProperties.FontFamily ) == CssFontFamilies.Monospace,
            "The style did not take exactly the chosen properties" );
        Assert.True( host.StyleSelection!.Revision == session.Open( BookSide.Revision, "a.xhtml" ).Revision
            && host.Refreshes == 1
            && host.Reports.SequenceEqual( [ ControlsText.Format( FormattingText.NamedStyleUpdatedFromSelection, offered!.Name ) ] ),
            "The workspace was not shown the updated style: " + string.Join( " | ", host.Reports ) );
    }

    // #247: the new style holds the checked property, becomes the selected style and leaves the paragraphs alone.
    [ Fact( DisplayName = "Creating a style from the selection selects the new style and leaves the paragraphs as they were" ) ]
    public async Task StyleFromSelection()
    {
        var ( session, host, dialogs, workflows ) = await ParagraphWorkspace();
        var paragraph = session.Project.After!.GetDocumentSource( "a.xhtml" );
        var history = session.HistoryCount;
        string? suggested = null;
        dialogs.StyleFromSelection = ( seed, name ) =>
        {
            suggested = name;
            Assert.True( seed is { Template.Id: BookStyles.BodyId }
                && seed.Properties.Any( property => property.Property == CssProperties.Color ), "The proposal did not start from the paragraph's style and local color" );
            return new( "Accent", ImmutableDictionary.CreateRange( StringComparer.Ordinal, [ KeyValuePair.Create( CssProperties.Color, "#123456" ) ] ) );
        };
        await workflows.CreateStyleAsync();
        var after = session.Project.After!;
        var created = BookStyles.Catalog( after ).Single( style => style.Name == "Accent" );
        var body = BookStyles.Catalog( after ).Single( style => style.Id == BookStyles.BodyId );
        Assert.True( suggested == ControlsText.Format( FormattingText.StyleFromSelectionName, BookStyles.DisplayName( body ) ), "The dialog was not offered a name derived from the paragraph's style: " + suggested );
        Assert.True( created.Properties[ CssProperties.Color ] == "#123456"
            && host.SelectedStyleId == created.Id
            && session.HistoryCount == history + 1, "The new style was not created in one step and selected" );
        Assert.True( after.GetDocumentSource( "a.xhtml" ) == paragraph, "Creating the style changed the selected paragraphs" );
        Assert.True( host.Refreshes == 1
            && host.Reports.SequenceEqual( [ ControlsText.Format( FormattingText.StyleCreatedFromSelection, "Accent", created.Selector ) ] ),
            "The workspace was not shown the new style: " + string.Join( " | ", host.Reports ) );
    }
}
