using System.Xml.Linq;
using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing.Tests;

// #650 and #667. Preserve the original CoreSuite.PasteEditing cases and assertions with their owner.
internal sealed partial class SourceEditingSuite
{
    private async Task PasteEditing()
    {
        // Issue #22 (EDIT-11): paste sanitizes clipboard content without executing it; this protects semantic
        // formatting and safe links while scripts, objects, events, CSS and imported IDs are discarded.
        await Test( "Clipboard HTML keeps semantic formatting and safe links while discarding scripts objects events CSS and imported IDs",
            () =>
            {
                const string html = "Version:1.0\r\n<html><body><!--StartFragment-->" +
                                    "<p id='copied' onclick='run()'><b style='color:red'>Bold</b> <i>italic</i> <a href='https://example.org/?a=1&amp;b=2' onmouseover='run()'>safe</a>" +
                                    "<a href='javascript:run()'>unsafe</a><a href='file:///tmp/book'>file</a><a href='#copied'>local</a><img src='https://example.org/image' alt='image text'/></p>" +
                                    "<script>executable</script><style>css text</style><iframe src='https://example.org/'>frame text</iframe><object>object text</object>" +
                                    "<!--EndFragment--></body></html>";
                var sanitized = ClipboardSanitizer.Prepare( new( "native text", html ), PasteMode.SupportedFormatting, new() );
                var xml = PasteXml( sanitized.Xhtml );
                Check( sanitized.HasFormatting && sanitized.Text.Contains( "Bold italic", StringComparison.Ordinal ) );
                Check( xml.Descendants().Single( element => element.Name.LocalName == "b" ).Value == "Bold" );
                Check( xml.Descendants().Single( element => element.Name.LocalName == "i" ).Value == "italic" );
                var links = xml.Descendants().Where( element => element.Name.LocalName == "a" ).ToArray();
                Check( links.Length == 1 && links[ 0 ].Attribute( "href" )?.Value == "https://example.org/?a=1&b=2" );
                Check( xml.Descendants().Attributes().All( attribute => attribute.IsNamespaceDeclaration || attribute.Name.LocalName == "href" ) );
                Check( !sanitized.Text.Contains( "executable", StringComparison.Ordinal ) && !sanitized.Text.Contains( "css text", StringComparison.Ordinal ) );
                Check( !sanitized.Text.Contains( "frame text", StringComparison.Ordinal ) && !sanitized.Text.Contains( "object text", StringComparison.Ordinal ) );
                Check( sanitized.Text.Contains( "image text", StringComparison.Ordinal ) && !sanitized.Text.Contains( "Version:", StringComparison.Ordinal ) );
                var fallback = ClipboardSanitizer.Prepare( new( "literal fallback", "<script>run()</script>" ), PasteMode.SupportedFormatting, new() );
                Check( fallback is { Text: "literal fallback", HasFormatting: false } );
                return Task.CompletedTask;
            } );

        await Test( "Plain and target-style paste use native clipboard text with XML escaping Unicode and explicit line breaks",
            () =>
            {
                foreach ( var mode in new[] { PasteMode.PlainText, PasteMode.MatchTargetStyle } )
                {
                    var sanitized = ClipboardSanitizer.Prepare( new( "<literal> & č😀\r\nnext", "<strong>different HTML</strong>" ), mode, new() );
                    var xml = PasteXml( sanitized.Xhtml );
                    Check( sanitized is { Text: "<literal> & č😀\nnext", HasFormatting: false } );
                    Check( xml.Descendants().Single().Name.LocalName == "br" && xml.Value == "<literal> & č😀next" );
                    Check( sanitized.Xhtml.Contains( "&lt;literal&gt;", StringComparison.Ordinal ) && sanitized.Xhtml.Contains( "&amp;", StringComparison.Ordinal ) );
                }
                return Task.CompletedTask;
            } );

        await Test( "Paste modes distinguish paragraph defaults supported clipboard emphasis and existing target inline styles without duplicating IDs",
            () =>
            {
                var source = XhtmlSource( "<p id='paragraph'>A<strong id='keep' class='author'>Bold</strong>Z</p>" );
                var caret = source.IndexOf( "Bold", StringComparison.Ordinal ) + 2;
                foreach ( var mode in Enum.GetValues<PasteMode>() )
                {
                    var result = SourcePaste.Apply( source, caret, caret, new( "NEW", "<em id='copied'>NEW</em>" ), mode, new() );
                    var xml = XDocument.Parse( result.Text );
                    var paragraph = ListElement( xml, "paragraph" );
                    Check( paragraph.Value == "ABoNEWldZ" && result.Anchor == result.Active );
                    Check( xml.Descendants().Count( element => ( string? ) element.Attribute( "id" ) == "keep" ) == 1 );
                    Check( xml.Descendants().Attributes( "id" ).All( attribute => attribute.Value != "copied" ) );
                    switch ( mode )
                    {
                        case PasteMode.MatchTargetStyle:
                            Check( ListElement( xml, "keep" ).Value == "BoNEWld" && paragraph.Elements().Count() == 1 );
                            break;
                        case PasteMode.SupportedFormatting:
                            Check( paragraph.Elements().Single( element => element.Name.LocalName == "em" ).Value == "NEW" );
                            break;
                        case PasteMode.PlainText:
                        default:
                            Check( paragraph.Nodes().OfType<XText>().Any( node => node.Value.Contains( "NEW", StringComparison.Ordinal ) ) );
                            break;
                    }
                }
                return Task.CompletedTask;
            } );

        await Test( "Reverse selections across partial inline owners retain surviving IDs markup and unrelated source while sharing draft Undo and export",
            async () =>
            {
                var session = await SourceSession();
                var source = XhtmlSource( "<p id='target'>Al<strong id='one'>pha</strong>be<em id='two'>ta</em>end</p><!-- exact --><p id='outside'>Untouched</p>" );
                await session.Project.After!.ReplaceDocumentSourceAsync( "book.xhtml", source );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                session.UpdateDraft( other, "<html" );
                var start = source.IndexOf( "pha", StringComparison.Ordinal ) + 1;
                var end = source.IndexOf( ">ta<", StringComparison.Ordinal ) + 2;
                var result = SourcePaste.Apply( source, end, start, new( "NEW", null ), PasteMode.PlainText, new() );
                var xml = XDocument.Parse( result.Text );
                Check( ListElement( xml, "target" ).Value == "AlpNEWaend" );
                Check( ListElement( xml, "one" ).Value == "p" && ListElement( xml, "two" ).Value == "a" );
                Check( result.Text.EndsWith( "<!-- exact --><p id='outside'>Untouched</p></body></html>", StringComparison.Ordinal ) );
                session.UpdateDraft( buffer, result.Text );
                Check( session.UndoDraft( buffer ) && buffer.Draft == source && other.Draft == "<html" );
                Check( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
                session.UpdateDraft( other, other.Baseline );
                await session.ApplyDraftsAsync();
                var reloaded = await Book.LoadBytesAsync( "paste.epub", await session.Project.After!.ExportBytesAsync() );
                Check( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
            } );

        await Test( "Paste refuses partial entities protected semantics complete ID owners incompatible ranges invalid characters and excessive clipboard markup",
            () =>
            {
                var source = NoteSource( "<p>A&amp;B<span id='page' role='doc-pagebreak' aria-label='1'></span><strong id='keep'>word</strong><a role='doc-noteref' href='#note'>1</a></p><aside id='note' role='doc-footnote'>Note</aside>" );
                var content = new ClipboardContent( "NEW", null );
                var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
                SourceRejected( () => SourcePaste.Apply( source, entity, entity, content, PasteMode.PlainText, new() ) );
                var start = source.IndexOf( "<strong", StringComparison.Ordinal );
                var end = source.IndexOf( "</strong>", StringComparison.Ordinal ) + "</strong>".Length;
                SourceRejected( () => SourcePaste.Apply( source, start, end, content, PasteMode.PlainText, new() ) );
                var reference = source.IndexOf( ">1</a>", StringComparison.Ordinal ) + 1;
                SourceRejected( () => SourcePaste.Apply( source, reference, reference, content, PasteMode.PlainText, new() ) );
                SourceRejected( () => SourcePaste.Apply( source, 0, 0, content, PasteMode.PlainText, new() ) );
                SourceRejected( () => ClipboardSanitizer.Prepare( new( "\0", null ), PasteMode.PlainText, new() ) );
                SourceRejected( () => ClipboardSanitizer.Prepare( new( new string( 'x', ClipboardSanitizer.MaximumCharacters + 1 ), null ), PasteMode.PlainText, new() ) );
                SourceRejected( () => ClipboardSanitizer.Prepare( new( null, "<script>run()</script>" ), PasteMode.SupportedFormatting, new() ) );
                SourceRejected( () => ClipboardSanitizer.Prepare( new( "a\nb", null ), PasteMode.PlainText, new()
                {
                    AllowedElements = ValidationProfile.Set( [] )
                } ) );
                return Task.CompletedTask;
            } );
    }

    private static XElement PasteXml( string fragment ) => XElement.Parse( "<span xmlns='http://www.w3.org/1999/xhtml'>" + fragment + "</span>" );
}
