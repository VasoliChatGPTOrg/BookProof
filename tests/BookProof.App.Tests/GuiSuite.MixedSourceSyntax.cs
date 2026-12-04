using AvaloniaEdit.Highlighting;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void MixedSourceSyntax()
    {
        Test( "Code and Split render mixed XHTML and CSS with the native theme palette",
            () =>
        {
            const string source = """
                <html xmlns="http://www.w3.org/1999/xhtml" xmlns:x="urn:fixture">
                <head><title>Source colors</title>
                <style type="text/css"><![CDATA[
                /* embedded comment */
                .lead { --space: 2rem; margin: calc(1em + var(--space)); }
                ]]></style></head>
                <body><p x:role="demo" style='padding: 12px; content: &quot;chapter&quot;'>Proof &amp; page</p>
                </body></html>
                """;
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Text = source;
            foreach ( var theme in new[] { "light", "dark", "system" } )
            {
                Pump( studio.ExecuteAsync( "theme-" + theme ) );
                studio.UpdateLayout();
                CheckMixedTokens( editor );
                if ( theme != "system" )
                {
                    SaveCapture( studio, $"mixed-source-{theme}.png" );
                }
            }

            Execute( studio, "view-split" );
            var split = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( split.Text == source );
            CheckMixedTokens( split );

            const int longDocumentLines = 1500;
            split.Text = source.Replace( "</body>",
                string.Concat( Enumerable.Repeat( "<p>Proof line.</p>\n", longDocumentLines ) ) + "</body>" );
            split.Text = split.Text.Replace( "margin: calc(1em + var(--space)); }", "margin: calc(" );
            CheckSourceToken( split, "Proof &amp;", "Entity", "Proof ".Length );
            CheckSourceToken( split, "</body>", "XmlTag" );
            Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Error is null );
            studio.CloseTestSession();
        } );

        Test( "Resource grammar recognizes EPUB XML media types and leaves plain text plain",
            () =>
        {
            foreach ( var mediaType in new[]
            {
                "application/oebps-package+xml", "application/x-dtbncx+xml", "image/svg+xml", "application/xml", "text/xml"
            } )
            {
                Check( SourceSyntax.GrammarFor( new( "resource", ResourceGroup.Other, mediaType, 0, null, true, false ) ) == SourceGrammar.Xml, mediaType );
            }
            Check( SourceSyntax.GrammarFor( new( "notes.txt", ResourceGroup.Other, "text/plain", 0, null, true, false ) ) == SourceGrammar.PlainText );
        } );
    }

    private static void CheckMixedTokens( NativeCodeEditor editor )
    {
        CheckSourceToken( editor, "embedded comment", "Comment" );
        CheckSourceToken( editor, ".lead", "Class" );
        CheckSourceToken( editor, "--space:", "Property" );
        CheckSourceToken( editor, "2rem", "CssDimension" );
        CheckSourceToken( editor, "calc(", "CssFunction" );
        CheckSourceToken( editor, "x:role", "Namespace" );
        CheckSourceToken( editor, "role=", "AttributeName" );
        CheckSourceToken( editor, "12px", "CssDimension" );
        CheckSourceToken( editor, "&quot;", "Entity" );
    }

    private static void CheckSourceToken( NativeCodeEditor editor, string text, string role, int within = 0 )
    {
        var start = editor.Text.IndexOf( text, StringComparison.Ordinal );
        Check( start >= 0, text );
        var offset = start + within;
        var line = editor.Document.GetLineByOffset( offset );
        var source = editor.TextArea.TextView.GetService( typeof( IHighlighter ) ) as IHighlighter;
        Check( source is not null, "The rendered native editor has no highlighter" );
        var token = source!.HighlightLine( line.LineNumber ).Sections.LastOrDefault( section => section.Offset <= offset && section.Offset + section.Length > offset );
        Check( token is not null && token.Color.Name == role &&
            token.Color.Foreground!.GetColor( null ) == editor.SyntaxHighlighting.GetNamedColor( role ).Foreground!.GetColor( null ),
            $"Expected {role} at {text}, found {token?.Color.Name}" );
    }
}
