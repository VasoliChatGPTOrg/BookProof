namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #466 ("Use shared author CSS and real document editor, not dummy text; catalog named/generated styles, usage
    // count, inherited/computed properties, selector/source context, find instances ...; explicit style operations via
    // existing transactions"): the class inventory lists every class of the open revision from its live sources, with
    // the rules that define it and its effect at its first use, opens a rule or that use in the real editor, and changes
    // neither the book, a draft nor the history.
    private void StyleInventoryChecks() => Test( "The class inventory lists the book's classes from the live draft with rules, uses and effect, and opens a rule or the first use without changing anything",
        () =>
    {
        var studio = OpenRevisionSource( StylesPanelChapter.Replace( "<p>Plain paragraph.</p>", "<p class='ghost'>Plain paragraph.</p>" ) );
        var buffer = ReviseDraft( studio, "<p class='ghost'>", "<p class='prose'>Drafted prose.</p><p class='ghost'>" );
        var draft = buffer.Draft;
        Execute( studio, "view-design" );
        var baseline = Snapshot( studio.Session.Project.After! );
        var undoDepth = studio.Session.HistoryCount;
        Check( buffer.Modified && studio.CommandUnavailable( "style-inventory" ) is null
            && studio.SearchCommandsFor( UiText.StyleInventoryCommandTitle ).Any( match => match.Id == "style-inventory" && match.DisabledReason is null ),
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
        Check( prose is { Origin: StyleClassOrigin.Author, Uses: 3, Rules: [ { Resource: "book.xhtml", Selector: ".prose" } ] } && prose.Style is not null && prose.Documents.SequenceEqual( [ "book.xhtml" ] )
            && ghost is { Origin: StyleClassOrigin.Undefined, Uses: 1, Rules.Length: 0 },
            "The inventory does not list the classes of the draft with their rules and uses: " + string.Join( "; ", offered?.Classes.Select( entry => $"{entry.Origin} {entry.ClassName} {entry.Uses}" ) ?? [] ) );
        Check( effect is { Use: { Path: "book.xhtml", BlockIndex: 0, Excerpt: "Alpha paragraph." } }
            && effect.Properties.Single( property => property.Property == "font-style" ) is { Computed: "italic", Declarations: [ { Selector: ".prose", Applied: true } ] },
            "The effect of the class is not the cascade of its first use" );
        Check( studio.GlobalStatus.Text == UiText.Format( UiText.StyleInventoryOpened, "book.xhtml" ) && studio.State.ActivePath == "book.xhtml" && buffer.Draft == draft && buffer.Modified,
            "Opening the rule lost the draft or did not open its document: " + studio.GlobalStatus.Text );

        // The first use opens as Find instances opens a use: in place, with the draft kept.
        studio.DialogAnswers.StyleInventory = request =>
        {
            var use = request.Effect( "ghost" )!.Use;
            return Task.FromResult<StyleInventoryChoice?>( new( use.Path, use.SourceOffset, use.BlockIndex ) );
        };
        Execute( studio, "view-design" );
        Execute( studio, "style-inventory" );
        Check( studio.StyleSelection is { Index: 3 } && buffer.Draft == draft, $"The first use of the class was not opened in place: {studio.StyleSelection}" );

        // A place found in a source that changed while the dialog was open is not opened.
        studio.DialogAnswers.StyleInventory = request =>
        {
            var use = request.Effect( "ghost" )!.Use;
            studio.Session.UpdateDraft( buffer, draft.Replace( "Alpha paragraph.", "Alpha changed." ) );
            return Task.FromResult<StyleInventoryChoice?>( new( use.Path, use.SourceOffset, use.BlockIndex ) );
        };
        Execute( studio, "style-inventory" );
        Check( studio.GlobalStatus.Text == UiText.StyleUsageContextChanged, "A place in a changed source was opened: " + studio.GlobalStatus.Text );
        studio.Session.UpdateDraft( buffer, draft );
        studio.DialogAnswers.StyleInventory = _ => Task.FromResult<StyleInventoryChoice?>( null );
        Execute( studio, "style-inventory" );

        // The native dialog shows the same request: the class list, the rules of the chosen class and its effect.
        var dialog = new StyleInventoryDialog( offered! with
        {
            SelectedClass = "prose"
        } );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var classes = Find<ListBox>( dialog, "StyleInventoryClasses" );
        var rules = Find<ListBox>( dialog, "StyleInventoryRules" );
        var shown = Find<ListBox>( dialog, "StyleInventoryEffect" );
        var open = Find<Button>( dialog, "StyleInventoryOpenRule" );
        var go = Find<Button>( dialog, "StyleInventoryGoToUse" );
        Check( classes.ItemCount == offered!.Classes.Length && classes.SelectedItem?.ToString() == UiText.Format( UiText.StyleInventoryRow, UiText.StyleOriginAuthor, "prose", 3, 1 )
            && rules.ItemCount == 1 && rules.Items[ 0 ]!.ToString()!.Contains( "font-style: italic;", StringComparison.Ordinal ) && shown.Items.Any( item => item!.ToString()!.Contains( "font-style: italic", StringComparison.Ordinal ) )
            && open.IsEnabled && go.IsEnabled,
            "The dialog does not show the chosen class with its rule and effect" );
        SaveCapture( dialog, "style-inventory-dialog.png" );
        classes.SelectedIndex = offered.Classes.ToList().FindIndex( entry => entry.ClassName == "ghost" );
        Check( rules.ItemCount == 0 && !open.IsEnabled && go.IsEnabled && Find<TextBlock>( dialog, "StyleInventoryNote" ).Text!.Contains( UiText.StyleInventoryNoRules, StringComparison.Ordinal ),
            "An undefined class does not say that no stylesheet defines it" );
        dialog.Close();

        Check( buffer.Draft == draft && buffer.Modified && Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == undoDepth, "The class inventory changed the book, the draft or the history" );
        studio.CloseTestSession();
    } );
}
