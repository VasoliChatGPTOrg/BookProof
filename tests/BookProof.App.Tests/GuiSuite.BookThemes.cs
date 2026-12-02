using Avalonia.Automation;
using Avalonia.LogicalTree;
using System.Xml.Linq;

internal sealed partial class GuiSuite
{
    private void BookThemeGuiChecks()
    {
        Test( "Replacing the style gallery retires its commands while its typed selector keeps applying named styles",
            () =>
        {
            var studio = DirectWorkspace();
            var wanted = BookStyles.Copy( BookStyles.Defaults.First( style => style.Id != BookStyles.BodyId ) );
            Pump( studio.Session.ModifyStyleAsync( wanted ) );
            Pump( studio.RefreshLiveAsync() );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 0 );
            SelectRibbonPage( studio, StudioRibbonTab.Styles );
            studio.UpdateLayout();
            var previous = StyleGalleryCard( studio, wanted.Id );
            var command = "select-style:" + wanted.Id;
            var registrations = studio.Commands[ command ].Count;
            Pump( studio.RefreshLiveAsync() );
            studio.SelectParagraph( buffer, 0 );
            studio.UpdateLayout();
            var current = StyleGalleryCard( studio, wanted.Id );
            Check( !ReferenceEquals( previous, current ) && current.IsEnabled && studio.Commands[ command ].Count == registrations,
                "Gallery replacement retained old command controls or disabled the current selector" );
            ClickStyleGalleryCard( studio, wanted.Id );
            var book = studio.Session.Project.After!;
            var applied = BookStyles.Catalog( book ).Single( style => style.Id == wanted.Id );
            var element = XDocument.Parse( book.GetDocumentSource( buffer.Path ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "a" );
            Check( ( ( string? ) element.Attribute( "class" ) )?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Contains( applied.ClassName ) == true,
                "The replacement selector did not dispatch the real named-style command" );
            studio.CloseTestSession();
        } );

        Test( "Home uses compact clipboard and themed font choices while Styles owns previews management and separate book themes",
            () =>
        {
            var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Ribbon</title><style>.prose { font-family: serif; }</style></head><body><p class='prose'>Alpha</p></body></html>" );
            ResizeStudio( studio, studio.MinWidth );
            var homeTab = SelectRibbonPage( studio, StudioRibbonTab.Home );
            var clipboard = OpenRibbonGroup( homeTab, UiText.Clipboard );
            var homeControls = clipboard.GetLogicalDescendants().OfType<Control>().ToArray();
            Check( homeControls.All( control => control.Name != "StudioStyleGallery"
                && !Equals( control.Tag, "find" ) && !Equals( control.Tag, "focus-find" ) ), "Home retained the full gallery or duplicate document Find action" );
            var paste = homeControls.OfType<SplitButton>().Single( button => Equals( button.Tag, "paste" ) );
            Check( paste.Flyout is MenuFlyout { Items.Count: 3 }, "Paste lost its independently accessible options" );
            foreach ( var id in new[] { "cut", "copy" } )
            {
                var action = homeControls.OfType<Button>().Single( button => Equals( button.Tag, id ) );
                Check( action.Classes.Contains( "studio-icon-command" ) && !string.IsNullOrWhiteSpace( AutomationProperties.GetName( action ) )
                    && action.Bounds.Height >= StudioLayout.Number( "Target.Minimum", studio ), "A compact clipboard action lost its name or hit target" );
            }
            ResizeStudio( studio, 1440 );
            OpenRibbonGroup( homeTab, UiText.Font );
            var family = Find<ComboBox>( studio, "StudioFontFamily" );
            var size = Find<ComboBox>( studio, "StudioFontSize" );
            Check( family.Width == StudioLayout.Number( "FontFamilyChoice.Width", studio ) && family.Bounds.Width is >= 190 and <= 220
                && size.Bounds.Width < family.Bounds.Width / 2, "The family or size choice ignored its themed geometry" );
            var styles = SelectRibbonPage( studio, StudioRibbonTab.Styles );
            var galleryGroup = OpenRibbonGroup( styles, UiText.RibbonStyleGallery );
            var gallery = Find<ContentControl>( studio, "StudioStyleGallery" );
            Check( galleryGroup.GetLogicalDescendants().Contains( gallery ) && studio.Commands[ "select-style:class:prose" ].OfType<Button>().Any(),
                "Styles did not own the imported style preview" );
            var definitions = OpenRibbonGroup( styles, UiText.RibbonDefinitions );
            foreach ( var id in new[]
            {
                "new-style", "modify-style", "duplicate-style", "rename-style", "find-style-instances", "delete-style"
            } )
            {
                Check( studio.Commands[ id ].Any( control => definitions.GetLogicalDescendants().Contains( control ) ),
                    "A style management command is absent from its ribbon: " + id );
            }
            var library = OpenRibbonGroup( styles, UiText.RibbonLibrary );
            Check( new[] { "import-styles", "export-styles" }.All( id => studio.Commands[ id ].Any( control => library.GetLogicalDescendants().Contains( control ) ) ),
                "The style library lost import or export" );
            // Promoting a selection is an action of the shared gallery's footer, not a second control beside the active style.
            var activeStyle = OpenRibbonGroup( SelectRibbonPage( studio, StudioRibbonTab.Home ), UiText.RibbonActiveStyle );
            var expand = activeStyle.GetVisualDescendants().OfType<Button>().Single( button => button.Tag is Flyout );
            var expanded = ( Flyout ) expand.Tag!;
            expand.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            var footer = ( ( Control ) expanded.Content! ).GetLogicalDescendants().OfType<Button>()
                .Where( action => action.Classes.Contains( "studio-gallery-list-action" ) )
                .Select( action => ( string ) action.Tag! )
                .ToArray();
            Check( footer.SequenceEqual( [ "new-style", "style-from-selection", "update-style-from-selection", "modify-style", "clear-formatting" ] ), "The gallery footer does not offer the style actions: " + string.Join( ", ", footer ) );
            expanded.Hide();
            Check( activeStyle.GetLogicalDescendants().OfType<Button>().All( button => button.Flyout is not MenuFlyout ), "Active style still has a separate style actions menu" );
            SelectRibbonPage( studio, StudioRibbonTab.Home );
            Check( family.Focus(), "The Home font choice could not receive focus" );
            KeyStroke( studio, Key.F, RawInputModifiers.Control, PhysicalKey.F, "f" );
            Pump( studio.CommandTask );
            Check( Find<TextBox>( studio, "StudioFind" ).IsKeyboardFocusWithin && studio.ActiveCommandPalette is null,
                "Document Find was removed or replaced by command search" );
            studio.CloseTestSession();
        } );

        Test( "Style duplicate and delete context actions retain style identity separate shared rules and refuse used styles",
            () =>
        {
            var studio = DirectWorkspace();
            var book = studio.Session.Project.After!;
            var body = BookStyles.Catalog( book ).Single( style => style.Id == BookStyles.BodyId ).Css;
            var source = book.GetDocumentSource( "book.xhtml" );
            NamedStyle? offered = null;
            studio.DialogAnswers.Style = style =>
            {
                offered = style;
                style.Properties[ CssProperties.FontSize ] = "18pt";
                return Task.FromResult<NamedStyle?>( style );
            };
            Execute( studio, "duplicate-style:body" );
            Check( offered is not null && offered.Id != BookStyles.BodyId && offered.ClassName != "bp-body",
                "Duplicate reused the shared style identity" );
            var id = offered!.Id;
            Check( BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Id == BookStyles.BodyId ).Css == body
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source,
                "Duplicating changed existing consumers" );
            Check( studio.SearchCommandsFor( offered.Name ).Any( match => match.Id == "delete-style:" + id ),
                "Command search omitted the named style context actions" );
            Execute( studio, "delete-style:" + id, "undo" );
            Check( BookStyles.Catalog( studio.Session.Project.After! ).Any( style => style.Id == id ), "Undo did not restore the deleted style" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 0 );
            Execute( studio, "select-style:" + id );
            var applied = studio.Session.Project.After;
            Execute( studio, "delete-style:" + id );
            Check( ReferenceEquals( applied, studio.Session.Project.After )
                && studio.GlobalStatus.Text!.Contains( BookProof.Core.Localization.ErrorText.StyleIsStillUsed, StringComparison.Ordinal ),
                "Delete removed a style still used by a paragraph" );
            studio.CloseTestSession();
        } );

        Test( "Book theme command manages saved sets and applied CSS without changing app appearance Code selections or reading preferences",
            () =>
        {
            var studio = DirectWorkspace();
            Execute( studio, "theme-dark" );
            var view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            view.Zoom = 1.25;
            view.SourceZoom = 1.15;
            var code = FocusRevisionCode( studio );
            code.CaretOffset = code.Text.IndexOf( "word", StringComparison.Ordinal ) + 2;
            Dispatcher.UIThread.RunJobs();
            var caret = code.CaretOffset;
            var appearance = studio.ActualThemeVariant;
            var readingPreferences = ( studio.State.Flow, studio.State.DarkPaper, view.Zoom, view.SourceZoom );
            BookTheme? saved = null;
            studio.DialogAnswers.BookThemes = request =>
            {
                saved = request.Current with
                {
                    Name = "Ćirilična tema"
                };
                return Task.FromResult<BookThemeChange?>( new( BookThemeOperation.Save, saved ) );
            };
            Execute( studio, "book-themes" );
            Check( saved is not null && BookThemes.Catalog( studio.Session.Project.After! ).Any( theme => theme.Id == saved.Id ),
                "Save current styles did not register a reusable theme" );
            studio.DialogAnswers.BookThemes = request => Task.FromResult<BookThemeChange?>( new( BookThemeOperation.Apply,
                request.Themes.Single( theme => theme.Id == "modern" ) ) );
            Execute( studio, "book-themes" );
            Check( BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Id == BookStyles.BodyId ).Properties[ CssProperties.FontFamily ] == "Arial, sans-serif"
                && studio.GlobalStatus.Text == UiText.BookThemeApplied,
                "The approved book theme did not update the named CSS" );
            var currentView = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            Check( Equals( appearance, studio.ActualThemeVariant )
                && ( studio.State.Flow, studio.State.DarkPaper, currentView.Zoom, currentView.SourceZoom ) == readingPreferences
                && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == caret,
                "Applying an EPUB theme reset app appearance reading preferences or the Code caret" );
            studio.DialogAnswers.BookThemes = request => Task.FromResult<BookThemeChange?>( new( BookThemeOperation.Delete,
                request.Themes.Single( theme => theme.Id == saved!.Id ) ) );
            Execute( studio, "book-themes", "undo" );
            Check( BookThemes.Catalog( studio.Session.Project.After! ).Any( theme => theme.Id == saved!.Id ),
                "Theme library deletion did not participate in Undo" );
            studio.CloseTestSession();
        } );

        Test( "Book theme dialog uses named themed controls and canceled or stale approvals preserve the current book and drafts",
            () =>
        {
            var studio = DirectWorkspace();
            var committed = studio.Session.Project.After!;
            var request = new BookThemeRequest( BookThemes.Catalog( committed ), BookThemes.Capture( committed, "Theme copy" ) );
            var dialog = Track( new BookThemesDialog( request ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Width == StudioLayout.Number( "BookThemesDialog.Width", dialog )
                && !Find<Button>( dialog, "BookThemeDelete" ).IsEnabled, "Theme dialog geometry or built-in deletion policy is missing" );
            Find<TextBox>( dialog, "BookThemeName" ).Text = "";
            Check( !Find<Button>( dialog, "BookThemeSave" ).IsEnabled, "An empty theme name could be saved" );
            Find<TextBox>( dialog, "BookThemeName" ).Text = "Tema Ћ";
            Check( Find<Button>( dialog, "BookThemeSave" ).IsEnabled && ShowsFontDeclaration( dialog, "BookThemePreview" ),
                "The theme preview or synchronous name validation is missing" );
            dialog.Close();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            foreach ( var cancel in new[] { true, false } )
            {
                studio.DialogAnswers.BookThemes = input =>
                {
                    if ( cancel )
                        return Task.FromResult<BookThemeChange?>( null );
                    studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer source -->" );
                    return Task.FromResult<BookThemeChange?>( new( BookThemeOperation.Apply, input.Themes[ 0 ] ) );
                };
                Execute( studio, "book-themes" );
                Check( ReferenceEquals( committed, studio.Session.Project.After ) && !studio.Session.CanUndo,
                    "A canceled or stale theme approval changed committed state" );
                Check( cancel || buffer.Modified && studio.GlobalStatus.Text == UiText.BookStyleTargetChanged,
                    "The stale theme approval lost the newer draft or its explanation" );
            }
            studio.CloseTestSession();
        } );
    }
}
