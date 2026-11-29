using Avalonia.Automation;
using Avalonia.LogicalTree;

internal sealed partial class GuiSuite
{
    private const string StylesPanelChapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>.prose { font-style: italic; }</style></head><body>"
        + "<p class='prose'>Alpha paragraph.</p><p class='prose'>Beta paragraph.</p><p>Plain paragraph.</p></body></html>";

    /// <summary>The paragraph count the Styles panel shows beside the style with <paramref name="styleId"/>.</summary>
    private static string? StylesPanelCount( StudioWindow studio, string styleId ) => studio.StylesPanelList.Children
        .OfType<StackPanel>()
        .Where( row => row.Children.OfType<Button>().Any( button => button.Tag as string == "select-style:" + styleId ) )
        .Select( row => row.Children.OfType<TextBlock>().Single().Text )
        .SingleOrDefault();

    /// <summary>Runs the panel's own ribbon command and checks that it shows and selects the panel with <paramref name="content"/>.</summary>
    private void ShowPanelByCommand( StudioWindow studio, string pane, Control content )
    {
        Execute( studio, "panel-" + pane );
        studio.UpdateLayout();
        var dock = studio.ToolDock!;
        Check( !dock.IsHidden( pane ) && dock.IsSelected( pane ) && dock.ContentFor( pane ).GetLogicalDescendants().Contains( content ),
            $"The {pane} panel command did not show the panel with its content" );
    }

    private void StylesPanelChecks()
    {
        Test( "The Styles panel lists the book's styles with their use, applies them through the gallery commands and docks apart from the Inspector",
            () =>
        {
            var studio = OpenRevisionSource( StylesPanelChapter );
            var dock = studio.ToolDock!;
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            var inspectorShown = studio.InspectorHost.IsVisible;
            Check( dock.IsHidden( "styles" ) && !studio.SearchCommandsFor( "panel-styles" ).Any( match => match.Id == "panel-styles" && match.DisabledReason is not null ),
                "The Styles panel was not a hidden, available panel at start" );

            ShowPanelByCommand( studio, "styles", studio.StylesPanelList );
            var bodyUses = StyleUsage.Counts( book, BookStyles.Catalog( book ) )[ BookStyles.BodyId ];
            Check( StylesPanelCount( studio, "class:prose" ) == UiText.Format( UiText.StyleParagraphCount, 2 ) && bodyUses >= 1 && StylesPanelCount( studio, BookStyles.BodyId ) == UiText.Format( UiText.StyleParagraphCount, bodyUses ),
                $"The Styles panel did not count the paragraphs of each style: prose {StylesPanelCount( studio, "class:prose" )}, body {StylesPanelCount( studio, BookStyles.BodyId )}" );
            var count = studio.StylesPanelList.Children.OfType<StackPanel>().SelectMany( row => row.Children.OfType<TextBlock>() ).First();
            Check( AutomationProperties.GetName( count )?.Length > 0, "The style usage was not named for assistive technology" );
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts, "Showing the Styles panel changed the book" );

            Execute( studio, "toggle-panel:styles" );
            Check( dock.IsHidden( "styles" ) && studio.State.Docking?.Panes[ "styles" ].Hidden == true && studio.InspectorHost.IsVisible == inspectorShown,
                "The View toggle did not hide the Styles panel on its own or persist it" );
            Execute( studio, "panel-styles" );
            Check( !dock.IsHidden( "styles" ) && studio.State.Docking?.Panes[ "styles" ].Hidden == false && !dock.IsHidden( "inspector" ),
                "The Styles panel did not reopen apart from the Inspector" );

            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 2 );
            var apply = studio.StylesPanelList.Children.OfType<StackPanel>().SelectMany( row => row.Children.OfType<Button>() ).Single( button => button.Tag as string == "select-style:class:prose" );
            Check( apply.IsEnabled && apply.ContextMenu is not null, "The panel's style row was not an enabled gallery command with style actions" );
            Execute( studio, "select-style:class:prose" );
            studio.UpdateLayout();
            var applied = studio.Session.Project.After!;
            Check( StyleUsage.Counts( applied, BookStyles.Catalog( applied ) )[ "class:prose" ] == 3, "The panel's command did not apply the style: " + applied.GetDocumentSource( "book.xhtml" ) );
            Check( StylesPanelCount( studio, "class:prose" ) == UiText.Format( UiText.StyleParagraphCount, 3 ) && StylesPanelCount( studio, BookStyles.BodyId ) == UiText.Format( UiText.StyleParagraphCount, bodyUses - 1 ),
                "The Styles panel did not follow the book's change" );
            studio.CloseTestSession();
        } );

        Test( "Style usage lists every use of each style, opens the chosen one in Design and refuses a use whose draft changed",
            () =>
        {
            var studio = OpenRevisionSource( StylesPanelChapter );
            Execute( studio, "view-design" );
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            IReadOnlyList<StyleUsageEntry>? shown = null;
            studio.DialogAnswers.StyleUsage = usage =>
            {
                shown = usage;
                return Task.FromResult<StyleUse?>( null );
            };
            Execute( studio, "style-usage" );
            var prose = shown?.Single( entry => entry.Style.Id == "class:prose" ).Uses ?? [];
            Check( prose.Select( use => use.BlockIndex ).SequenceEqual( [ 0, 1 ] ) && shown!.Single( entry => entry.Style.Id == BookStyles.QuoteId ).Uses.IsEmpty,
                "Style usage did not list the prose uses and the unused quote style" );
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts && !studio.Session.CanUndo, "Cancelling style usage changed the book or its history" );

            studio.DialogAnswers.StyleUsage = usage => Task.FromResult<StyleUse?>( usage.Single( entry => entry.Style.Id == "class:prose" ).Uses[ 1 ] );
            Execute( studio, "style-usage" );
            Check( studio.State.ActivePath == "book.xhtml" && studio.StyleSelection is { Index: 1, Side: BookSide.Revision } && studio.GlobalStatus.Text == UiText.Format( UiText.StyleUseOpened, "book.xhtml", 2 ),
                $"Style usage did not open the chosen use: {studio.StyleSelection} / {studio.GlobalStatus.Text}" );

            studio.DialogAnswers.StyleUsage = usage =>
            {
                studio.Session.UpdateDraft( studio.Session.Open( BookSide.Revision, "book.xhtml" ), StylesPanelChapter.Replace( "Alpha", "Changed" ) );
                return Task.FromResult<StyleUse?>( usage.Single( entry => entry.Style.Id == "class:prose" ).Uses[ 0 ] );
            };
            Execute( studio, "style-usage" );
            Check( studio.GlobalStatus.Text == UiText.StyleUsageContextChanged || studio.GlobalStatus.Text == UiText.Format( UiText.StyleUsageDraftPending, "book.xhtml" ),
                "Style usage opened a use whose source changed after counting: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );
    }
}
