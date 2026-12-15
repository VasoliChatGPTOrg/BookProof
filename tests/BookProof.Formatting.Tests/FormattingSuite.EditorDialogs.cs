using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Themes;

namespace Vipl.BookProof.Formatting.Tests;

// Issue #677 (a module owns its whole domain): Formatting owns the style definition editor and the book design
// editor as dialog views. The halves of their GUI checks that never needed the application's window moved here from
// GuiSuite.StyleEditorFields.cs with the dialogs; their assertions are unchanged. The application's GUI suite keeps
// the halves that run the commands in the window.
internal sealed partial class FormattingSuite
{
    private async Task EditorDialogChecks()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( FormattingSuite ).Assembly );
        var book = await ChapterBook( ( "book.xhtml", "<p>Alpha</p><p>Beta</p>" ) );

        // Issue #377 (c7e4e722, "Add font, unit and color helpers to the style definition editor"): the editor offers
        // the book's, generic and installed fonts, steps a value in its own unit, picks or inherits a color, marks
        // only the invalid field and says how many elements use the style.
        await DialogTest( ui,
            "The style editor offers the book's and installed fonts, steps values in their own unit, picks or inherits colors, marks the invalid field and says how many elements use the style",
            () =>
        {
            // The font and color pickers open flyouts, which need the overlay layer of a templated window.
            Application.Current!.Styles.Insert( 0, new FluentTheme() );
            var body = BookStyles.Catalog( book ).Single( style => style.Id == BookStyles.BodyId );
            StyleEditorDialog dialog = new( BookStyles.Copy( body ), false, new( book, 3 ) );
            var host = Hosted( dialog );

            // The usage line names the number of elements a saved definition changes.
            var usage = Named<TextBlock>( dialog, "StyleUsage" );
            Check( usage.IsVisible && usage.Text == ControlsText.Format( FormattingText.StyleUsedByElements, 3 ), "The editor does not say how many elements use the style" );

            // The font list is the book's declared, the generic and the installed families; a choice writes valid CSS.
            var fonts = Named<ListBox>( dialog, "StyleFontChoices" );
            var offered = fonts.Items.OfType<FontChoice>().ToArray();
            Check( offered.SequenceEqual( FontCatalog.Choices( book ) ) && offered.Any( choice => choice.Source == FontSource.Generic ), "The font list is not the book's, generic and installed families" );
            var picker = Named<Button>( dialog, "StyleFontPicker" );
            picker.Flyout!.ShowAt( picker );
            Dispatcher.UIThread.RunJobs();
            fonts.SelectedItem = offered.First( choice => choice.Family == "sans-serif" );
            Dispatcher.UIThread.RunJobs();
            Check( Field( CssProperties.FontFamily ).Text == "sans-serif" && dialog.Candidate?.Properties[ CssProperties.FontFamily ] == "sans-serif", "Choosing a generic family did not write it" );
            if ( offered.FirstOrDefault( choice => choice.Source == FontSource.Installed && choice.Family.Contains( ' ' ) ) is { } spaced )
            {
                picker.Flyout.ShowAt( picker );
                Dispatcher.UIThread.RunJobs();
                fonts.SelectedItem = spaced;
                Dispatcher.UIThread.RunJobs();
                Check( Field( CssProperties.FontFamily ).Text == CharacterStyles.FamilyValue( spaced.Family ) && dialog.Candidate is not null, "An installed family with a space was not written as a quoted, valid value" );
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
                Check( stepped == to && dialog.Candidate is not null, $"{property}: {from} stepped {( larger ? "up" : "down" )} gave {stepped}, not {to}, or an invalid style" );
            }

            Choose( CssProperties.Color, "#8b0000" );
            Check( Field( CssProperties.Color ).Text == "#8b0000" && ( ( Border ) Picker( CssProperties.Color ).Content! ).Background is ISolidColorBrush { Color: var shown } && shown == Color.Parse( "#8b0000" )
                && dialog.Candidate?.Properties[ CssProperties.Color ] == "#8b0000",
                "A palette color did not reach the field, its swatch and the style" );
            Choose( CssProperties.Color, FormattingText.Inherit );
            Check( Field( CssProperties.Color ).Text == "" && dialog.Candidate?.Properties.ContainsKey( CssProperties.Color ) == false && Named<TextBlock>( dialog, "StyleInheritance" ).Text!.Contains( CssProperties.Color, StringComparison.Ordinal ),
                "Inherit did not clear the color and list it as inherited" );
            Choose( CssProperties.BackgroundColor, FormattingText.HighlightNone );
            Check( Field( CssProperties.BackgroundColor ).Text == "transparent" && dialog.Candidate is not null, "Removing the highlight did not write transparent" );

            // An invalid value is marked on its own field, blocks saving and clears when corrected; no other field is blamed.
            var size = Field( CssProperties.FontSize );
            var apply = Named<Button>( dialog, "StyleApply" );
            size.Text = "big";
            Dispatcher.UIThread.RunJobs();
            Check( size.Classes.Contains( StudioClasses.FieldInvalid ) && ToolTip.GetTip( size ) is string { Length: > 0 } && !apply.IsEnabled && Named<TextBlock>( dialog, "StyleError" ).Text is { Length: > 0 },
                "An invalid size is not marked on its field with its reason" );
            Check( !Field( CssProperties.LineHeight ).Classes.Contains( StudioClasses.FieldInvalid ) && !Field( CssProperties.FontFamily ).Classes.Contains( StudioClasses.FieldInvalid ), "A valid field was marked invalid" );
            size.Text = "1.2em";
            Dispatcher.UIThread.RunJobs();
            Check( !size.Classes.Contains( StudioClasses.FieldInvalid ) && ToolTip.GetTip( size ) is null && apply.IsEnabled, "A corrected field kept its error" );
            host.Close();

            // A new style has no uses to report.
            StyleEditorDialog fresh = new( BookStyles.CreateUserStyle( body, "Fresh" ), true, new( book ) );
            var freshHost = Hosted( fresh );
            Check( !Named<TextBlock>( fresh, "StyleUsage" ).IsVisible, "A new style reports uses" );
            freshHost.Close();
            return;

            TextBox Field( string property ) => Named<TextBox>( dialog, "Style-" + property );

            string Stepped( string property, string from, bool larger )
            {
                Field( property ).Text = from;
                Click( Named<Button>( dialog, $"Style-{property}-{( larger ? "up" : "down" )}" ) );
                Dispatcher.UIThread.RunJobs();
                return Field( property ).Text ?? "";
            }

            // A palette color, Inherit and a removed highlight each write the field and show in the swatch.
            Button Picker( string property ) => Named<Button>( dialog, "Style-" + property + "-picker" );

            void Choose( string property, string caption )
            {
                var colors = ( Panel ) ( ( Flyout ) Picker( property ).Flyout! ).Content!;
                Click( colors.Children.OfType<Button>().Single( choice => AutomationProperties.GetName( choice ) == caption ) );
                Dispatcher.UIThread.RunJobs();
            }
        } );

        // Issue #376 (878454d6, "Edit book designs by role"): the book design editor edits each role on its own and
        // closes with the definition. Issue #500 (TD-53): an untouched role's properties are compared as ordered keys
        // and values, without the reflection-based equality of the KeyValuePair struct.
        await DialogTest( ui,
            "The book design editor edits each role on its own, shows inherited body values, marks the invalid role and field and closes with the definition",
            () =>
        {
            var initial = BookThemes.Duplicate( BookThemes.Presets[ 0 ], "Roles" );
            DesignDefinitionDialog dialog = new( initial, true );
            var closed = Results( dialog );
            var host = Hosted( dialog );
            var roles = Named<ListBox>( dialog, "DesignRoles" );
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
            Check( Field( CssProperties.FontSize ).Text == "" && Field( CssProperties.FontSize ).PlaceholderText == ControlsText.Format( FormattingText.DesignInheritedValue, Style( initial, BookStyles.BodyId ).Properties[ CssProperties.FontSize ] ),
                "A property the quotation leaves to the body does not show the body's value as its hint" );
            Field( CssProperties.Color ).Text = "#8b0000";
            Select( heading.ToString() );
            Check( Field( CssProperties.FontSize ).Text == "2.4em" && Named<TextBox>( dialog, "DesignRoleCss" ).Text!.Contains( "font-size: 2.4em", StringComparison.Ordinal ), "The heading lost its edit or its CSS preview while the quotation was shown" );

            // An invalid value names its role, marks its field and blocks saving until it is corrected.
            Field( CssProperties.LineHeight ).Text = "tall";
            Dispatcher.UIThread.RunJobs();
            var error = Named<TextBlock>( dialog, "DesignError" );
            Check( !save.IsEnabled && Field( CssProperties.LineHeight ).Classes.Contains( StudioClasses.FieldInvalid ) && !Field( CssProperties.FontSize ).Classes.Contains( StudioClasses.FieldInvalid )
                && error.Text!.Contains( heading.ToString(), StringComparison.Ordinal ),
                "An invalid heading value is not marked on its field and role: " + error.Text );
            Select( quote.ToString() );
            Check( !save.IsEnabled && dialog.GetVisualDescendants().OfType<TextBox>().Where( field => field.IsEffectivelyVisible ).All( field => !field.Classes.Contains( StudioClasses.FieldInvalid ) ),
                "Another role shows the heading's error on its own fields or allows saving" );
            Select( heading.ToString() );
            Field( CssProperties.LineHeight ).Text = "";
            Dispatcher.UIThread.RunJobs();
            Check( save.IsEnabled && error.Text == "", "Clearing the invalid value did not allow saving" );

            // The page role sets the paper and side margins in the body style.
            Select( FormattingText.DesignPageLayout );
            Field( CssProperties.BackgroundColor ).Text = "#ffffff";
            Field( CssProperties.MarginLeft ).Text = "2em";
            Dispatcher.UIThread.RunJobs();
            Click( save );
            Dispatcher.UIThread.RunJobs();
            Check( closed is [ BookTheme ], "The editor did not close with the design" );
            var saved = ( BookTheme ) closed[ 0 ]!;
            Check( Style( saved, heading.Id ).Properties[ CssProperties.FontSize ] == "2.4em" && !Style( saved, heading.Id ).Properties.ContainsKey( CssProperties.LineHeight )
                && Style( saved, quote.Id ).Properties[ CssProperties.Color ] == "#8b0000" && Style( saved, BookStyles.BodyId ).Properties[ CssProperties.BackgroundColor ] == "#ffffff"
                && Style( saved, BookStyles.BodyId ).Properties[ CssProperties.MarginLeft ] == "2em",
                "The saved design does not hold each role's own edits" );
            Check( saved.Styles.Where( style => style.Id != heading.Id && style.Id != quote.Id && style.Id != BookStyles.BodyId ).All( style => Style( initial, style.Id ).Properties is var before && style.Properties.Keys.SequenceEqual( before.Keys ) && style.Properties.Values.SequenceEqual( before.Values ) )
                && Style( saved, BookStyles.BodyId ).Properties[ CssProperties.FontSize ] == Style( initial, BookStyles.BodyId ).Properties[ CssProperties.FontSize ],
                "An untouched role changed" );
            host.Close();
            return;

            TextBox Field( string property ) => Named<TextBox>( dialog, "Design-" + property );

            void Select( string caption )
            {
                roles.SelectedItem = roles.Items.Cast<object>().Single( role => role.ToString() == caption );
                Dispatcher.UIThread.RunJobs();
            }

            NamedStyleSnapshot Style( BookTheme theme, string id ) => theme.Styles.Single( style => style.Id == id );
        } );
    }

    /// <summary>Shows a view in a plain window that carries its classes, as the application's host does.</summary>
    private static Window Hosted( DialogView view )
    {
        Window host = new()
        {
            Content = view
        };
        host.Classes.AddRange( view.Classes );
        host.Show();
        Dispatcher.UIThread.RunJobs();
        return host;
    }
}
