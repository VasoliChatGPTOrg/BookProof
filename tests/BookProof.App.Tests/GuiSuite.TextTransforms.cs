using System.Xml.Linq;

internal sealed partial class GuiSuite
{
    private void TextTransforms()
    {
        Test( "Case preview converts German sharp S with backward selection and one Undo",
            () =>
        {
            const string html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Case</title></head><body><p lang='de'><em>Stra</em>ße</p></body></html>";
            CheckTextTransform( html, "Stra", "ße", "case-upper", "STRASSE" );
        } );
        Test( "Unicode normalization previews selected author text and removes no markup",
            () =>
        {
            const string html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Unicode</title></head><body><p>c\u030cita</p></body></html>";
            CheckTextTransform( html, "c\u030c", "ita", "cleanup-unicode", "čita" );
        } );
        Test( "Ligature preview converts only the selected occurrence and preserves discretionary characters",
            () =>
        {
            const string html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Ligatures</title></head><body><p>ﬀ <em>ﬁ</em> co\u00adpy</p></body></html>";
            CheckTextTransform( html, "ﬀ", "ﬁ", "expand-ligatures", "ﬀ fi co\u00adpy", skipFirst: true );
        } );
        Test( "Whitespace preview collapses selected Unicode spaces and retains nonbreaking spacing",
            () =>
        {
            const string html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Whitespace</title></head><body><p>Keep together  now</p></body></html>";
            CheckTextTransform( html, "Keep", "now", "cleanup-whitespace", "Keep together now" );
        } );
        Test( "Mixed script suggestions navigate to the original word without editing it", NavigateMixedScript );
        Test( "Dismissing one repeated passage leaves the other finding and the draft intact", DismissRepeatedPassage );
        Test( "Language inventory opens the selected content range without editing the book", NavigateLanguageRange );
        Test( "Confusable preview changes the approved Cyrillic lookalike and leaves the rejected one",
            () =>
        {
            const string html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Confusables</title></head><body><p lang='en'>pаssage tеxt</p></body></html>";
            CheckTextTransform( html, "pаssage", "tеxt", "cleanup-confusables", "pаssage text", skipFirst: true );
        } );
    }

    private void CheckTextTransform( string html, string start, string end, string command, string expected, bool skipFirst = false )
    {
        var studio = OpenRevisionSource( html );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", start, 0 );
        var before = code.Text;
        new SourceSelection( before.IndexOf( end, StringComparison.Ordinal ) + end.Length, code.CaretOffset ).Restore( code, true );
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => studio.OwnedWindows.OfType<TextTransformDialog>().Any() || operation.IsCompleted );
        var dialog = studio.OwnedWindows.OfType<TextTransformDialog>().Single();
        Check( code.Text == before );
        if ( skipFirst )
        {
            var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
            Check( list.SelectedItems?.Count == 2 );
            list.SelectedItems!.Remove( list.Items[ 0 ] );
        }
        InvokeTextDialogButton( dialog, UiText.Apply, operation );
        Check( XDocument.Parse( code.Text ).Descendants().First( element => element.Name.LocalName == "p" ).Value == expected );
        Execute( studio, "undo" );
        Check( code.Text == before );
        studio.CloseTestSession();
    }

    private void NavigateLanguageRange()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Languages</title></head><body><p lang='sr-Latn'>Jedan</p><p lang='de'>Deutsch</p></body></html>";
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Jedan", 0 );
        var original = code.Text;
        var ( dialog, command ) = OpenTextDialog<LanguageInventoryDialog>( studio, "book-languages" );
        var languages = dialog.GetVisualDescendants().OfType<ComboBox>().Single();
        languages.SelectedItem = languages.Items.OfType<ViewChoice<ContentLanguageUse[]>>().Single( group => group.Value[ 0 ].Language == "de" );
        InvokeTextDialogButton( dialog, UiText.StyleUsageGoTo, command );
        var active = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( active.CaretOffset == original.IndexOf( "Deutsch", StringComparison.Ordinal ) && active.Text == original && !studio.Session.HasDrafts );
        studio.CloseTestSession();
    }

    private void DismissRepeatedPassage()
    {
        const string paragraph = "<p>An adjacent duplicate passage</p>";
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Repeat</title></head><body>" + paragraph + paragraph + paragraph + "</body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "adjacent", 0 );
        var source = code.Text;
        var ( dialog, command ) = OpenTextDialog<RepeatedTextDialog>( studio, "cleanup-repeated" );
        var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
        Check( list.ItemCount == 2 );
        dialog.GetVisualDescendants().OfType<Button>().Single( button => button.Name == "RepeatedDismiss" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Check( list.ItemCount == 1 && code.Text == source );
        dialog.Close();
        Pump( command );
        Check( !studio.Session.HasDrafts );
        studio.CloseTestSession();
    }

    private void NavigateMixedScript()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Scripts</title></head><body><p lang='en'>Before pаssage</p></body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Before", 0 );
        var expected = code.Text.IndexOf( "pаssage", StringComparison.Ordinal );
        var ( dialog, operation ) = OpenTextDialog<ScriptFindingsDialog>( studio, "cleanup-mixed" );
        var finding = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ScriptFinding>>().Single().Value;
        Check( finding.Suggestion == "passage" );
        InvokeTextDialogButton( dialog, UiText.StyleUsageGoTo, operation );
        Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == expected && !studio.Session.HasDrafts );
        studio.CloseTestSession();
    }

    private ( T Dialog, Task Operation ) OpenTextDialog<T>( StudioWindow studio, string command ) where T : Window
    {
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => studio.OwnedWindows.OfType<T>().Any() || operation.IsCompleted );
        return ( studio.OwnedWindows.OfType<T>().Single(), operation );
    }

    private static void InvokeTextDialogButton( Window dialog, string label, Task operation )
    {
        dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, label ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( operation );
    }
}
