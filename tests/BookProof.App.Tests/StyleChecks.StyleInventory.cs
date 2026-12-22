using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    // Issue #466 ("Use shared author CSS and real document editor, not dummy text; catalog named/generated styles, usage
    // count, inherited/computed properties, selector/source context, find instances ...; explicit style operations via
    // existing transactions"): the class inventory lists every class of the open revision from its live sources, with
    // the rules that define it and its effect at its first use, opens a rule or that use in the real editor, and changes
    // neither the book, a draft nor the history.
    [ AvaloniaFact( DisplayName = "The class inventory lists the book's classes from the live draft with rules, uses and effect, and opens a rule or the first use without changing anything" ) ]
    public void StyleInventoryChecks()
    {
        var studio = OpenRevisionSource( StylesPanelChapter.Replace( "<p>Plain paragraph.</p>", "<p class='ghost'>Plain paragraph.</p>" ) );
        var buffer = ReviseDraft( studio, "<p class='ghost'>", "<p class='prose'>Drafted prose.</p><p class='ghost'>" );
        var draft = buffer.Draft;
        Execute( studio, "view-design" );
        var baseline = Snapshot( studio.Session.Project.After! );
        var undoDepth = studio.Session.HistoryCount;
        Assert.True( buffer.Modified && studio.CommandUnavailable( "style-inventory" ) is null
            && studio.SearchCommandsFor( EditWorkspaceText.StyleInventoryCommandTitle ).Any( match => match is { Id: "style-inventory", DisabledReason: null } ),
            "The class inventory is not an available, searchable command over a revision" );

        // The request holds the classes of the draft; the chosen rule is opened where it stands.
        StyleInventoryRequest? offered = null;
        StyleClassEffect? effect = null;
        studio.DialogAnswers.StyleInventory = request =>
        {
            offered = request;
            effect = request.Effect( "prose" );
            var rule = request.Classes.Single( entry => entry.ClassName == "prose" ).Rules.Single();
            return Task.FromResult<StyleInventoryChoice?>( new( rule.Resource, rule.Offset ) );
        };
        Execute( studio, "style-inventory" );
        var prose = offered?.Classes.Single( entry => entry.ClassName == "prose" );
        var ghost = offered?.Classes.Single( entry => entry.ClassName == "ghost" );
        Assert.True( prose is { Origin: StyleClassOrigin.Author, Uses: 3, Rules: [ { Resource: "book.xhtml", Selector: ".prose" } ], Style: not null } && prose.Documents.SequenceEqual( [ "book.xhtml" ] )
            && ghost is { Origin: StyleClassOrigin.Undefined, Uses: 1, Rules.Length: 0 },
            "The inventory does not list the classes of the draft with their rules and uses: " + string.Join( "; ", offered?.Classes.Select( entry => $"{entry.Origin} {entry.ClassName} {entry.Uses}" ) ?? [] ) );
        Assert.True( effect is { Use: { Path: "book.xhtml", BlockIndex: 0, Excerpt: "Alpha paragraph." } }
            && effect.Properties.Single( property => property.Property == "font-style" ) is { Computed: "italic", Declarations: [ { Selector: ".prose", Applied: true } ] },
            "The effect of the class is not the cascade of its first use" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleInventoryOpened, "book.xhtml" ) && studio.State.ActivePath == "book.xhtml" && buffer.Draft == draft && buffer.Modified,
            "Opening the rule lost the draft or did not open its document: " + studio.GlobalStatus.Text );

        // The first use opens as Find instances opens a use: in place, with the draft kept.
        studio.DialogAnswers.StyleInventory = request =>
        {
            var use = request.Effect( "ghost" )!.Use;
            return Task.FromResult<StyleInventoryChoice?>( new( use.Path, use.SourceOffset, use.BlockIndex ) );
        };
        Execute( studio, "view-design" );
        Execute( studio, "style-inventory" );
        Assert.True( studio.StyleSelection is { Index: 3 } && buffer.Draft == draft, $"The first use of the class was not opened in place: {studio.StyleSelection}" );

        // A place found in a source that changed while the dialog was open is not opened.
        studio.DialogAnswers.StyleInventory = request =>
        {
            var use = request.Effect( "ghost" )!.Use;
            studio.Session.UpdateDraft( buffer, draft.Replace( "Alpha paragraph.", "Alpha changed." ) );
            return Task.FromResult<StyleInventoryChoice?>( new( use.Path, use.SourceOffset, use.BlockIndex ) );
        };
        Execute( studio, "style-inventory" );
        Assert.True( studio.GlobalStatus.Text == FormattingText.StyleUsageContextChanged, "A place in a changed source was opened: " + studio.GlobalStatus.Text );
        studio.Session.UpdateDraft( buffer, draft );
        studio.DialogAnswers.StyleInventory = _ => Task.FromResult<StyleInventoryChoice?>( null );
        Execute( studio, "style-inventory" );

        // The native dialog shows the same request: the class list, the rules of the chosen class and its effect.
        // Issue #677: Formatting owns the dialog's content; the check shows it in the application's dialog window.
        var dialog = new DialogViewWindow( new StyleInventoryDialog( offered! with
        {
            SelectedClass = "prose"
        } ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var classes = Find<ListBox>( dialog, "StyleInventoryClasses" );
        var rules = Find<ListBox>( dialog, "StyleInventoryRules" );
        var shown = Find<ListBox>( dialog, "StyleInventoryEffect" );
        var open = Find<Button>( dialog, "StyleInventoryOpenRule" );
        var go = Find<Button>( dialog, "StyleInventoryGoToUse" );
        Assert.True( classes.ItemCount == offered.Classes.Length && classes.SelectedItem?.ToString() == UiText.Format( FormattingText.StyleInventoryRow, FormattingText.StyleOriginAuthor, "prose", 3, 1 )
            && rules.ItemCount == 1 && rules.Items[ 0 ]!.ToString()!.Contains( "font-style: italic;", StringComparison.Ordinal ) && shown.Items.Any( item => item!.ToString()!.Contains( "font-style: italic", StringComparison.Ordinal ) )
            && open.IsEnabled && go.IsEnabled,
            "The dialog does not show the chosen class with its rule and effect" );
        SaveCapture( dialog, "style-inventory-dialog.png" );
        classes.SelectedIndex = offered.Classes.ToList().FindIndex( entry => entry.ClassName == "ghost" );
        Assert.True( rules.ItemCount == 0 && !open.IsEnabled && go.IsEnabled && Find<TextBlock>( dialog, "StyleInventoryNote" ).Text!.Contains( FormattingText.StyleInventoryNoRules, StringComparison.Ordinal ),
            "An undefined class does not say that no stylesheet defines it" );
        Assert.True( studio.Session.HistoryCount == undoDepth, "The class inventory changed the history" );
        CloseKeepingDraft( studio, dialog, buffer, draft, baseline, "The class inventory changed the book or the draft" );
    }

    // Issue #599 ("Inventory valid stylesheet drafts (currently committed only; drafts block navigation), exact nested
    // conditional rule locations"; "Preserve ... draft/history safety"; "Test invalid/multiple draft CSS, undo"),
    // follow-up to #466: the inventory reads the drafts of several stylesheets, opens a nested rule at its own place in
    // the draft, refuses a place in a source that changed or whose draft is invalid, and changes neither the committed
    // stylesheets, the drafts nor the history.
    [ AvaloniaFact( DisplayName = "The class inventory reads stylesheet drafts, opens a nested rule in the draft and does not navigate a changed or invalid source" ) ]
    public void StyleInventoryStylesheetDraftChecks()
    {
        const string secondStylesheet = "extra.css", firstDraft = "p { margin: 0 }\n@media screen {\n  .fresh { color: red; }\n}\n", secondDraft = ".fresh.more { color: blue; }\n";
        var fixture = NavigationBook();
        AddManifestResource( fixture, "style", DraftStylesheet, "text/css", "p { margin: 0 }" );
        AddManifestResource( fixture, "extra", secondStylesheet, "text/css", ".old { color: gray; }" );
        var studio = OpenRevision( Completed( Book.LoadBytesAsync( fixture.Name, Completed( fixture.ExportBytesAsync() ) ) ) );
        var book = studio.Session.Project.After!;
        var ( first, second ) = ( studio.Session.Open( BookSide.Revision, DraftStylesheet ), studio.Session.Open( BookSide.Revision, secondStylesheet ) );
        studio.Session.UpdateDraft( first, firstDraft );
        studio.Session.UpdateDraft( second, secondDraft );
        var baseline = Snapshot( book );
        var undoDepth = studio.Session.HistoryCount;

        StyleInventoryRequest? offered = null;
        Func<StyleInventoryRequest, StyleInventoryChoice?> choose = request =>
        {
            var rule = request.Classes.Single( entry => entry.ClassName == "fresh" ).Rules[ 0 ];
            return new( rule.Resource, rule.Offset );
        };
        studio.DialogAnswers.StyleInventory = request =>
        {
            offered = request;
            return Task.FromResult( choose( request ) );
        };
        Execute( studio, "style-inventory" );
        var fresh = offered!.Classes.Single( entry => entry.ClassName == "fresh" );
        Assert.True( fresh is { Origin: StyleClassOrigin.Author, Uses: 0 } && fresh.Rules.Select( rule => ( rule.Resource, rule.Line, rule.Condition ) ).SequenceEqual( [ ( secondStylesheet, 1, null ), ( DraftStylesheet, 3, "@media screen" ) ] )
            && offered.Classes.All( entry => entry.ClassName != "old" ) && firstDraft[ fresh.Rules[ 1 ].Offset .. ].StartsWith( ".fresh { color: red", StringComparison.Ordinal ),
            "The inventory does not read the drafts of both stylesheets with the nested rule at its place: " + string.Join( " | ", fresh.Rules.Select( rule => $"{rule.Resource}:{rule.Line} {rule.Condition}" ) ) );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleInventoryOpened, secondStylesheet ) && studio.State.ActivePath == secondStylesheet, "A rule of a stylesheet draft was not opened: " + studio.GlobalStatus.Text );

        // A stylesheet whose draft changed while the dialog was open is not navigated.
        choose = request =>
        {
            var rule = request.Classes.Single( entry => entry.ClassName == "fresh" ).Rules[ 1 ];
            studio.Session.UpdateDraft( first, firstDraft + "/* later */" );
            return new( rule.Resource, rule.Offset );
        };
        Execute( studio, "style-inventory" );
        Assert.True( studio.GlobalStatus.Text == FormattingText.StyleUsageContextChanged && studio.State.ActivePath == secondStylesheet, "A place in a changed stylesheet draft was opened: " + studio.GlobalStatus.Text );
        studio.Session.UpdateDraft( first, firstDraft );

        // A document whose draft is invalid is read as it last was valid, and no place in it is opened.
        var chapter = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var valid = chapter.Draft;
        studio.Session.UpdateDraft( chapter, valid.Replace( "</body>", "<p class='fresh'>unclosed</body>", StringComparison.Ordinal ) );
        choose = _ => new( "second.xhtml", 0 );
        Execute( studio, "style-inventory" );
        Assert.True( chapter.Error is not null && offered.Classes.Single( entry => entry.ClassName == "fresh" ).Uses == 0 && studio.GlobalStatus.Text == FormattingText.StyleUsageContextChanged,
            "A place in a document with an invalid draft was opened, or the invalid draft was read: " + studio.GlobalStatus.Text );
        studio.Session.UpdateDraft( chapter, valid );

        Assert.True( first.Draft == firstDraft && second.Draft == secondDraft && first.Modified && second.Modified && studio.Session.HistoryCount == undoDepth && Preserved( studio.Session.Project.After!, baseline ),
            "The class inventory changed a stylesheet, a draft or the history" );
    }
}
