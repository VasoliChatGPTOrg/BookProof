using System.Xml.Linq;
using Avalonia.Media;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.Formatting.Localization;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private StudioWindow DirectWorkspace()
    {
        var book = Sample( "revision.epub" );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Direct formatting</title></head><body><p id='a' class='bp-body'>Alpha <strong id='importance'>word</strong> <em id='emphasis' lang='sr'>other</em> <a id='link' href='#a'>plain</a>.</p><p id='b' class='bp-body'>Other paragraph.</p></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        var setup = new EditingSession( new ReviewProject
        {
            After = book
        } );
        Pump( setup.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ) ) ) );
        return OpenRevision( setup.Project.After! );
    }

    private void DirectFormattingGuiChecks()
    {
        Test( "Paragraph formatting changes only approved fields on the selected paragraph and keeps named CSS unchanged",
            () =>
        {
            var studio = DirectWorkspace();
            var before = studio.Session.Project.After!;
            var named = before.StylesheetPaths.Single();
            var namedBytes = before.Resources[ named ];
            var source = before.GetDocumentSource( "book.xhtml" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 0 );
            Dispatcher.UIThread.RunJobs();
            var inspected = false;
            studio.DialogAnswers.ParagraphFormatting = request =>
            {
                inspected = true;
                Check( request.Paragraphs == 1 && request.Fields.Any( field => field.Property == CssProperties.MarginTop ), "The dialog lost the selected paragraph or its editable properties" );
                return Task.FromResult<ImmutableDictionary<string, string>?>( new Dictionary<string, string>
                {
                    [ CssProperties.MarginTop ] = "12px",
                    [ CssProperties.TextAlign ] = "justify"
                }.ToImmutableDictionary() );
            };
            Execute( studio, "paragraph-properties" );
            Check( inspected && studio.GlobalStatus.Text == FormattingText.DirectParagraphFormattingApplied, "The paragraph command did not apply its approved values" );
            Check( studio.Session.Project.After!.Resources[ named ].SequenceEqual( namedBytes ), "The local command changed the shared style" );
            Check( Find<TextBlock>( studio, "StudioParagraphSpaceBefore" ).Text == "12px" && Find<TextBlock>( studio, "StudioParagraphAlignment" ).Text == "justify", "The Inspector did not reflect the local paragraph values" );
            var changed = XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) );
            Check( GuiListElement( changed, "b" ).Attribute( "class" )?.Value == "bp-body", "The local command changed another paragraph" );
            UndoSingleStyleChange( studio, "book.xhtml", source );
        } );

        Test( "Canceled or stale paragraph approvals preserve current source drafts selections and history",
            () =>
        {
            foreach ( var cancel in new[] { true, false } )
            {
                var studio = DirectWorkspace();
                var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
                studio.SelectParagraph( buffer, 0 );
                Dispatcher.UIThread.RunJobs();
                var revision = studio.Session.Project.After;
                studio.DialogAnswers.ParagraphFormatting = _ =>
                {
                    if ( cancel )
                        return Task.FromResult<ImmutableDictionary<string, string>?>( null );
                    studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer -->" );
                    return Task.FromResult<ImmutableDictionary<string, string>?>( ImmutableDictionary<string, string>.Empty.Add( CssProperties.MarginTop, "12px" ) );
                };
                Execute( studio, "paragraph-properties" );
                Check( ReferenceEquals( revision, studio.Session.Project.After ) && !studio.Session.CanUndo, "A canceled or stale dialog changed committed state" );
                Check( cancel || buffer.Draft.EndsWith( "<!-- newer -->", StringComparison.Ordinal ), "A stale dialog replaced the newer draft" );
                Check( cancel || studio.GlobalStatus.Text == FormattingText.DirectParagraphTargetChanged, "A stale approval did not explain why it was refused" );
                studio.CloseTestSession();
            }
        } );

        // Issue #218 (74f19d1a, "Direct editing ... must not mutate a shared named style"): the paragraph dialog offers
        // only checked properties as its candidate, refuses an unsupported CSS value and keeps its language and size.
        // Issue #677: Formatting owns the dialog's content; the check shows it in the application's dialog window.
        Test( "Native paragraph fields apply only checked properties validate CSS and use localized themed geometry",
            () =>
        {
            var previous = CultureInfo.CurrentUICulture;
            try
            {
                foreach ( var language in new[] { "en", "sr-Latn" } )
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                    var studio = OpenStudio( "edit" );
                    var view = new ParagraphFormattingDialog( new( 2, [
                        new( CssProperties.LineHeight, UiText.LineSpacing, "1.5", false ),
                        new( CssProperties.MarginTop, FormattingText.SpaceBefore, "4px", false )
                    ] ) );
                    var dialog = Track( new DialogViewWindow( view ) );
                    dialog.Width = 730;
                    dialog.Show();
                    Dispatcher.UIThread.RunJobs();
                    Check( dialog.Title == FormattingText.DirectParagraphFormatting && dialog.Width == 730, "The dialog lost its language or explicit size" );
                    var apply = Find<Button>( dialog, "ParagraphFormattingApply" );
                    Check( !apply.IsEnabled && view.Candidate is null, "The dialog applied every displayed computed value by default" );
                    Find<CheckBox>( dialog, "ParagraphUse_line_height" ).IsChecked = true;
                    Check( view.Candidate is { Count: 1 } candidate && candidate[ CssProperties.LineHeight ] == "1.5" && apply.IsEnabled, "Unchecked properties entered the candidate" );
                    Find<TextBox>( dialog, "ParagraphValue_line_height" ).Text = "invalid";
                    Check( !apply.IsEnabled && !string.IsNullOrEmpty( Find<TextBlock>( dialog, "ParagraphFormattingError" ).Text ), "The dialog accepted an unsupported CSS value" );
                    Find<TextBox>( dialog, "ParagraphValue_line_height" ).Text = "2";
                    Check( apply.IsEnabled && view.Candidate?.Count == 1, "The valid field did not recover after an error" );
                    dialog.Close();
                    studio.CloseTestSession();
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        } );

        // TD-30 (#529): the paragraph dialog applied "studio-error", which no theme declares, so a refused CSS value showed
        // in the ordinary foreground. Its message now carries the declared error class and the danger color in every theme.
        Test( "The paragraph formatting error carries the error role in the light dark and system themes",
            () =>
        {
            var previous = Application.Current!.RequestedThemeVariant;
            var studio = OpenStudio( "edit" );
            try
            {
                foreach ( var theme in new[] { "theme-light", "theme-dark", "theme-system" } )
                {
                    Execute( studio, theme );
                    var dialog = Track( new DialogViewWindow( new ParagraphFormattingDialog( new( 2, [ new( CssProperties.LineHeight, UiText.LineSpacing, "1.5", false ) ] ) ) ) );
                    dialog.Show();
                    Dispatcher.UIThread.RunJobs();
                    Find<CheckBox>( dialog, "ParagraphUse_line_height" ).IsChecked = true;
                    Find<TextBox>( dialog, "ParagraphValue_line_height" ).Text = "invalid";
                    Dispatcher.UIThread.RunJobs();
                    var error = Find<TextBlock>( dialog, "ParagraphFormattingError" );
                    var danger = dialog.FindResource( dialog.ActualThemeVariant, "Studio.Danger" ) as ISolidColorBrush;
                    var ordinary = dialog.FindResource( dialog.ActualThemeVariant, "Studio.Foreground" ) as ISolidColorBrush;
                    Check( !string.IsNullOrEmpty( error.Text ) && error.Classes.Contains( StudioClasses.FileError ), $"The refused value lost its error class in {theme}" );
                    Check( danger is not null && ordinary is not null && danger.Color != ordinary.Color && error.Foreground is ISolidColorBrush shown && shown.Color == danger.Color,
                        $"The refused value is not drawn in the danger color in {theme}: {error.Foreground}" );
                    dialog.Close();
                }
            }
            finally
            {
                Application.Current.RequestedThemeVariant = previous;
                studio.CloseTestSession();
            }
        } );

        Test( "Visual ribbon formatting uses b and i and clearing it preserves author strong em language and links",
            () =>
        {
            var studio = DirectWorkspace();
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var start = code.Text.IndexOf( "word</", StringComparison.Ordinal );
            var end = code.Text.IndexOf( "plain</", StringComparison.Ordinal ) + 5;
            code.Select( start, end - start );
            code.TextArea.Focus();
            Execute( studio, "bold", "italic" );
            var xml = XDocument.Parse( code.Text );
            Check( xml.Descendants().Any( element => element.Name.LocalName == "b" ) && xml.Descendants().Any( element => element.Name.LocalName == "i" ), "The visual commands still authored strong/em" );
            Execute( studio, "clear-formatting" );
            xml = XDocument.Parse( code.Text );
            Check( GuiListElement( xml, "importance" ).Name.LocalName == "strong", "Clear removed semantic importance" );
            Check( GuiListElement( xml, "emphasis" ).Name.LocalName == "em" && GuiListElement( xml, "emphasis" ).Attribute( "lang" )?.Value == "sr", "Clear removed semantic emphasis or language" );
            Check( GuiListElement( xml, "link" ).Attribute( "href" )?.Value == "#a", "Clear changed the link" );
        } );
    }
}
