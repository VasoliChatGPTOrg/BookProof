using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Themes;
using Xunit;

[ assembly: AvaloniaTestIsolation( AvaloniaTestIsolationLevel.PerTest ) ]

namespace Vipl.BookProof.Formatting.Tests;

// Issue #677 (a module owns its whole domain) and #649: Formatting owns the content of its style, paragraph-property
// and design dialogs as dialog views, and the layout resources that state their geometry. Their contracts are checked
// here with the module's own styles and without the application. The application's GUI suite keeps the checks that
// need its window: the shared theme, commands and approvals.
public sealed partial class FormattingSuite
{
    // #677. A computed value outside the list must be shown by each placement without editing the document.
    [ AvaloniaFact( DisplayName = "Inspector and ribbon preserve an authored size and clear their shared selection" ) ]
    public void AuthoredSize()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        var changes = 0;
        CharacterChoices choices = new( new NameScope(), new( exception => throw exception ), _ =>
        {
            changes ++;
            return Task.CompletedTask;
        } );
        var ribbon = choices.FontSizeChoice( "RibbonSize" );
        var inspector = choices.FontSizeChoice( "InspectorSize" );
        choices.Show( new Dictionary<string, string>
        {
            [ CssProperties.FontSize ] = "15px",
            [ CssProperties.FontVariant ] = "small-caps"
        }, null, null, "15px" );
        Assert.True( choices.SmallCapsShown && choices.StepSize( true ) == "16px" );
        Assert.True( ribbon.SelectedItem is "15px" && inspector.SelectedItem is "15px" && changes == 0 );
        choices.Clear();
        Assert.True( !choices.SmallCapsShown && ribbon.SelectedItem is null && inspector.SelectedItem is null && changes == 0 );
    }

    // #677 and #581. Home and Styles use the same card with a bounded specimen and the localized style name.
    [ AvaloniaFact( DisplayName = "Gallery cards keep heading and body specimens readable at extreme font sizes" ) ]
    public void GalleryCards()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        var heading = BookStyles.Copy( BookStyles.Defaults.First( style => style.Tag == "h1" ) );
        var body = BookStyles.Copy( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ) );
        heading.Properties[ CssProperties.FontSize ] = "100px";
        body.Properties[ CssProperties.FontSize ] = "1px";
        var card = FormattingGallery.StyleCardContent( heading );
        Assert.True( card.Children is [ TextBlock { Text: "AaBb", FontSize: 21 }, TextBlock name ] && name.Text == BookStyles.DisplayName( heading ) );
        Assert.True( FormattingGallery.StyleSpecimenText( body ) is { Text: "AaBbCc", FontSize: 12 } );
    }

    // Issue #246 (f2f1ccfe, "Rename named styles without changing their selectors"): the prompt confirms only a
    // nonblank name that differs from the current one and closes with that name trimmed.
    [ AvaloniaFact( DisplayName = "The rename prompt confirms only a new nonblank name and closes with it trimmed" ) ]
    public void ConfirmRename()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        var style = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
        RenameStyleDialog view = new( style );
        var closed = Results( view );
        var name = Named<TextBox>( view, "RenameStyleName" );
        var confirm = Named<Button>( view, "RenameStyleConfirm" );
        Assert.True( view.Title == ControlsText.Format( FormattingText.RenameNamedStyleAction, "Spare" )
            && name.Text == "Spare"
            && !confirm.IsEnabled, "The prompt did not start from the current name or offered an unchanged rename" );
        name.Text = "  Other ";
        Dispatcher.UIThread.RunJobs();
        Assert.True( confirm.IsEnabled, "A new name could not be confirmed" );
        name.Text = "   ";
        Dispatcher.UIThread.RunJobs();
        Assert.False( confirm.IsEnabled, "A blank name could be confirmed" );
        name.Text = "  Other ";
        Dispatcher.UIThread.RunJobs();
        Click( confirm );
        Assert.True( closed is [ "Other" ], "The prompt did not close with the trimmed name" );
    }

    // Issue #256 (d3df3b68, "Save and apply a named custom book palette with validation"): a name that only differs in case or
    // in a compatible spelling is taken. #704 gave the editor the rule of the storage, which refused such a name only on saving.
    // A text box reports its text in a later job, so the check runs the queued jobs before it reads the button.
    [ AvaloniaFact( DisplayName = "The palette editor refuses a compatible spelling of a saved name before the save" ) ]
    public void PaletteNameConflict()
    {
        BookPaletteDialog view = new( BookColorPresets.All[ 0 ].Colors, [ "House" ] );
        var closed = Results( view );
        var name = Named<TextBox>( view, "BookPaletteName" );
        var apply = Named<Button>( view, "BookPaletteSave" );
        name.Text = " Ｈouse ";
        Dispatcher.UIThread.RunJobs();
        Assert.False( apply.IsEnabled );

        name.Text = "  Other ";
        var paper = Named<TextBox>( view, "BookColor0" );
        paper.Text = "#fff";
        Dispatcher.UIThread.RunJobs();
        Assert.False( apply.IsEnabled );
        paper.Text = "#ffffff";
        Dispatcher.UIThread.RunJobs();
        Assert.True( apply.IsEnabled );
        Click( apply );
        Assert.True( closed is [ BookDesignPalette { Name: "Other" } ] );
    }

    // Issue #218 (74f19d1a, "Direct editing ... must not mutate a shared named style"): only the checked properties
    // become the candidate of local overrides, an unsupported CSS value is refused with its reason, and the dialog
    // speaks the interface language (#649: from the module's own catalog). The check moved here from the application's
    // GUI suite ("Native paragraph fields apply only checked properties validate CSS and use localized themed
    // geometry", GuiSuite.DirectFormatting.cs) with the dialog (#677): it never needed the window. Its explicit-size
    // half is the geometry check below.
    [ AvaloniaFact( DisplayName = "Paragraph properties offer only checked valid values as local overrides in the interface language" ) ]
    public void ParagraphOverrides()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        Speak( "sr-Latn" );
        ParagraphFormattingDialog view = new( new( 2, [ new( CssProperties.LineHeight, "Line spacing", "1.5", false ), new( CssProperties.MarginTop, FormattingText.SpaceBefore, "4px", false ) ] ) );
        var closed = Results( view );
        var apply = Named<Button>( view, "ParagraphFormattingApply" );
        Assert.True( view.Title == Serbian( nameof( FormattingText.DirectParagraphFormatting ) )
            && view.CanResize, "The dialog lost its language or its resizable shell" );
        Assert.True( !apply.IsEnabled && view.Candidate is null, "The dialog applied every displayed value by default" );
        Named<CheckBox>( view, "ParagraphUse_line_height" ).IsChecked = true;
        Assert.True( view.Candidate is { Count: 1 } candidate
            && candidate[ CssProperties.LineHeight ] == "1.5"
            && apply.IsEnabled, "Unchecked properties entered the candidate" );
        Named<TextBox>( view, "ParagraphValue_line_height" ).Text = "invalid";
        Assert.True( !apply.IsEnabled
            && view.Candidate is null
            && !string.IsNullOrEmpty( Named<TextBlock>( view, "ParagraphFormattingError" ).Text ), "The dialog accepted an unsupported CSS value" );
        Named<TextBox>( view, "ParagraphValue_line_height" ).Text = "2";
        Assert.True( apply.IsEnabled && view.Candidate?.Count == 1, "The valid field did not recover after an error" );
        Click( apply );
        Assert.True( closed is [ ImmutableDictionary<string, string> { Count: 1 } approved ]
            && approved[ CssProperties.LineHeight ] == "2", "Apply did not close with the checked property" );
        Speak( "en" );
        Assert.True( new ParagraphFormattingDialog( new( 1, [ new( CssProperties.LineHeight, "Line spacing", "1.5", false ) ] ) ).Title == English( nameof( FormattingText.DirectParagraphFormatting ) ), "The dialog did not follow the interface language back to English" );
    }

    // #752. A mixed selection has no single value to apply, but its checked local property can still be reset.
    [ AvaloniaFact( DisplayName = "Inherit removes only checked local properties from a mixed selection" ) ]
    public void InheritMixedParagraphProperty()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        ParagraphFormattingDialog dialog = new( new( 2,
            [
                new( CssProperties.TextAlign, ControlsText.Alignment, null, true, Local: true ),
                new( CssProperties.MarginTop, FormattingText.SpaceBefore, "12px", false, Local: true ),
                new( CssProperties.LineHeight, ControlsText.LineSpacing, "1.5", false )
        ] ) );
        var results = Results( dialog );
        var inherit = Named<Button>( dialog, "ParagraphFormattingInherit" );
        Named<CheckBox>( dialog, "ParagraphUse_line_height" ).IsChecked = true;
        Assert.False( inherit.IsEnabled );
        Named<CheckBox>( dialog, "ParagraphUse_text_align" ).IsChecked = true;
        Assert.True( inherit.IsEnabled );
        Click( inherit );
        var response = Assert.IsType<ImmutableDictionary<string, string>>( Assert.Single( results ) );
        Assert.Equal( CssProperties.TextAlign, Assert.Single( response ).Key );
        Assert.Empty( response[ CssProperties.TextAlign ] );
    }

    [ AvaloniaFact( DisplayName = "A named style update starts with no property checked and its candidate is the checked delta" ) ]
    public async Task UpdateSelection()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        // Issue #219 (c13e97b4, "Display which supported properties are about to be promoted ... Do not indiscriminately
        // copy every computed CSS property"): the approval names its style, starts with nothing checked and its
        // candidate holds exactly the checked properties. The check moved here from the application's GUI suite ("Named
        // style update approval starts with no properties checked and Cancel cannot mutate the book",
        // GuiSuite.StylePromotion.cs) with the dialog (#677); its Cancel half is the cancelled-question check of
        // FormattingSuite.ParagraphWorkflows.cs.
        var session = await DirectFixture();
        await session.ApplyParagraphPropertiesAsync( PromotionParagraph( session ), [ 0 ], PromotedFont, ct: TestContext.Current.CancellationToken );
        var preview = PromotionPreview( session );
        StyleUpdateDialog view = new( preview );
        Assert.True( view.Title == ControlsText.Format( FormattingText.UpdateStyleToMatchSelection, preview.Name )
            && view.Candidate is null, "The approval hid its target or preselected a property" );
        Named<CheckBox>( view, "ParagraphUse_font_family" ).IsChecked = true;
        Assert.True( view.Candidate is { Count: 1 } chosen
            && chosen.ContainsKey( CssProperties.FontFamily ), "The approval did not isolate the checked delta" );
    }

    // Issue #251 (5dacd0ec, "Remove approved unused styles in one undoable step"): styles are offered for removal,
    // but when some resources' references are uncertain the dialog names them and preserves every style unless
    // the user checks it; the result says whether the uncertainty was accepted.
    [ AvaloniaFact( DisplayName = "Unused styles are preselected only when every reference is certain, and uncertain resources are named" ) ]
    public void UnusedStyles()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
        UnusedStylesDialog certain = new( new( [ spare ], [] ) );
        var approved = Results( certain );
        Assert.True( Named<CheckBox>( certain, "UnusedStyle-" + spare.Id ).IsChecked == true
            && certain.FindControl<TextBlock>( "UnusedStylesUncertain" ) is null, "A certainly unused style was not offered for removal" );
        Click( Named<Button>( certain, "UnusedStylesRemove" ) );
        Assert.True( approved is [ UnusedStyleRemoval { AcceptUncertain: false, Ids: [ var removed ] } ]
            && removed == spare.Id, "The approval did not name the checked style" );
        UnusedStylesDialog uncertain = new( new( [ spare ], [ "book.xhtml" ] ) );
        var accepted = Results( uncertain );
        var remove = Named<Button>( uncertain, "UnusedStylesRemove" );
        Assert.True( Named<CheckBox>( uncertain, "UnusedStyle-" + spare.Id ).IsChecked != true
            && !remove.IsEnabled
            && Named<TextBlock>( uncertain, "UnusedStylesUncertain" ).Text!.Contains( "book.xhtml", StringComparison.Ordinal ),
            "The dialog did not preserve styles with uncertain references by default" );
        Named<CheckBox>( uncertain, "UnusedStyle-" + spare.Id ).IsChecked = true;
        Click( remove );
        Assert.True( accepted is [ UnusedStyleRemoval { AcceptUncertain: true, Ids.Length: 1 } ], "An explicit choice did not record the accepted uncertainty" );
    }

    // Issue #249 (88eed3be3, "Merge look-alike styles into a surviving style") and #63: the command ended with an error report in a
    // book whose styles all differ. The dialog lets the user check any other style, so it opens without a proposal.
    [ AvaloniaFact( DisplayName = "The merge dialog of a book without look-alike styles proposes none and merges what the user checks" ) ]
    public async Task MergeWithoutProposal()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        var library = await LibraryAsync();
        StyleMergeDialog view = new( new( library.Catalog, library.Lead.Id ), [], library.Session.PreviewStyleMerge );
        var closed = Results( view );
        var merge = Named<Button>( view, "StyleMergeMerge" );
        var others = view.GetLogicalDescendants().OfType<CheckBox>().ToArray();
        Assert.True( others.Length == library.Catalog.Count - 1
            && others.All( other => other.IsChecked == false )
            && !merge.IsEnabled, "A style that looks like no other was proposed for the merge" );
        others.Single( other => Equals( other.Tag, library.Lead.Id ) ).IsChecked = true;
        Click( merge );
        Assert.True( closed is [ StyleMergeChoice choice ]
            && choice.SurvivorId == library.Catalog[ 0 ].Id
            && choice.MergedIds.SequenceEqual( [ library.Lead.Id ] ), "The dialog did not close with the checked style" );
    }

    // Issues #252 (c7d01f66, "Count and locate every use of each style") and #248 (c3c748a3, "Find and open the
    // instances of the selected style"): the dialog lists each style with its count, starts at the requested style,
    // and Go to closes with the chosen use; a style without uses offers nothing to open.
    [ AvaloniaFact( DisplayName = "Style usage starts at the requested style, lists its uses and closes with the chosen one" ) ]
    public void UsageNavigation()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        var body = BookStyles.Defaults[ 0 ];
        var spare = BookStyles.CreateUserStyle( body, "Spare" );
        StyleUse first = new( "one.xhtml", 0, "p", "First.", 10 );
        StyleUse second = new( "two.xhtml", 3, "p", "Second.", null );
        StyleUsageDialog view = new( "Usage", [ new( spare, [] ), new( body, [ first, second ] ) ], body.Id );
        var closed = Results( view );
        var styles = Named<ListBox>( view, "StyleUsageStyles" );
        var uses = Named<ListBox>( view, "StyleUsageUses" );
        var go = Named<Button>( view, "StyleUsageGoTo" );
        Assert.True( styles is { ItemCount: 2, SelectedIndex: 1 }
            && uses is { ItemCount: 2, SelectedIndex: 0 }
            && go.IsEnabled, "The dialog did not start at the requested style with its uses" );
        Assert.True( styles.SelectedItem?.ToString() == ControlsText.Format( FormattingText.StyleUsageRow, BookStyles.DisplayName( body ), 2 ), "A style row lost its use count" );
        uses.SelectedIndex = 1;
        Click( go );
        Assert.True( closed is [ StyleUse chosen ] && chosen == second, "Go to did not close with the chosen use" );
        styles.SelectedIndex = 0;
        Assert.True( uses.ItemCount == 0 && !go.IsEnabled, "A style without uses offered a place to open" );
    }

    // Commit 7230f37a ("Centralize markup policies, error resources and theme geometry"; no issue is recorded):
    // dialog geometry comes from named layout resources and yields to an explicit size. Issues #677 and #649: the
    // module states the geometry of its own dialogs, so a window that carries a view's classes takes its size
    // from the styles the module contributes, without the application's layout file.
    [ AvaloniaFact( DisplayName = "A window that hosts a module dialog takes its geometry from the module's own layout resources" ) ]
    public void WindowGeometry()
    {
        Application.Current!.Styles.Add( new FormattingModule().CreateStyles() );
        var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
        ( string Role, DialogView View )[] cases = [ ( "ParagraphFormattingDialog", new ParagraphFormattingDialog( new( 1, [ new( CssProperties.LineHeight, "Line spacing", "1.5", false ) ] ) ) ),
            ( "UnusedStylesDialog", new UnusedStylesDialog( new( [ spare ], [] ) ) ) ];
        foreach ( var ( role, view ) in cases )
        {
            Window host = new()
            {
                Content = view
            };
            host.Classes.AddRange( view.Classes );
            host.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True( host.Width == StudioLayout.Number( role + ".Width" )
                && host.Height == StudioLayout.Number( role + ".Height" ), role + " did not take its size from the module's layout" );
            host.Close();
        }

        ParagraphFormattingDialog sized = new( new( 1, [ new( CssProperties.LineHeight, "Line spacing", "1.5", false ) ] ) );
        Window explicitSize = new()
        {
            Width = 900,
            Content = sized
        };
        explicitSize.Classes.AddRange( sized.Classes );
        explicitSize.Show();
        Dispatcher.UIThread.RunJobs();
        var fields = sized.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( StudioClasses.ParagraphPropertyFields ) );
        Assert.True( explicitSize.Width == 900, "The module's layout replaced an explicit width" );
        Assert.True( fields.Spacing == StudioLayout.Number( "ParagraphFormattingDialog.FieldGap" ), "The property rows ignored the module's field gap" );
        explicitSize.Close();
    }

    private static T Named<T>( DialogView view, string name )
        where T : Control => view.FindControl<T>( name ) ?? throw new CheckFailedException( "Missing control " + name );
    /// <summary>Collects what the view asks its host to close with.</summary>
    private static List<object?> Results( DialogView view )
    {
        List<object?> closed = [];
        view.CloseRequested += closed.Add;
        return closed;
    }

    private static void Click( Button button ) => button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
}
