using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    // Issue #466 ("Use shared author CSS and real document editor, not dummy text; catalog named/generated styles, usage
    // count, inherited/computed properties, selector/source context, find instances ...; explicit style operations via
    // existing transactions"): the class inventory lists every class of the open revision from its live sources, with
    // the rules that define it and its effect at its first use, opens a rule or that use in the real editor, and changes
    // neither the book, a draft nor the history. Issue #599 ("review docked Styles surface") made the modal dialog of
    // #466 a pane that stays beside the documents and follows them, so the checks press the pane's buttons where they
    // answered the dialog.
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
        Assert.True( studio.ToolDock!.IsHidden( FormattingModule.InventoryPane ), "The class inventory opens without being asked for" );

        // The pane holds the classes of the draft; the rule of the chosen class is opened where it stands.
        Execute( studio, "style-inventory" );
        Assert.True( !studio.ToolDock.IsHidden( FormattingModule.InventoryPane ) && studio.ToolDock.IsSelected( FormattingModule.InventoryPane ), "The command does not show the class inventory" );
        ChooseClass( studio, ".prose" );
        Assert.True( ClassRows( studio, "Classes" ).Contains( ClassRow( ".prose", FormattingText.StyleOriginAuthor, 3 ) ) && ClassRows( studio, "Classes" ).Contains( ClassRow( ".ghost", FormattingText.StyleOriginUndefined, 1 ) ),
            "The inventory does not list the classes of the draft with their uses: " + string.Join( "; ", ClassRows( studio, "Classes" ) ) );
        Assert.True( ClassRows( studio, "Rules" ) is [ var defined ] && defined.StartsWith( ".prose · book.xhtml:1", StringComparison.Ordinal ) && defined.Contains( "font-style: italic;", StringComparison.Ordinal ),
            "The chosen class does not show its rule: " + string.Join( "; ", ClassRows( studio, "Rules" ) ) );
        Assert.True( ClassText( studio, "Use" ) == "book.xhtml · paragraph 1 · <p> Alpha paragraph." && ClassRows( studio, "Effect" ).Any( property => property.StartsWith( "font-style: italic", StringComparison.Ordinal ) && property.Contains( ".prose", StringComparison.Ordinal ) ),
            "The effect of the class is not the cascade of its first use: " + ClassText( studio, "Use" ) );
        SaveCapture( studio, "style-inventory.png" );
        Press( studio, "OpenRule" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleInventoryOpened, "book.xhtml" ) && studio.State.ActivePath == "book.xhtml" && buffer.Draft == draft && buffer.Modified,
            "Opening the rule lost the draft or did not open its document: " + studio.GlobalStatus.Text );

        // The first use opens as Find instances opens a use: in place, with the draft kept. An undefined class says that
        // no stylesheet defines it.
        Execute( studio, "view-design" );
        ChooseClass( studio, ".ghost" );
        Assert.True( Inventory<TextBlock>( studio, "NoRules" ).IsVisible && !Inventory<ListBox>( studio, "Rules" ).IsVisible
            && !Inventory<Button>( studio, "OpenRule" ).IsEnabled && Inventory<Button>( studio, "GoToUse" ).IsEnabled,
            "An undefined class does not say that no stylesheet defines it" );
        Press( studio, "GoToUse" );
        Assert.True( studio.StyleSelection is { Index: 3 } && buffer.Draft == draft, $"The first use of the class was not opened in place: {studio.StyleSelection}" );

        // A place found in a source that has changed since is not opened, and the pane follows the change.
        studio.Session.UpdateDraft( buffer, draft.Replace( "Alpha paragraph.", "Alpha <span class='late'>changed</span>." ) );
        Press( studio, "GoToUse" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleInventoryPlaceChanged, "book.xhtml" ), "A place in a changed source was opened: " + studio.GlobalStatus.Text );
        Assert.True( ClassRows( studio, "Classes" ).Contains( ClassRow( ".late", FormattingText.StyleOriginUndefined, 1 ) ) && ChosenClass( studio ).StartsWith( ".ghost", StringComparison.Ordinal ),
            "The inventory does not follow the draft, or it lost the chosen class: " + ChosenClass( studio ) );
        studio.Session.UpdateDraft( buffer, draft );
        Pump( studio.WhenIdleAsync() );
        Assert.False( ClassRows( studio, "Classes" ).Any( row => row.StartsWith( ".late", StringComparison.Ordinal ) ), "A class of a draft that was taken back is still listed" );

        Assert.True( studio.Session.HistoryCount == undoDepth && buffer.Draft == draft && buffer.Modified && Preserved( studio.Session.Project.After!, baseline ), "The class inventory changed the book, the draft or the history" );
    }

    // Issue #599 ("Inventory valid stylesheet drafts (currently committed only; drafts block navigation), exact nested
    // conditional rule locations"; "Preserve ... draft/history safety"; "Test invalid/multiple draft CSS, undo"),
    // follow-up to #466: the inventory reads the drafts of several stylesheets, opens a nested rule at its own place in
    // the draft, refuses a place in a source that changed or whose draft is invalid, and changes neither the committed
    // stylesheets, the drafts nor the history. The pane replaced the dialog these checks answered.
    [ AvaloniaFact( DisplayName = "The class inventory reads stylesheet drafts, opens a nested rule in the draft and does not navigate a changed or invalid source" ) ]
    public void StyleInventoryStylesheetDraftChecks()
    {
        const string secondStylesheet = "extra.css", firstDraft = "p { margin: 0 }\n@media screen {\n  .fresh { color: red; }\n}\n", secondDraft = ".fresh.more { color: blue; }\n";
        var fixture = NavigationBook();
        AddManifestResource( fixture, "style", DraftStylesheet, "text/css", "p { margin: 0 }" );
        AddManifestResource( fixture, "extra", secondStylesheet, "text/css", ".old { color: gray; }" );
        var studio = OpenRevision( Completed( Book.LoadBytesAsync( fixture.Name, Completed( fixture.ExportBytesAsync() ) ) ) );
        var book = studio.Session.Project.After!;
        Execute( studio, "style-inventory" );
        Assert.True( ClassRows( studio, "Classes" ).Contains( ClassRow( ".old", FormattingText.StyleOriginAuthor, 0 ) ), "The inventory does not list the committed classes: " + string.Join( "; ", ClassRows( studio, "Classes" ) ) );
        var ( first, second ) = ( studio.Session.Open( BookSide.Revision, DraftStylesheet ), studio.Session.Open( BookSide.Revision, secondStylesheet ) );
        studio.Session.UpdateDraft( first, firstDraft );
        studio.Session.UpdateDraft( second, secondDraft );
        Pump( studio.WhenIdleAsync() );
        var baseline = Snapshot( book );
        var undoDepth = studio.Session.HistoryCount;

        ChooseClass( studio, ".fresh" );
        Assert.True( ChosenClass( studio ) == ClassRow( ".fresh", FormattingText.StyleOriginAuthor, 0 ) && !ClassRows( studio, "Classes" ).Any( row => row.StartsWith( ".old", StringComparison.Ordinal ) )
            && ClassRows( studio, "Rules" ).Select( rule => rule.Split( '\n' )[ 0 ] ).SequenceEqual( [ UiText.Format( FormattingText.StyleInventoryRule, ".fresh.more", secondStylesheet, 1 ), UiText.Format( FormattingText.StyleInventoryRuleConditional, ".fresh", DraftStylesheet, 3, "@media screen" ) ] ),
            "The inventory does not read the drafts of both stylesheets with the nested rule at its place: " + string.Join( " | ", ClassRows( studio, "Rules" ) ) );
        Press( studio, "OpenRule" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleInventoryOpened, secondStylesheet ) && studio.State.ActivePath == secondStylesheet, "A rule of a stylesheet draft was not opened: " + studio.GlobalStatus.Text );

        // A stylesheet whose draft changed after it was read is not navigated; read again, its nested rule opens at its place.
        Inventory<ListBox>( studio, "Rules" ).SelectedIndex = 1;
        studio.Session.UpdateDraft( first, firstDraft + "/* later */" );
        Press( studio, "OpenRule" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleInventoryPlaceChanged, DraftStylesheet ) && studio.State.ActivePath == secondStylesheet, "A place in a changed stylesheet draft was opened: " + studio.GlobalStatus.Text );
        Assert.True( Inventory<ListBox>( studio, "Rules" ).SelectedIndex == 1, "Reading the classes again lost the chosen rule" );
        Press( studio, "OpenRule" );
        Assert.True( studio.State.ActivePath == DraftStylesheet && studio.Views[ BookSide.Revision ].Editors[ DraftStylesheet ].CaretOffset == firstDraft.IndexOf( ".fresh", StringComparison.Ordinal ),
            "The nested rule was not opened at its own place in the draft: " + studio.Views[ BookSide.Revision ].Editors[ DraftStylesheet ].CaretOffset );
        studio.Session.UpdateDraft( first, firstDraft );

        // A document whose draft is invalid is read as it last was valid, and no place in it is opened.
        var chapter = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var valid = chapter.Draft;
        studio.Session.UpdateDraft( chapter, valid.Replace( "</body>", "<p class='fresh'>last</p></body>", StringComparison.Ordinal ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( ChosenClass( studio ) == ClassRow( ".fresh", FormattingText.StyleOriginAuthor, 1 ), "The use in the draft was not counted: " + ChosenClass( studio ) );
        studio.Session.UpdateDraft( chapter, valid.Replace( "</body>", "<p class='fresh'>unclosed</body>", StringComparison.Ordinal ) );
        Pump( studio.WhenIdleAsync() );
        Press( studio, "GoToUse" );
        Assert.True( chapter.Error is not null && ChosenClass( studio ) == ClassRow( ".fresh", FormattingText.StyleOriginAuthor, 1 ) && studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleInventoryPlaceChanged, "second.xhtml" ),
            "A place in a document with an invalid draft was opened, or the invalid draft was read: " + studio.GlobalStatus.Text );
        studio.Session.UpdateDraft( chapter, valid );

        Assert.True( first.Draft == firstDraft && second.Draft == secondDraft && first.Modified && second.Modified && studio.Session.HistoryCount == undoDepth && Preserved( studio.Session.Project.After!, baseline ),
            "The class inventory changed a stylesheet, a draft or the history" );
    }

    // Issue #599 ("reuse existing transactional style commands for edits. Preserve effective cascade, live preview, usage
    // counts, draft/history safety"; "Test ... undo"): Modify definition is the style library's own command, so it is one
    // undoable step, and the pane shows the changed definition and cascade and the former ones after Undo.
    [ AvaloniaFact( DisplayName = "Modifying a definition from the class inventory is one undoable step that the inventory follows" ) ]
    public void StyleInventoryModifyChecks()
    {
        var studio = OpenRevisionSource( StylesPanelChapter.Replace( "<p>Plain paragraph.</p>", "<p class='ghost'>Plain paragraph.</p>" ) );
        var lead = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead" );
        List<string> edited = [];
        studio.DialogAnswers.Style = style =>
        {
            edited.Add( style.Id );
            style.Properties[ CssProperties.MarginTop ] = "2em";
            return Task.FromResult<NamedStyle?>( style );
        };
        Pump( studio.Session.ModifyStyleAsync( lead ) );
        Pump( studio.RefreshLiveAsync() );
        studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), 2 );
        Execute( studio, "select-style:" + lead.Id, "style-inventory" );
        // The pane opens at the class of the style that is chosen in the gallery, under the name its user gave it.
        Assert.True( ChosenClass( studio ) == ClassRow( "Lead", FormattingText.StyleOriginNamed, 1 ), "The inventory does not open at the chosen style: " + ChosenClass( studio ) );
        var before = ( Rules: ClassRows( studio, "Rules" ), Effect: ClassRows( studio, "Effect" ), Book: Snapshot( studio.Session.Project.After! ), History: studio.Session.HistoryCount );
        Press( studio, "Modify" );
        Assert.True( studio.Session.HistoryCount == before.History + 1 && ClassRows( studio, "Rules" ).Single().Contains( "margin-top: 2em;", StringComparison.Ordinal )
            && ClassRows( studio, "Effect" ).Any( property => property.StartsWith( "margin-top: 32px · ", StringComparison.Ordinal ) ),
            "The inventory does not show the changed definition: " + string.Join( "; ", ClassRows( studio, "Rules" ) ) );
        Execute( studio, "undo" );
        Assert.True( ClassRows( studio, "Rules" ).SequenceEqual( before.Rules ) && ClassRows( studio, "Effect" ).SequenceEqual( before.Effect ) && Preserved( studio.Session.Project.After!, before.Book ),
            "Undo did not bring the former definition back: " + string.Join( "; ", ClassRows( studio, "Rules" ) ) );

        // The style library also knows a class that paragraphs carry although nothing defines it, so the same command defines it.
        ChooseClass( studio, ".ghost" );
        Assert.True( ChosenClass( studio ) == ClassRow( ".ghost", FormattingText.StyleOriginUndefined, 1 ) && ClassRows( studio, "Rules" ) is [], "The undefined class has a rule: " + ChosenClass( studio ) );
        Press( studio, "Modify" );
        Assert.True( edited.SequenceEqual( [ lead.Id, "class:ghost" ] ), "Other styles were opened for editing: " + string.Join( " ", edited ) );
        Assert.True( studio.Session.HistoryCount == before.History + 1 && ChosenClass( studio ) == ClassRow( ".ghost", FormattingText.StyleOriginAuthor, 1 )
            && ClassRows( studio, "Rules" ).Single().Contains( "margin-top: 2em;", StringComparison.Ordinal ),
            "The undefined class did not get its definition: " + ChosenClass( studio ) + "; " + string.Join( "; ", ClassRows( studio, "Rules" ) ) );

        // Find instances lists the uses of the class's own style.
        IReadOnlyList<StyleUsageEntry> listed = [];
        studio.DialogAnswers.StyleUsage = usage =>
        {
            listed = usage;
            return Task.FromResult<StyleUse?>( null );
        };
        ChooseClass( studio, "Lead" );
        Press( studio, "FindInstances" );
        Assert.True( listed is [ { Style: var found, Uses: [ { BlockIndex: 2 } ] } ] && found.Id == lead.Id, "Find instances does not list the uses of the chosen class" );
        // A refused command states its title, never the ID that names the style.
        Execute( studio, "find-style-instances:gone" );
        Assert.True( studio.GlobalStatus.Text!.Contains( EditWorkspaceText.RibbonFindInstances, StringComparison.Ordinal ) && !studio.GlobalStatus.Text.Contains( "gone", StringComparison.Ordinal ),
            "The failure names an internal ID: " + studio.GlobalStatus.Text );
    }

    // Issue #599 ("native GUI/capture approval"): the pane beside the text with a class of every origin, so a person can
    // review it in each application theme.
    internal void CaptureStyleInventory( GuiCaptureReport report )
    {
        var studio = OpenRevisionSource( StylesPanelChapter.Replace( "</style>", " @media print { .prose { color: black; } }</style>" )
            .Replace( "<p>Plain paragraph.</p>", "<p class='ghost'>Plain paragraph.</p><p>Named paragraph.</p><p>Heading paragraph.</p><p>Centred paragraph.</p>" ) );
        var lead = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead" );
        Pump( studio.Session.ModifyStyleAsync( lead ) );
        foreach ( var ( paragraph, command ) in new[]
        {
            ( 3, "select-style:" + lead.Id ), ( 4, "select-style:" + BookStyles.HeadingId( 2 ) ), ( 5, "align-center" )
        } )
        {
            Pump( studio.RefreshLiveAsync() );
            studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), paragraph );
            Execute( studio, command );
        }

        Execute( studio, "view-design", "style-inventory" );
        ChooseClass( studio, ".prose" );
        Assert.Equal( [ FormattingText.StyleOriginNamed, FormattingText.StyleOriginBuiltIn, FormattingText.StyleOriginAuthor, FormattingText.StyleOriginGenerated, FormattingText.StyleOriginUndefined ],
            ClassRows( studio, "Classes" ).Select( row => row.Split( " · " )[ 1 ] ).Distinct() );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            studio.UpdateLayout();
            report.Add( studio, "style-inventory-" + theme, "panel", theme );
        }
    }

    private static T Inventory<T>( StudioWindow studio, string name ) where T : Control => Find<T>( studio, "StudioStyleInventory" + name );

    private static string[] ClassRows( StudioWindow studio, string list ) => [ .. Inventory<ListBox>( studio, list ).Items.Select( item => item!.ToString()! ) ];

    private static string? ClassText( StudioWindow studio, string name ) => Inventory<TextBlock>( studio, name ).Text;

    private static string ChosenClass( StudioWindow studio ) => Inventory<ListBox>( studio, "Classes" ).SelectedItem?.ToString() ?? "";

    /// <summary>The row of a class that one document uses, or none does.</summary>
    private static string ClassRow( string name, string origin, int uses ) => name + " · " + UiText.Format( FormattingText.StyleInventoryRow, origin, uses, Math.Min( uses, 1 ) );

    private static void ChooseClass( StudioWindow studio, string name )
    {
        var classes = Inventory<ListBox>( studio, "Classes" );
        classes.SelectedIndex = Array.FindIndex( ClassRows( studio, "Classes" ), row => row.StartsWith( name + " · ", StringComparison.Ordinal ) );
        Assert.True( classes.SelectedIndex >= 0, "The inventory does not list " + name + ": " + string.Join( "; ", ClassRows( studio, "Classes" ) ) );
        Pump( studio.WhenIdleAsync() );
    }

    private static void Press( StudioWindow studio, string button )
    {
        Inventory<Button>( studio, button ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
    }
}
