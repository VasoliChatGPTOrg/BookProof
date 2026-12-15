using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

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
        Test( "Create style from selection seeds a new definition from checked local properties, previews its selector and leaves the paragraphs unchanged",
            () =>
        {
            var studio = PromotionWorkspace();
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            var undoDepth = studio.Session.HistoryCount;
            var paragraph = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
            StyleSeed? offered = null;
            studio.DialogAnswers.StyleFromSelection = seed =>
            {
                offered = seed;
                return Task.FromResult<StyleFromSelectionChoice?>( null );
            };
            Execute( studio, "style-from-selection" );
            Check( offered is { Template.Id: BookStyles.BodyId } && offered.Selector.StartsWith( "p.bp-user-", StringComparison.Ordinal )
                && offered.Properties.Select( property => property.Property ).Order().SequenceEqual( new[] { CssProperties.Color, CssProperties.FontFamily }.Order() )
                && offered.Properties.All( property => !property.Mixed ),
                "The proposal did not offer the paragraph's local properties under a new selector: " + string.Join( ", ", offered?.Properties.Select( property => property.Property ) ?? [] ) );
            Check( Preserved( book, baseline ) && studio.Session.HistoryCount == undoDepth, "Cancelling the new style changed the book" );

            var body = BookStyles.DisplayName( BookStyles.Catalog( book ).Single( style => style.Id == BookStyles.BodyId ) );
            studio.DialogAnswers.StyleFromSelection = _ => Task.FromResult<StyleFromSelectionChoice?>( new( body, new Dictionary<string, string>
            {
                [ CssProperties.Color ] = "#123456"
            }.ToImmutableDictionary() ) );
            Execute( studio, "style-from-selection" );
            Check( Preserved( studio.Session.Project.After!, baseline ) && studio.GlobalStatus.Text!.Contains( ErrorText.Format( ErrorText.StyleNameAlreadyUsed, body ) ),
                "A new style could take an existing style's name: " + studio.GlobalStatus.Text );

            studio.DialogAnswers.StyleFromSelection = _ => Task.FromResult<StyleFromSelectionChoice?>( new( "Accent", new Dictionary<string, string>
            {
                [ CssProperties.Color ] = "#123456"
            }.ToImmutableDictionary() ) );
            Execute( studio, "style-from-selection" );
            var created = BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Name == "Accent" );
            Check( created.Selector.StartsWith( "p.bp-user-", StringComparison.Ordinal ) && created.Properties[ CssProperties.Color ] == "#123456"
                && created.Properties.GetValueOrDefault( CssProperties.FontFamily ) == offered!.Template.Properties.GetValueOrDefault( CssProperties.FontFamily )
                && studio.Session.HistoryCount == undoDepth + 1 && studio.GlobalStatus.Text == UiText.Format( FormattingText.StyleCreatedFromSelection, "Accent", created.Selector ),
                "The new style did not hold exactly the checked property in one step: " + studio.GlobalStatus.Text );
            using ( var model = new DesignDocument( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ), studio.Session.Project.After!, "book.xhtml" ) )
            {
                using ( var original = new DesignDocument( paragraph, book, "book.xhtml" ) )
                {
                    Check( model.Blocks[ 0 ].OuterHtml == original.Blocks[ 0 ].OuterHtml, "Creating the style changed the selected paragraph" );
                }
            }
            Execute( studio, "undo" );
            Check( BookStyles.Catalog( studio.Session.Project.After! ).All( style => style.Name != "Accent" ), "Undo did not remove the new style" );
        } );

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
                Check( preview is { StyleId: BookStyles.BodyId, Consumers: 2 }, "The approval targeted the wrong named style or scope" );
                return ChoosePromotionFont();
            };
            var gallery = Find<ContentControl>( studio, "StudioStyleGallery" );
            var card = gallery.GetVisualDescendants().OfType<Button>().First( button => button.ContextMenu is not null );
            var item = card.ContextMenu!.Items.OfType<MenuItem>().Single( item => Equals( item.Tag, "update-style:body" ) );
            Check( Equals( item.Tag, "update-style:body" ), "The gallery did not retain the tile's style identity" );
            item.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( inspected && studio.Commands[ "update-style-from-selection" ].Count > 0, "The context command or Styles ribbon placement was missing" );
            Check( studio.SearchCommandsFor( FormattingText.UpdateStyleFromSelection ).Any( match => match.Id == "update-style-from-selection" ), "Command search omitted style promotion" );
            var after = studio.Session.Project.After!;
            using ( var model = new DesignDocument( after.GetDocumentSource( "book.xhtml" ), after, "book.xhtml" ) )
            {
                Check( DesignDocument.ComputedValue( model.Blocks[ 1 ], CssProperties.FontFamily ) == CssFontFamilies.Monospace, "The other style consumer did not refresh" );
            }

            var named = BookStyles.Catalog( after ).Single( style => style.Id == BookStyles.BodyId );
            Check( named.Properties[ CssProperties.FontFamily ] == CssFontFamilies.Monospace && !named.Properties.ContainsKey( CssProperties.Color ), "The dialog promoted an unchecked local color" );
            UndoRestoresBook( studio, before, "GUI Undo did not restore the local override markup" );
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
            Check( buffer.Modified && buffer.Draft.Contains( "Newer draft.", StringComparison.Ordinal ) && studio.GlobalStatus.Text == FormattingText.DirectParagraphTargetChanged, "The stale approval lost the newer draft or its explanation" );
        } );

        // Issue #219 (c13e97b4, "Display which supported properties are about to be promoted ... Do not indiscriminately
        // copy every computed CSS property"): the approval starts with nothing checked, and Cancel changes nothing.
        // Issue #677: Formatting owns the dialog's content; the check shows it in the application's dialog window.
        Test( "Named style update approval starts with no properties checked and Cancel cannot mutate the book",
            () =>
        {
            var studio = PromotionWorkspace();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var preview = studio.Session.PreviewStyleUpdate( new( buffer.Side, buffer.Path, 0, buffer.Revision ), BookStyles.BodyId );
            var view = new StyleUpdateDialog( preview );
            var dialog = Track( new DialogViewWindow( view ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Title == UiText.Format( FormattingText.UpdateStyleToMatchSelection, preview.Name ) && view.Candidate is null, "The named style approval hid its target or preselected every property" );
            Find<CheckBox>( dialog, "ParagraphUse_font_family" ).IsChecked = true;
            Check( view.Candidate is { Count: 1 } chosen && chosen.ContainsKey( CssProperties.FontFamily ), "The approval did not isolate the checked delta" );
            dialog.Close();
            var original = studio.Session.Project.After;
            studio.DialogAnswers.StyleUpdate = _ => Task.FromResult<ImmutableDictionary<string, string>?>( null );
            Execute( studio, "update-style-from-selection" );
            Check( ReferenceEquals( original, studio.Session.Project.After ), "Cancel committed a style update" );
        } );
    }
}
