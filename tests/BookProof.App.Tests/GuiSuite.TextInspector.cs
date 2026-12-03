namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void TextInspectorChecks()
    {
        Test( "The Inspector aligns and retags the selected paragraph, shows its inherited language with the command that changes it, and offers the selected text's font",
            () =>
        {
            var book = Sample( "revision.epub" );
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr' xml:lang='sr'><head><title>Inspector</title></head><body><p id='a'>Prvi pasus</p><p id='b' lang='la' xml:lang='la'>Sapere <em>aude</em></p></body></html>";
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
            var studio = OpenRevision( book );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 0 );
            Dispatcher.UIThread.RunJobs();
            var language = Find<TextBlock>( studio, "StudioParagraphLanguage" );
            var tags = Find<ComboBox>( studio, "StudioParagraphTagChoice" );
            Check( language.Text == "sr" && Equals( tags.SelectedItem, "p" ) && tags.IsEnabled && studio.Commands[ "element-language" ].Any( control => control is Button ),
                "The Inspector did not show the inherited language, the tag or the language command" );
            Check( Find<ComboBox>( studio, "StudioInspectorFontFamily" ).ItemCount == Find<ComboBox>( studio, "StudioFontFamily" ).ItemCount,
                "The Inspector font choice did not offer the ribbon's families" );

            Execute( studio, "align-center" );
            Dispatcher.UIThread.RunJobs();
            var written = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var centered = GuiListElement( System.Xml.Linq.XDocument.Parse( written ), "a" );
            var classes = centered.Attribute( "class" )!.Value;
            Check( classes.Split( ' ' ).All( token => token.StartsWith( "bp-d-", StringComparison.Ordinal ) ) && Find<TextBlock>( studio, "StudioParagraphAlignment" ).Text == "center",
                "The paragraph was not centered with a managed class: " + written );

            tags.SelectedItem = "h2";
            Pump( studio.CommandTask );
            Dispatcher.UIThread.RunJobs();
            written = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var heading = GuiListElement( System.Xml.Linq.XDocument.Parse( written ), "a" );
            Check( heading.Name.LocalName == "h2" && heading.Attribute( "class" )?.Value == classes && heading.Value == "Prvi pasus" && Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "h2",
                "The paragraph was not retagged with its attributes: " + written );

            studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), 1 );
            Dispatcher.UIThread.RunJobs();
            Check( language.Text == "la", "The paragraph's own language was not shown: " + language.Text );
            Execute( studio, "undo", "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source, "Undo did not restore the paragraph" );
            studio.CloseTestSession();
        } );
    }
}
