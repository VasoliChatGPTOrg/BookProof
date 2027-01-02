using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    [ AvaloniaFact( DisplayName = "Replacing the style gallery retires its commands while its typed selector keeps applying named styles" ) ]
    public void ReplacingStyleGalleryRetiresCommands()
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
        Assert.True( !ReferenceEquals( previous, current ) && current.IsEnabled && studio.Commands[ command ].Count == registrations,
            "Gallery replacement retained old command controls or disabled the current selector" );
        ClickStyleGalleryCard( studio, wanted.Id );
        var book = studio.Session.Project.After!;
        var applied = BookStyles.Catalog( book ).Single( style => style.Id == wanted.Id );
        var element = XDocument.Parse( book.GetDocumentSource( buffer.Path ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "a" );
        Assert.True( ( ( string? ) element.Attribute( "class" ) )?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Contains( applied.ClassName ), "The replacement selector did not dispatch the real named-style command" );
    }

    [ AvaloniaFact( DisplayName = "Home keeps the clipboard and Format owns the font choices while Styles owns previews management and separate book themes" ) ]
    public void HomeLeavesPreviewsAndThemesToStyles()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Ribbon</title><style>.prose { font-family: serif; }</style></head><body><p class='prose'>Alpha</p></body></html>" );
        ResizeStudio( studio, studio.MinWidth );
        var homeTab = SelectRibbonPage( studio, StudioRibbonTab.Home );
        var clipboard = OpenRibbonGroup( homeTab, EditWorkspaceText.Clipboard );
        var homeControls = clipboard.GetLogicalDescendants().OfType<Control>().ToArray();
        Assert.True( homeControls.All( control => control.Name != "StudioStyleGallery"
            && !Equals( control.Tag, "find" ) && !Equals( control.Tag, "focus-find" ) ), "Clipboard retained the full gallery or duplicate document Find action" );
        var paste = homeControls.OfType<SplitButton>().Single( button => Equals( button.Tag, "paste" ) );
        // The menu names the action of the button once, by the name of the button (#746), and the plain paste. Until 9691c6ed7 (#709) it
        // listed the paste of the button twice.
        Assert.Equal( ControlsText.PasteWithOptions, AutomationProperties.GetName( paste ) );
        Assert.Equal( [ ControlsText.PasteWithOptions, EditWorkspaceText.RibbonPasteAsPlainText ],
            Assert.IsType<MenuFlyout>( paste.Flyout ).Items.OfType<MenuItem>().Select( item => item.Header ) );
        foreach ( var id in new[] { "cut", "copy" } )
        {
            var action = homeControls.OfType<Button>().Single( button => Equals( button.Tag, id ) );
            Assert.True( action.Classes.Contains( "studio-icon-command" ) && !string.IsNullOrWhiteSpace( AutomationProperties.GetName( action ) )
                && action.Bounds.Height >= StudioLayout.Number( "Target.Minimum", studio ), "A compact clipboard action lost its name or hit target" );
        }
        ResizeStudio( studio, 1440 );
        OpenRibbonGroup( SelectRibbonPage( studio, StudioRibbonTab.Format ), DocumentSurfacesText.Font );
        var family = Find<ComboBox>( studio, "StudioFontFamily" );
        var size = Find<ComboBox>( studio, "StudioFontSize" );
        Assert.True( family.Width == StudioLayout.Number( "FontFamilyChoice.Width", studio ) && family.Bounds.Width is >= 190 and <= 220
            && size.Bounds.Width < family.Bounds.Width / 2, "The family or size choice ignored its themed geometry" );
        var styles = SelectRibbonPage( studio, StudioRibbonTab.Styles );
        var galleryGroup = OpenRibbonGroup( styles, EditWorkspaceText.RibbonStyleGallery );
        var gallery = Find<ContentControl>( studio, "StudioStyleGallery" );
        Assert.True( galleryGroup.GetLogicalDescendants().Contains( gallery ) && studio.Commands[ "select-style:class:prose" ].OfType<Button>().Any(),
            "Styles did not own the imported style preview" );
        var definitions = OpenRibbonGroup( styles, EditWorkspaceText.RibbonDefinitions );
        foreach ( var id in new[]
        {
            "new-style", "modify-style", "duplicate-style", "rename-style", "find-style-instances", "delete-style"
        } )
        {
            Assert.True( studio.Commands[ id ].Any( control => definitions.GetLogicalDescendants().Contains( control ) ),
                "A style management command is absent from its ribbon: " + id );
        }
        var library = OpenRibbonGroup( styles, EditWorkspaceText.RibbonLibrary );
        Assert.True( new[] { "import-styles", "export-styles" }.All( id => studio.Commands[ id ].Any( control => library.GetLogicalDescendants().Contains( control ) ) ),
            "The style library lost import or export" );
        // Promoting a selection is an action of the shared gallery's footer, not a second control beside the active style.
        var ( activeStyle, expanded, panel ) = ExpandHomeStyleGallery( studio );
        var footer = panel.GetLogicalDescendants().OfType<Button>()
            .Where( action => action.Classes.Contains( "studio-gallery-list-action" ) )
            .Select( action => ( string ) action.Tag! )
            .ToArray();
        Assert.True( footer.SequenceEqual( [ "new-style", "style-from-selection", "update-style-from-selection", "modify-style", "clear-formatting" ] ), "The gallery footer does not offer the style actions: " + string.Join( ", ", footer ) );
        expanded.Hide();
        Assert.True( activeStyle.GetLogicalDescendants().OfType<Button>().All( button => button.Flyout is not MenuFlyout ), "Active style still has a separate style actions menu" );
        SelectRibbonPage( studio, StudioRibbonTab.Format );
        Assert.True( family.Focus(), "The Format font choice could not receive focus" );
        KeyStroke( studio, Key.F, CommandKey, PhysicalKey.F, "f" );
        PumpCommand( studio );
        Assert.True( Find<TextBox>( studio, "StudioFind" ).IsKeyboardFocusWithin && studio.ActiveCommandPalette is null,
            "Document Find was removed or replaced by command search" );
    }

    [ AvaloniaFact( DisplayName = "Style duplicate and delete context actions retain style identity separate shared rules and refuse used styles" ) ]
    public void StyleContextActionsKeepIdentityAndRefuseUsedStyles()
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
        Assert.True( offered is not null && offered.Id != BookStyles.BodyId && offered.ClassName != "bp-body",
            "Duplicate reused the shared style identity" );
        var id = offered!.Id;
        Assert.True( BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Id == BookStyles.BodyId ).Css == body
            && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source,
            "Duplicating changed existing consumers" );
        Assert.True( studio.SearchCommandsFor( offered.Name ).Any( match => match.Id == "delete-style:" + id ),
            "Command search omitted the named style context actions" );
        Execute( studio, "delete-style:" + id, "undo" );
        Assert.True( BookStyles.Catalog( studio.Session.Project.After! ).Any( style => style.Id == id ), "Undo did not restore the deleted style" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.SelectParagraph( buffer, 0 );
        Execute( studio, "select-style:" + id );
        var applied = studio.Session.Project.After;
        Execute( studio, "delete-style:" + id );
        Assert.True( ReferenceEquals( applied, studio.Session.Project.After )
            && studio.GlobalStatus.Text!.Contains( FormattingText.StyleIsStillUsed, StringComparison.Ordinal ),
            "Delete removed a style still used by a paragraph" );
    }

    [ AvaloniaFact( DisplayName = "Book theme command manages saved sets and applied CSS without changing app appearance Code selections or reading preferences" ) ]
    public void BookThemeCommandManagesSavedSets()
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
        Assert.True( saved is not null && BookThemes.Catalog( studio.Session.Project.After! ).Any( theme => theme.Id == saved.Id ),
            "Save current styles did not register a reusable theme" );
        // #752. Use the actual theme picker twice. Only explicit approval may write the previewed CSS.
        studio.DialogAnswers.BookThemes = null;
        var before = Snapshot( studio.Session.Project.After! );
        var version = studio.Session.ChangeVersion;
        PreviewModern( ControlsText.Cancel );
        Assert.Equal( version, studio.Session.ChangeVersion );
        Assert.True( Preserved( studio.Session.Project.After!, before ) );
        PreviewModern( FormattingText.ApplyBookTheme );
        Assert.True( BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Id == BookStyles.BodyId ).Properties[ CssProperties.FontFamily ] == "Arial, sans-serif"
            && studio.GlobalStatus.Text == FormattingText.BookThemeApplied,
            "The approved book theme did not update the named CSS" );
        var currentView = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
        Assert.True( Equals( appearance, studio.ActualThemeVariant )
            && ( studio.State.Flow, studio.State.DarkPaper, currentView.Zoom, currentView.SourceZoom ) == readingPreferences
            && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == caret,
            "Applying an EPUB theme reset app appearance reading preferences or the Code caret" );
        studio.DialogAnswers.BookThemes = request => Task.FromResult<BookThemeChange?>( new( BookThemeOperation.Delete,
            request.Themes.Single( theme => theme.Id == saved!.Id ) ) );
        Execute( studio, "book-themes", "undo" );
        Assert.True( BookThemes.Catalog( studio.Session.Project.After! ).Any( theme => theme.Id == saved!.Id ),
            "Theme library deletion did not participate in Undo" );
        return;

        void PreviewModern( string action )
        {
            var ( dialog, operation ) = OpenViewDialog<BookThemesDialog>( studio, "book-themes" );
            var choice = Find<ComboBox>( dialog, "BookThemeChoice" );
            var preview = Find<TextBox>( dialog, "BookThemePreview" );
            var initial = preview.Text;
            choice.SelectedItem = choice.Items.OfType<BookTheme>().Single( theme => theme.Id == "modern" );
            Assert.NotEqual( initial, preview.Text );
            Assert.Contains( "Arial, sans-serif", preview.Text, StringComparison.Ordinal );
            Assert.Equal( version, studio.Session.ChangeVersion );
            Assert.True( Preserved( studio.Session.Project.After!, before ) );
            InvokeTextDialogButton( dialog, action, operation );
        }
    }

    // Issue #217 (df476783, dedicated book style and theme management): the theme dialog names its controls, takes
    // its geometry from the layout resources and a canceled or stale approval keeps the book and its drafts.
    // Issue #677: Formatting owns the dialog's content; the check shows it in the application's dialog window.
    [ AvaloniaFact( DisplayName = "Book theme dialog uses named themed controls and canceled or stale approvals preserve the current book and drafts" ) ]
    public void BookThemeDialogUsesNamedThemedControls()
    {
        var studio = DirectWorkspace();
        var committed = studio.Session.Project.After!;
        var request = new BookThemeRequest( BookThemes.Catalog( committed ), BookThemes.Capture( committed, "Theme copy" ) );
        var dialog = TrackView( new BookThemesDialog( request ) );
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True( dialog.Width == StudioLayout.Number( "BookThemesDialog.Width", dialog )
            && !Find<Button>( dialog, "BookThemeDelete" ).IsEnabled, "Theme dialog geometry or built-in deletion policy is missing" );
        Find<TextBox>( dialog, "BookThemeName" ).Text = "";
        Assert.False( Find<Button>( dialog, "BookThemeSave" ).IsEnabled, "An empty theme name could be saved" );
        Find<TextBox>( dialog, "BookThemeName" ).Text = "Tema Ћ";
        Assert.True( Find<Button>( dialog, "BookThemeSave" ).IsEnabled && ShowsFontDeclaration( dialog, "BookThemePreview" ),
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
            Assert.True( ReferenceEquals( committed, studio.Session.Project.After ) && !studio.Session.CanUndo,
                "A canceled or stale theme approval changed committed state" );
            Assert.True( cancel || buffer.Modified && studio.GlobalStatus.Text == FormattingText.BookStyleTargetChanged,
                "The stale theme approval lost the newer draft or its explanation" );
        }
    }
}
