internal sealed partial class GuiSuite
{
    private static Task<ImmutableDictionary<string, string>?> ChoosePromotionFont() => Task.FromResult<ImmutableDictionary<string, string>?>(
        new Dictionary<string, string>
        {
            [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
        }.ToImmutableDictionary() );

    private StudioWindow PromotionWorkspace()
    {
        var studio = DirectWorkspace();
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var selection = new ParagraphSelection( buffer.Side, buffer.Path, 0, buffer.Revision );
        Pump( studio.Session.ApplyParagraphPropertiesAsync( selection, [ 0 ], new Dictionary<string, string>
        {
            [ CssProperties.FontFamily ] = CssFontFamilies.Monospace,
            [ CssProperties.Color ] = "#123456"
        } ) );
        Pump( studio.RefreshLiveAsync() );
        studio.SelectParagraph( buffer, 0 );
        Dispatcher.UIThread.RunJobs();
        return studio;
    }

    private void StylePromotionGuiChecks()
    {
        Test( "Style gallery context update and Styles ribbon command promote the chosen property and refresh other consumers",
            () =>
        {
            var studio = PromotionWorkspace();
            SelectRibbonPage( studio, StudioRibbonTab.Styles );
            var before = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var inspected = false;
            studio.DialogAnswers.StyleUpdate = preview =>
            {
                inspected = true;
                Check( preview.StyleId == BookStyles.BodyId && preview.Consumers == 2, "The approval targeted the wrong named style or scope" );
                return ChoosePromotionFont();
            };
            var gallery = Find<ContentControl>( studio, "StudioStyleGallery" );
            var card = gallery.GetVisualDescendants().OfType<Button>().First( button => button.ContextMenu is not null );
            var item = card.ContextMenu!.Items.OfType<MenuItem>().Single( item => Equals( item.Tag, "update-style:body" ) );
            Check( Equals( item.Tag, "update-style:body" ), "The gallery did not retain the tile's style identity" );
            item.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( inspected && studio.Commands[ "update-style-from-selection" ].Count > 0, "The context command or Styles ribbon placement was missing" );
            Check( studio.SearchCommandsFor( UiText.UpdateStyleFromSelection ).Any( match => match.Id == "update-style-from-selection" ), "Command search omitted style promotion" );
            var after = studio.Session.Project.After!;
            using ( var model = new DesignDocument( after.GetDocumentSource( "book.xhtml" ), after, "book.xhtml" ) )
            {
                Check( DesignDocument.ComputedValue( model.Blocks[ 1 ], CssProperties.FontFamily ) == CssFontFamilies.Monospace, "The other style consumer did not refresh" );
            }

            var named = BookStyles.Catalog( after ).Single( style => style.Id == BookStyles.BodyId );
            Check( named.Properties[ CssProperties.FontFamily ] == CssFontFamilies.Monospace && !named.Properties.ContainsKey( CssProperties.Color ), "The dialog promoted an unchecked local color" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == before, "GUI Undo did not restore the local override markup" );
            studio.CloseTestSession();
        } );

        Test( "A style approval whose source selection changes leaves the current book and draft untouched",
            () =>
        {
            var studio = PromotionWorkspace();
            Execute( studio, "view-code" );
            var revision = studio.Session.Project.After;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 0 );
            studio.DialogAnswers.StyleUpdate = _ =>
            {
                studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Other paragraph.", "Newer draft.", StringComparison.Ordinal ) );
                return ChoosePromotionFont();
            };
            Execute( studio, "update-style-from-selection" );
            Check( ReferenceEquals( revision, studio.Session.Project.After ), "A stale dialog replaced the book" );
            Check( buffer.Modified && buffer.Draft.Contains( "Newer draft.", StringComparison.Ordinal ) && studio.GlobalStatus.Text == UiText.DirectParagraphTargetChanged, "The stale approval lost the newer draft or its explanation" );
            studio.CloseTestSession();
        } );

        Test( "Named style update approval starts with no properties checked and Cancel cannot mutate the book",
            () =>
        {
            var studio = PromotionWorkspace();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var preview = studio.Session.PreviewStyleUpdate( new( buffer.Side, buffer.Path, 0, buffer.Revision ), BookStyles.BodyId );
            var dialog = Track( new StyleUpdateDialog( preview ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Title == UiText.Format( UiText.UpdateStyleToMatchSelection, preview.Name ) && dialog.Candidate is null, "The named style approval hid its target or preselected every property" );
            Find<CheckBox>( dialog, "ParagraphUse_font_family" ).IsChecked = true;
            Check( dialog.Candidate is { Count: 1 } chosen && chosen.ContainsKey( CssProperties.FontFamily ), "The approval did not isolate the checked delta" );
            dialog.Close();
            var original = studio.Session.Project.After;
            studio.DialogAnswers.StyleUpdate = _ => Task.FromResult<ImmutableDictionary<string, string>?>( null );
            Execute( studio, "update-style-from-selection" );
            Check( ReferenceEquals( original, studio.Session.Project.After ), "Cancel committed a style update" );
            studio.CloseTestSession();
        } );
    }
}
