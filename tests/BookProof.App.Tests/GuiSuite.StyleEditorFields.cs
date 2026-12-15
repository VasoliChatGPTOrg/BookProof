using Avalonia.Automation;
using Avalonia.Media;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #377 (c7e4e722, "Add font, unit and color helpers to the style definition editor"). Issue #677: the editor is
    // a dialog view of the Formatting module; the check stays here while the view draws the icon set and the bundled
    // fonts the application's assembly serves.
    private void StyleEditorFields() => Test( "The style editor offers the book's and installed fonts, steps values in their own unit, picks or inherits colors, marks the invalid field and says how many elements use the style",
        () =>
    {
        var studio = OpenDemoDesign();
        var book = studio.Session.Project.After!;
        var revision = Snapshot( book );
        var body = BookStyles.Catalog( book ).Single( style => style.Id == BookStyles.BodyId );
        StyleEditorDialog editor = new( BookStyles.Copy( body ), false, new( book, 3 ) );
        var dialog = Track( new DialogViewWindow( editor ) );
        dialog.Show( studio );
        Dispatcher.UIThread.RunJobs();

        // The usage line names the number of elements a saved definition changes.
        var usage = dialog.FindControl<TextBlock>( "StyleUsage" )!;
        Check( usage.IsVisible && usage.Text == FormattingText.Format( FormattingText.StyleUsedByElements, 3 ), "The editor does not say how many elements use the style" );

        // The font list is the book's declared, the generic and the installed families; a choice writes valid CSS.
        var fonts = dialog.FindControl<ListBox>( "StyleFontChoices" )!;
        var offered = fonts.Items.OfType<FontChoice>().ToArray();
        Check( offered.SequenceEqual( FontCatalog.Choices( book ) ) && offered.Any( choice => choice.Source == FontSource.Generic ), "The font list is not the book's, generic and installed families" );
        var picker = dialog.FindControl<Button>( "StyleFontPicker" )!;
        picker.Flyout!.ShowAt( picker );
        Dispatcher.UIThread.RunJobs();
        fonts.SelectedItem = offered.First( choice => choice.Family == "sans-serif" );
        Dispatcher.UIThread.RunJobs();
        Check( Field( CssProperties.FontFamily ).Text == "sans-serif" && editor.Candidate?.Properties[ CssProperties.FontFamily ] == "sans-serif", "Choosing a generic family did not write it" );
        if ( offered.FirstOrDefault( choice => choice.Source == FontSource.Installed && choice.Family.Contains( ' ' ) ) is { } spaced )
        {
            picker.Flyout.ShowAt( picker );
            Dispatcher.UIThread.RunJobs();
            fonts.SelectedItem = spaced;
            Dispatcher.UIThread.RunJobs();
            Check( Field( CssProperties.FontFamily ).Text == CharacterStyles.FamilyValue( spaced.Family ) && editor.Candidate is not null, "An installed family with a space was not written as a quoted, valid value" );
        }

        // Steps keep the author's unit and its natural increment.
        ( string Property, string From, bool Larger, string To )[] steps =
        [
            ( CssProperties.FontSize, "1em", true, "1.1em" ),
            ( CssProperties.FontSize, "12pt", true, "14pt" ),
            ( CssProperties.FontSize, "120%", false, "110%" ),
            ( CssProperties.LineHeight, "1.4", true, "1.5" ),
            ( CssProperties.MarginTop, "0", false, "0" ),
            ( CssProperties.MarginBottom, "0.5em", true, "0.6em" ),
            ( CssProperties.MarginBottom, "6px", false, "5px" ),
            ( CssProperties.TextIndent, "0em", false, "-0.1em" ),
            ( CssProperties.MarginTop, "", true, "0.1em" )
        ];
        foreach ( var ( property, from, larger, to ) in steps )
        {
            var stepped = Stepped( property, from, larger );
            Check( stepped == to && editor.Candidate is not null, $"{property}: {from} stepped {( larger ? "up" : "down" )} gave {stepped}, not {to}, or an invalid style" );
        }

        Choose( CssProperties.Color, "#8b0000" );
        Check( Field( CssProperties.Color ).Text == "#8b0000" && ( ( Border ) Picker( CssProperties.Color ).Content! ).Background is ISolidColorBrush { Color: var shown } && shown == Color.Parse( "#8b0000" )
            && editor.Candidate?.Properties[ CssProperties.Color ] == "#8b0000",
            "A palette color did not reach the field, its swatch and the style" );
        Choose( CssProperties.Color, FormattingText.Inherit );
        Check( Field( CssProperties.Color ).Text == "" && editor.Candidate?.Properties.ContainsKey( CssProperties.Color ) == false && dialog.FindControl<TextBlock>( "StyleInheritance" )!.Text!.Contains( CssProperties.Color, StringComparison.Ordinal ),
            "Inherit did not clear the color and list it as inherited" );
        Choose( CssProperties.BackgroundColor, FormattingText.HighlightNone );
        Check( Field( CssProperties.BackgroundColor ).Text == "transparent" && editor.Candidate is not null, "Removing the highlight did not write transparent" );

        // An invalid value is marked on its own field, blocks saving and clears when corrected; no other field is blamed.
        var size = Field( CssProperties.FontSize );
        var apply = dialog.FindControl<Button>( "StyleApply" )!;
        size.Text = "big";
        Dispatcher.UIThread.RunJobs();
        Check( size.Classes.Contains( "studio-field-invalid" ) && ToolTip.GetTip( size ) is string { Length: > 0 } && !apply.IsEnabled && dialog.FindControl<TextBlock>( "StyleError" )!.Text is { Length: > 0 },
            "An invalid size is not marked on its field with its reason" );
        Check( !Field( CssProperties.LineHeight ).Classes.Contains( "studio-field-invalid" ) && !Field( CssProperties.FontFamily ).Classes.Contains( "studio-field-invalid" ), "A valid field was marked invalid" );
        size.Text = "1.2em";
        Dispatcher.UIThread.RunJobs();
        Check( !size.Classes.Contains( "studio-field-invalid" ) && ToolTip.GetTip( size ) is null && apply.IsEnabled, "A corrected field kept its error" );
        dialog.Close();

        // A new style has no uses to report.
        var fresh = Track( new DialogViewWindow( new StyleEditorDialog( BookStyles.CreateUserStyle( body, "Fresh" ), true, new( book ) ) ) );
        fresh.Show( studio );
        Dispatcher.UIThread.RunJobs();
        Check( !fresh.FindControl<TextBlock>( "StyleUsage" )!.IsVisible, "A new style reports uses" );
        fresh.Close();

        // The command gives the editor the live book and the real number of uses; cancelling changes nothing.
        studio.DialogAnswers.Style = _ => Task.FromResult<NamedStyle?>( null );
        Execute( studio, "modify-style:" + BookStyles.BodyId );
        var expected = StyleUsage.Locate( book, [ body ] ).Sum( entry => entry.Uses.Length );
        Check( studio.DialogAnswers.StyleContext is { } context && ReferenceEquals( context.Book, book ) && context.Uses == expected && expected > 0, "The command did not give the editor the book and the number of uses" );
        Check( BookUntouched( studio, revision ), "Cancelling the editor changed the book" );
        studio.CloseTestSession();
        return;

        TextBox Field( string property ) => dialog.FindControl<TextBox>( "Style-" + property )!;

        void Click( string name )
        {
            dialog.FindControl<Button>( name )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }

        string Stepped( string property, string from, bool larger )
        {
            Field( property ).Text = from;
            Click( $"Style-{property}-{( larger ? "up" : "down" )}" );
            return Field( property ).Text ?? "";
        }

        // A palette color, Inherit and a removed highlight each write the field and show in the swatch.
        Button Picker( string property ) => dialog.FindControl<Button>( "Style-" + property + "-picker" )!;

        void Choose( string property, string caption )
        {
            var colors = ( Panel ) ( ( Flyout ) Picker( property ).Flyout! ).Content!;
            colors.Children.OfType<Button>().Single( choice => AutomationProperties.GetName( choice ) == caption ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }
    } );

    // Issue #376: the book design editor edits each role on its own and saves the definition without applying it. Issue #500
    // (TD-53): an untouched role's properties are compared as ordered entries through SameEntries, with the same result.
    private void DesignRoleEditor() => Test( "The book design editor edits each role on its own, shows inherited body values, marks the invalid role and field and saves the definition without applying it",
        () =>
    {
        var studio = OpenDemoDesign();
        var revision = Snapshot( studio.Session.Project.After! );
        var initial = BookThemes.Duplicate( BookThemes.Presets[ 0 ], "Roles" );
        var dialog = Track( new DialogViewWindow( new DesignDefinitionDialog( initial, true ) ) );
        var editing = dialog.ShowDialog<BookTheme?>( studio );
        Dispatcher.UIThread.RunJobs();
        var roles = dialog.FindControl<ListBox>( "DesignRoles" )!;
        var save = dialog.GetVisualDescendants().OfType<Button>().Single( button => button.IsDefault );

        var heading = Style( initial, BookStyles.HeadingId( 1 ) );
        var quote = Style( initial, BookStyles.QuoteId );
        string[] captions = [ .. roles.Items.Cast<object>().Select( role => role.ToString()! ) ];
        Check( captions[ 0 ] == Style( initial, BookStyles.BodyId ).ToString() && captions[ 1 ] == heading.ToString() && captions[ ^ 1 ] == FormattingText.DesignPageLayout && captions.Length == initial.Styles.Length + 1,
            "The roles are not body text, the headings, the other styles and the page: " + string.Join( ", ", captions ) );

        // A heading and a quotation change independently and keep their values while another role is shown.
        Select( heading.ToString() );
        Check( Field( CssProperties.FontSize ).Text == heading.Properties[ CssProperties.FontSize ], "The heading role does not show its own size" );
        Field( CssProperties.FontSize ).Text = "2.4em";
        Select( quote.ToString() );
        Check( Field( CssProperties.FontSize ).Text == "" && Field( CssProperties.FontSize ).PlaceholderText == FormattingText.Format( FormattingText.DesignInheritedValue, Style( initial, BookStyles.BodyId ).Properties[ CssProperties.FontSize ] ),
            "A property the quotation leaves to the body does not show the body's value as its hint" );
        Field( CssProperties.Color ).Text = "#8b0000";
        Select( heading.ToString() );
        Check( Field( CssProperties.FontSize ).Text == "2.4em" && dialog.FindControl<TextBox>( "DesignRoleCss" )!.Text!.Contains( "font-size: 2.4em", StringComparison.Ordinal ), "The heading lost its edit or its CSS preview while the quotation was shown" );

        // An invalid value names its role, marks its field and blocks saving until it is corrected.
        Field( CssProperties.LineHeight ).Text = "tall";
        Dispatcher.UIThread.RunJobs();
        var error = dialog.FindControl<TextBlock>( "DesignError" )!;
        Check( !save.IsEnabled && Field( CssProperties.LineHeight ).Classes.Contains( "studio-field-invalid" ) && !Field( CssProperties.FontSize ).Classes.Contains( "studio-field-invalid" )
            && error.Text!.Contains( heading.ToString(), StringComparison.Ordinal ),
            "An invalid heading value is not marked on its field and role: " + error.Text );
        Select( quote.ToString() );
        Check( !save.IsEnabled && NoFieldInvalid( dialog ), "Another role shows the heading's error on its own fields or allows saving" );
        Select( heading.ToString() );
        Field( CssProperties.LineHeight ).Text = "";
        Dispatcher.UIThread.RunJobs();
        Check( save.IsEnabled && error.Text == "", "Clearing the invalid value did not allow saving" );

        // The page role sets the paper and side margins in the body style.
        Select( FormattingText.DesignPageLayout );
        Field( CssProperties.BackgroundColor ).Text = "#ffffff";
        Field( CssProperties.MarginLeft ).Text = "2em";
        Dispatcher.UIThread.RunJobs();
        save.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( editing );
        var saved = editing.Result!;
        Check( Style( saved, heading.Id ).Properties[ CssProperties.FontSize ] == "2.4em" && !Style( saved, heading.Id ).Properties.ContainsKey( CssProperties.LineHeight )
            && Style( saved, quote.Id ).Properties[ CssProperties.Color ] == "#8b0000" && Style( saved, BookStyles.BodyId ).Properties[ CssProperties.BackgroundColor ] == "#ffffff"
            && Style( saved, BookStyles.BodyId ).Properties[ CssProperties.MarginLeft ] == "2em",
            "The saved design does not hold each role's own edits" );
        Check( saved.Styles.Where( style => style.Id != heading.Id && style.Id != quote.Id && style.Id != BookStyles.BodyId ).All( style => SameEntries( style.Properties, Style( initial, style.Id ).Properties ) )
            && Style( saved, BookStyles.BodyId ).Properties[ CssProperties.FontSize ] == Style( initial, BookStyles.BodyId ).Properties[ CssProperties.FontSize ],
            "An untouched role changed" );

        // Cancelling the command leaves the book; saving stores the definition and does not restyle the documents.
        studio.DialogAnswers.DesignDefinition = ( _, _ ) => Task.FromResult<BookTheme?>( null );
        Execute( studio, "new-book-design" );
        Check( BookUntouched( studio, revision ), "Cancelling the design editor changed the book" );
        studio.DialogAnswers.DesignDefinition = ( _, _ ) => Task.FromResult<BookTheme?>( saved );
        Execute( studio, "new-book-design" );
        Settle( studio );
        var book = studio.Session.Project.After!;
        Check( BookThemes.Catalog( book ).Any( theme => theme.Id == saved.Id && Style( theme, heading.Id ).Properties[ CssProperties.FontSize ] == "2.4em" ),
            "The saved design is not in the book's catalog: " + studio.GlobalStatus.Text );
        Check( book.Documents.All( document => revision[ document.Path ].SequenceEqual( book.Resources[ document.Path ] ) ), "Saving a design definition restyled the documents" );
        studio.CloseTestSession();
        return;

        TextBox Field( string property ) => dialog.FindControl<TextBox>( "Design-" + property )!;

        void Select( string caption )
        {
            roles.SelectedItem = roles.Items.Cast<object>().Single( role => role.ToString() == caption );
            Dispatcher.UIThread.RunJobs();
        }

        NamedStyleSnapshot Style( BookTheme theme, string id ) => theme.Styles.Single( style => style.Id == id );
    } );

    private static bool NoFieldInvalid( Window dialog ) => dialog.GetVisualDescendants().OfType<TextBox>().Where( field => field.IsEffectivelyVisible ).All( field => !field.Classes.Contains( "studio-field-invalid" ) );
}
