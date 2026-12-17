using Vipl.BookProof.Typography.Localization;
using System.Xml.Linq;
using Avalonia.Automation;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void TypographyEditing()
    {
        Test( "Unicode picker searches names, rejects isolated surrogates and inserts a supplementary character",
            () =>
        {
            var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Symbols</title></head><body><p>Before after</p></body></html>" );
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "after", 0 );
            var command = studio.ExecuteAsync( "insert-symbol" );
            WaitForUi( () => ViewWindows<UnicodeInsertionDialog>( studio ).Any() || command.IsCompleted );
            var dialog = ViewWindows<UnicodeInsertionDialog>( studio ).Single();
            var fields = dialog.GetVisualDescendants().OfType<TextBox>().ToArray();
            fields.Single( box => AutomationProperties.GetName( box ) == FormattingText.UnicodeSearch ).Text = FormattingText.UnicodeOmega;
            var input = fields.Single( box => AutomationProperties.GetName( box ) == FormattingText.UnicodeCodePoint );
            Dispatcher.UIThread.RunJobs();
            Check( dialog.GetVisualDescendants().OfType<ComboBox>().Single().Items.OfType<ViewChoice<string>>().Single().Value == "Ω" );
            var insert = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, ControlsText.Insert ) );
            input.Text = "U+D800";
            Dispatcher.UIThread.RunJobs();
            Check( !insert.IsEnabled && UnicodeInsertionDialog.CodePoint( "U+110000" ) is null );
            input.Text = "U+1F600";
            Dispatcher.UIThread.RunJobs();
            Check( insert.IsEnabled );
            insert.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            Check( XDocument.Parse( code.Text ).Descendants().Single( element => element.Name.LocalName == "p" ).Value == "Before 😀after" );
        } );

        Test( "A dash replaces selected text inside its author markup and Undo restores it",
            () =>
        {
            var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Dash</title></head><body><p>Keep&#160;<em>replace</em> tail</p></body></html>" );
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "replace", 0 );
            var source = code.Text;
            new SourceSelection( code.CaretOffset, code.CaretOffset + "replace".Length ).Restore( code, true );
            InsertTextChoice( studio, "insert-dash", 1 );
            Check( ReplacedInsideElement( code.Text, "Keep\u00a0— tail", "—" ) );
            Execute( studio, "undo" );
            Check( code.Text == source );
        } );

        foreach ( var view in new[] { "view-code", "view-design" } )
        {
            Test( $"{view} applies a reviewed language-scoped typography preview through shared Undo while preserving Original and other drafts",
                () => CheckTypographyWorkflow( view ) );
            Test( $"{view} inserts explicit nonbreaking spaces and soft hyphens at the active caret through shared draft history",
                () => CheckAuthorCharacters( view ) );
        }
        Test( "Typography protects Original invalid drafts and newer source while keeping cancellation free of history",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var calls = 0;
            studio.DialogAnswers.Typography = _ =>
            {
                calls ++;
                return Task.FromResult<TypographyPreview?>( null );
            };
            Pump( studio.LoadBookAsync( BookSide.Original, TypographyBook() ) );
            Execute( studio, "typography", "insert-nbsp", "insert-soft-hyphen" );
            Check( calls == 0 );
            Pump( studio.LoadBookAsync( BookSide.Revision, TypographyBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var valid = buffer.Draft;
            code.Text = "<html";
            Execute( studio, "typography" );
            Check( calls == 0 && buffer.Draft == "<html" );
            Execute( studio, "undo" );
            SelectCharacterText( studio, "view-code", "type", "Reč", 0, 3 );
            var version = studio.Session.ChangeVersion;
            Execute( studio, "typography" );
            Check( calls == 1 && buffer.Draft == valid && !buffer.Modified && studio.Session.ChangeVersion == version );

            var entered = new TaskCompletionSource();
            var answer = new TaskCompletionSource<TypographyPreview?>();
            TypographyPreview? preview = null;
            studio.DialogAnswers.Typography = request =>
            {
                preview = TypographyPreviewFor( request );
                entered.SetResult();
                return answer.Task;
            };
            var editing = studio.ExecuteAsync( "typography" );
            Pump( entered.Task );
            code.Text += "<!-- newer draft -->";
            var newer = buffer.Draft;
            answer.SetResult( preview );
            Pump( editing );
            Check( buffer.Draft == newer && studio.GlobalStatus.Text == FormattingText.TypographyContextChanged );
        } );
        Test( "The typography dialog requires a fresh preview exposes accessible options and follows shared theme dimensions",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var source = TypographyBook().GetDocumentSource( "book.xhtml" );
            TypographyDialog view = new( new( source, 0, 0, "sr-Latn", new() ) );
            var dialog = TrackView( view );
            var editing = dialog.ShowDialog<TypographyPreview?>( studio );
            Dispatcher.UIThread.RunJobs();
            var apply = Find<Button>( dialog, "TypographyApply" );
            var preview = Find<Button>( dialog, "TypographyPreview" );
            var smart = Find<CheckBox>( dialog, "TypographySmartQuotes" );
            var language = Find<TextBox>( dialog, "TypographyLanguage" );
            Check( !apply.IsEnabled && language.Text == "sr-Latn" && AutomationProperties.GetName( smart ) == FormattingText.ReplaceStraightQuotes );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.TypographyDialog.Width" )!
                && dialog.Height == ( double ) dialog.FindResource( "Studio.Layout.TypographyDialog.Height" )! );
            Check( Find<TextBox>( dialog, "TypographySubstitutions" ).Height == ( double ) dialog.FindResource( "Studio.Layout.TypographyDialog.RulesHeight" )! );
            smart.IsChecked = true;
            preview.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( view.PreviewTask );
            Check( apply.IsEnabled && Find<ListBox>( dialog, "TypographyChanges" ).ItemCount == 2 );
            language.Text = "en";
            Check( !apply.IsEnabled && Find<ListBox>( dialog, "TypographyChanges" ).ItemCount == 0 );
            preview.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( view.PreviewTask );
            Check( apply.IsEnabled );
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            var result = editing.GetAwaiter().GetResult();
            Check( result is not null && result.Options.Language == "en" && result.After.Contains( "“Word”", StringComparison.Ordinal )
                && result.After.Contains( "\"Reč\"", StringComparison.Ordinal ) );
        } );
    }

    private void CheckTypographyWorkflow( string view )
    {
        var studio = OpenStudio( "edit" );
        var original = TypographyBook();
        var originalBytes = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, TypographyBook() ) );
        Execute( studio, view );
        SelectCharacterText( studio, view, "type", "Reč", 3, 0 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( other, "<html" );
        var source = buffer.Draft;
        studio.DialogAnswers.Typography = request =>
        {
            Check( request.Language == "sr-Latn" );
            return Task.FromResult<TypographyPreview?>( TypographyPreviewFor( request ) );
        };
        Execute( studio, "typography" );
        var result = buffer.Draft;
        Check( result.Contains( "„Reč“ u\u00A0<em id='mark'>gradu</em> pored", StringComparison.Ordinal ), studio.GlobalStatus.Text ?? "No status" );
        Check( result.Contains( "<p id='outside' lang='en'>\"Word\"</p>", StringComparison.Ordinal ) && other.Draft == "<html" );
        Check( studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection?.Direction == SelectionDirection.Backward );
        Check( studio.State.TypographyCorrections.Language == "sr-Latn" && Preserved( original, originalBytes ) );
        Execute( studio, "undo" );
        Check( buffer.Draft == source && other.Draft == "<html" );
        Execute( studio, "redo" );
        Check( buffer.Draft == result );
        studio.Session.UpdateDraft( other, other.Baseline );
        Execute( studio, "apply-drafts", "view-split" );
        Check( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == result && Preserved( original, originalBytes ) );
        var path = Path.Combine( TempDirectory, "typography.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        var saved = Completed( ReviewProject.LoadAsync( path ) ).Workspace.TypographyCorrections;
        Check( saved is { Language: "sr-Latn", BindWords: true } && saved.NonbreakingWords.SequenceEqual( new[] { "u" } ) );
        studio.CloseTestSession();
    }

    private void CheckAuthorCharacters( string view )
    {
        var studio = OpenRevision( TypographyBook() );
        Execute( studio, view );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        foreach ( var ( command, character ) in new[] { ( "insert-nbsp", '\u00A0' ), ( "insert-soft-hyphen", '\u00AD' ) } )
        {
            // #646 extends 91c24a2b. SourceStructure.PhrasingParent requires a single caret. Keep the range available to change case instead.
            var start = view == "view-code" ? 0 : 1;
            SelectCharacterText( studio, view, "type", "Reč", start, start + 3 );
            Check( studio.CommandUnavailable( command ) == TypographyErrors.PlaceCaretForAuthorCharacter );
            Check( studio.CommandUnavailable( "case-upper" ) is null );
            Execute( studio, command );
            Check( buffer.Draft == source && !buffer.Modified );
            SelectCharacterText( studio, view, "type", "Reč", start + 1, start + 1 );
            Check( studio.CommandUnavailable( command ) is null );
            Check( studio.CommandUnavailable( "change-case" ) == FormattingText.SelectTextForInlineFormatting );
            Execute( studio, command );
            Check( GuiListElement( XDocument.Parse( buffer.Draft ), "type" ).Value.StartsWith( "\"R" + character + "eč\"", StringComparison.Ordinal ),
                "An explicit author character was inserted away from the active caret: " + studio.GlobalStatus.Text );
            if ( view == "view-design" )
            {
                var block = studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "type" } ).Value;
                var paragraph = ( EditableDesignParagraph ) block;
                Check( paragraph.Editor is { IsKeyboardFocusWithin: true, CaretIndex: 3 } );
            }
            Execute( studio, "undo" );
            Check( buffer.Draft == source );
        }
        studio.CloseTestSession();
    }

    private static TypographyPreview TypographyPreviewFor( TypographyDialogRequest request ) => SourceTypography.Preview(
        request.Source,
        request.Anchor,
        request.Active,
        new()
        {
            Scope = TypographyScope.CurrentHtml,
            Language = "sr-Latn",
            SmartQuotes = true,
            BindWords = true,
            NonbreakingWords = [ "u" ],
            RemoveSoftHyphens = true
        } );

    private Book TypographyBook()
    {
        var book = LinkBook();
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Typography</title></head><body>" +
            "<p id='type' lang='sr-Latn'>\"Reč\" u <em id='mark'>gradu</em> po&#xAD;red</p><p id='outside' lang='en'>\"Word\"</p></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        return book;
    }
}
