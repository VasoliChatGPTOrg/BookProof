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
    }

    private void CheckTextTransform( string html, string start, string end, string command, string expected )
    {
        var studio = OpenRevisionSource( html );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", start, 0 );
        var before = code.Text;
        new SourceSelection( before.IndexOf( end, StringComparison.Ordinal ) + end.Length, code.CaretOffset ).Restore( code, true );
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => studio.OwnedWindows.OfType<TextTransformDialog>().Any() || operation.IsCompleted );
        var dialog = studio.OwnedWindows.OfType<TextTransformDialog>().Single();
        Check( code.Text == before );
        dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.Apply ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( operation );
        Check( XDocument.Parse( code.Text ).Descendants().First( element => element.Name.LocalName == "p" ).Value == expected );
        Execute( studio, "undo" );
        Check( code.Text == before );
        studio.CloseTestSession();
    }
}
