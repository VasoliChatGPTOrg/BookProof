using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vipl.BookProof.UI.Dialogs;

namespace Vipl.BookProof.Formatting.Tests;

// Issue #677 (a module owns its whole domain) and #649: Formatting owns the content of its style, paragraph-property
// and design dialogs as dialog views, so their contracts are checked here, without a window, the application or its
// themes. The application's GUI suite keeps the checks that need the window: themed geometry, commands and approvals.
internal sealed partial class FormattingSuite
{
    /// <summary>The layout metrics the views read; the application's layout resources state them until the module owns its own.</summary>
    private static readonly ( string Key, string Columns )[] DialogColumns =
    [
        ( "Studio.Layout.ParagraphFormattingDialog.Columns", "180,*" )
    ];

    private async Task DialogChecks()
    {
        // The assembly's shared session lives as long as the process and runs every check on its own UI thread.
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( FormattingSuite ).Assembly );

        // Issue #246 (f2f1ccfe, "Rename named styles without changing their selectors"): the prompt confirms only a
        // nonblank name that differs from the current one and closes with that name trimmed.
        await DialogTest( ui,
            "The rename prompt confirms only a new nonblank name and closes with it trimmed",
            () =>
        {
            var style = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
            RenameStyleDialog view = new( style );
            var closed = Results( view );
            var name = Named<TextBox>( view, "RenameStyleName" );
            var confirm = Named<Button>( view, "RenameStyleConfirm" );
            Check( view.Title == FormattingText.Format( FormattingText.RenameNamedStyleAction, "Spare" ) && name.Text == "Spare" && !confirm.IsEnabled,
                "The prompt did not start from the current name or offered an unchanged rename" );
            name.Text = "  Other ";
            Dispatcher.UIThread.RunJobs();
            Check( confirm.IsEnabled, "A new name could not be confirmed" );
            name.Text = "   ";
            Dispatcher.UIThread.RunJobs();
            Check( !confirm.IsEnabled, "A blank name could be confirmed" );
            name.Text = "  Other ";
            Dispatcher.UIThread.RunJobs();
            Click( confirm );
            Check( closed is [ "Other" ], "The prompt did not close with the trimmed name" );
        } );

        // Issue #218 (74f19d1a, "Direct editing ... must not mutate a shared named style"): only the checked properties
        // become the candidate of local overrides, an unsupported CSS value is refused with its reason, and the dialog
        // speaks the interface language (#649: from the module's own catalog).
        await DialogTest( ui,
            "Paragraph properties offer only checked valid values as local overrides in the interface language",
            () =>
        {
            Speak( "sr-Latn" );
            ParagraphFormattingDialog view = new( new( 2,
                [
                    new( CssProperties.LineHeight, "Line spacing", "1.5", false ),
                    new( CssProperties.MarginTop, FormattingText.SpaceBefore, "4px", false )
            ] ) );
            var closed = Results( view );
            var apply = Named<Button>( view, "ParagraphFormattingApply" );
            Check( view.Title == Serbian( nameof( FormattingText.DirectParagraphFormatting ) ) && view.CanResize, "The dialog lost its language or its resizable shell" );
            Check( !apply.IsEnabled && view.Candidate is null, "The dialog applied every displayed value by default" );
            Named<CheckBox>( view, "ParagraphUse_line_height" ).IsChecked = true;
            Check( view.Candidate is { Count: 1 } candidate && candidate[ CssProperties.LineHeight ] == "1.5" && apply.IsEnabled, "Unchecked properties entered the candidate" );
            Named<TextBox>( view, "ParagraphValue_line_height" ).Text = "invalid";
            Check( !apply.IsEnabled && view.Candidate is null && !string.IsNullOrEmpty( Named<TextBlock>( view, "ParagraphFormattingError" ).Text ),
                "The dialog accepted an unsupported CSS value" );
            Named<TextBox>( view, "ParagraphValue_line_height" ).Text = "2";
            Check( apply.IsEnabled && view.Candidate?.Count == 1, "The valid field did not recover after an error" );
            Click( apply );
            Check( closed is [ ImmutableDictionary<string, string> { Count: 1 } approved ] && approved[ CssProperties.LineHeight ] == "2", "Apply did not close with the checked property" );
            Speak( "en" );
        } );

        // Issue #219 (c13e97b4, "Display which supported properties are about to be promoted ... Do not indiscriminately
        // copy every computed CSS property"): the approval names its style, starts with nothing checked and its
        // candidate holds exactly the checked properties.
        var session = await DirectFixture();
        await session.ApplyParagraphPropertiesAsync( PromotionParagraph( session ), [ 0 ], PromotedFont );
        var preview = PromotionPreview( session );
        await DialogTest( ui,
            "A named style update starts with no property checked and its candidate is the checked delta",
            () =>
        {
            StyleUpdateDialog view = new( preview );
            Check( view.Title == FormattingText.Format( FormattingText.UpdateStyleToMatchSelection, preview.Name ) && view.Candidate is null,
                "The approval hid its target or preselected a property" );
            Named<CheckBox>( view, "ParagraphUse_font_family" ).IsChecked = true;
            Check( view.Candidate is { Count: 1 } chosen && chosen.ContainsKey( CssProperties.FontFamily ), "The approval did not isolate the checked delta" );
        } );

        // Issue #251 (5dacd0ec, "Remove approved unused styles in one undoable step"): styles are offered for removal,
        // but when some resources' references are uncertain the dialog names them and preserves every style unless
        // the user checks it; the result says whether the uncertainty was accepted.
        await DialogTest( ui,
            "Unused styles are preselected only when every reference is certain, and uncertain resources are named",
            () =>
        {
            var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
            UnusedStylesDialog certain = new( new( [ spare ], [] ) );
            var approved = Results( certain );
            Check( Named<CheckBox>( certain, "UnusedStyle-" + spare.Id ).IsChecked == true && certain.FindControl<TextBlock>( "UnusedStylesUncertain" ) is null,
                "A certainly unused style was not offered for removal" );
            Click( Named<Button>( certain, "UnusedStylesRemove" ) );
            Check( approved is [ UnusedStyleRemoval { AcceptUncertain: false, Ids: [ var removed ] } ] && removed == spare.Id, "The approval did not name the checked style" );

            UnusedStylesDialog uncertain = new( new( [ spare ], [ "book.xhtml" ] ) );
            var accepted = Results( uncertain );
            var remove = Named<Button>( uncertain, "UnusedStylesRemove" );
            Check( Named<CheckBox>( uncertain, "UnusedStyle-" + spare.Id ).IsChecked != true && !remove.IsEnabled
                && Named<TextBlock>( uncertain, "UnusedStylesUncertain" ).Text!.Contains( "book.xhtml", StringComparison.Ordinal ),
                "The dialog did not preserve styles with uncertain references by default" );
            Named<CheckBox>( uncertain, "UnusedStyle-" + spare.Id ).IsChecked = true;
            Click( remove );
            Check( accepted is [ UnusedStyleRemoval { AcceptUncertain: true, Ids.Length: 1 } ], "An explicit choice did not record the accepted uncertainty" );
        } );

        // Issues #252 (c7d01f66, "Count and locate every use of each style") and #248 (c3c748a3, "Find and open the
        // instances of the selected style"): the dialog lists each style with its count, starts at the requested style,
        // and Go to closes with the chosen use; a style without uses offers nothing to open.
        await DialogTest( ui,
            "Style usage starts at the requested style, lists its uses and closes with the chosen one",
            () =>
        {
            var body = BookStyles.Defaults[ 0 ];
            var spare = BookStyles.CreateUserStyle( body, "Spare" );
            StyleUse first = new( "one.xhtml", 0, "p", "First.", 10 );
            StyleUse second = new( "two.xhtml", 3, "p", "Second.", null );
            StyleUsageDialog view = new( "Usage", [ new( spare, [] ), new( body, [ first, second ] ) ], body.Id );
            var closed = Results( view );
            var styles = Named<ListBox>( view, "StyleUsageStyles" );
            var uses = Named<ListBox>( view, "StyleUsageUses" );
            var go = Named<Button>( view, "StyleUsageGoTo" );
            Check( styles is { ItemCount: 2, SelectedIndex: 1 } && uses is { ItemCount: 2, SelectedIndex: 0 } && go.IsEnabled,
                "The dialog did not start at the requested style with its uses" );
            Check( styles.SelectedItem?.ToString() == FormattingText.Format( FormattingText.StyleUsageRow, BookStyles.DisplayName( body ), 2 ), "A style row lost its use count" );
            uses.SelectedIndex = 1;
            Click( go );
            Check( closed is [ StyleUse chosen ] && chosen == second, "Go to did not close with the chosen use" );
            styles.SelectedIndex = 0;
            Check( uses.ItemCount == 0 && !go.IsEnabled, "A style without uses offered a place to open" );
        } );
    }

    /// <summary>Runs a check on the headless UI thread with the layout metrics the views read.</summary>
    private Task DialogTest( HeadlessUnitTestSession ui, string name, Action body ) => Test( name,
        () => ui.Dispatch( () =>
        {
            foreach ( var ( key, columns ) in DialogColumns )
            {
                Application.Current!.Resources[ key ] = columns;
            }

            body();
        }, CancellationToken.None ) );

    private static T Named<T>( DialogView view, string name ) where T : Control => view.FindControl<T>( name ) ?? throw new CheckFailedException( "Missing control " + name );

    /// <summary>Collects what the view asks its host to close with.</summary>
    private static List<object?> Results( DialogView view )
    {
        List<object?> closed = [];
        view.CloseRequested += closed.Add;
        return closed;
    }

    private static void Click( Button button ) => button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
}
