using Vipl.BookProof.Modules;
using System.Xml.Linq;
using Vipl.BookProof.BlockEditing;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

// #650 and #667. Preserve the original CoreSuite.PasteEditing cases and assertions with their owner.
public sealed partial class SourceEditingSuite
{
    // #654 and #22. A delayed table preview must not open over, or insert into, a later selection.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task RetiresTablePasteWhenSelectionChanges( bool duringRead )
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        session.Workspace.Editor = EditorView.Design;
        var view = session.Workspace.ViewFor( buffer.Side, Path );
        view.Position = new( buffer.Side, Path, TextOffset: 1 );
        var host = new SelectionHost( session );
        using SourceCommandWorkflows commands = new();
        using LatestOperation transforms = new();
        SourceContentEdits edits = new( host, commands, transforms );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var prompted = false;
        SourcePasteCommands paste = new( edits, Read, _ => throw new InvalidOperationException(),
            _ => false, () => false, _ => throw new InvalidOperationException(), host.Report, key => key );
        paste.Register( router, () => null, ( item, _ ) => item.Text!, Preview,
            ( _, _, _, _, _, _, _ ) => throw new InvalidOperationException(), () => "updated" );
        await router.ExecuteAsync( "table-from-clipboard" );
        Assert.Equal( !duringRead, prompted );
        Assert.Equal( duringRead ? null : "PasteContextChanged", host.Status );
        Assert.False( buffer.Modified );

        Task<ClipboardContent> Read( CancellationToken token )
        {
            if ( duringRead )
            {
                Move();
            }
            return Task.FromResult( new ClipboardContent( "A\tB", null ) );
        }

        Task<bool?> Preview( string table )
        {
            Assert.Equal( "A\tB", table );
            prompted = true;
            Move();
            return Task.FromResult<bool?>( true );
        }

        void Move() => view.Position = new( buffer.Side, Path, TextOffset: 2 );
    }

    // Issue #22 (EDIT-11): paste sanitizes clipboard content without executing it; this protects semantic
    // formatting and safe links while scripts, objects, events, CSS and imported IDs are discarded.
    [ Fact( DisplayName = "Clipboard HTML keeps semantic formatting and safe links while discarding scripts objects events CSS and imported IDs" ) ]
    public void SanitizesClipboardHtml()
    {
        const string html = "Version:1.0\r\n<html><body><!--StartFragment-->" + "<p id='copied' onclick='run()'><b style='color:red'>Bold</b> <i>italic</i> <a href='https://example.org/?a=1&amp;b=2' onmouseover='run()'>safe</a>" + "<a href='javascript:run()'>unsafe</a><a href='file:///tmp/book'>file</a><a href='#copied'>local</a><img src='https://example.org/image' alt='image text'/></p>" + "<script>executable</script><style>css text</style><iframe src='https://example.org/'>frame text</iframe><object>object text</object>" + "<!--EndFragment--></body></html>";
        var sanitized = ClipboardSanitizer.Prepare( new( "native text", html ), PasteMode.SupportedFormatting, new(), ct: TestContext.Current.CancellationToken );
        var xml = PasteXml( sanitized.Xhtml );
        Assert.True( sanitized.HasFormatting && sanitized.Text.Contains( "Bold italic", StringComparison.Ordinal ) );
        Assert.Equal( "Bold", xml.Descendants().Single( element => element.Name.LocalName == "b" ).Value );
        Assert.Equal( "italic", xml.Descendants().Single( element => element.Name.LocalName == "i" ).Value );
        var links = xml.Descendants().Where( element => element.Name.LocalName == "a" ).ToArray();
        Assert.True( links.Length == 1 && links[ 0 ].Attribute( "href" )?.Value == "https://example.org/?a=1&b=2" );
        Assert.True( xml.Descendants().Attributes().All( attribute => attribute.IsNamespaceDeclaration || attribute.Name.LocalName == "href" ) );
        Assert.True( !sanitized.Text.Contains( "executable", StringComparison.Ordinal ) && !sanitized.Text.Contains( "css text", StringComparison.Ordinal ) );
        Assert.True( !sanitized.Text.Contains( "frame text", StringComparison.Ordinal )
            && !sanitized.Text.Contains( "object text", StringComparison.Ordinal ) );
        Assert.True( sanitized.Text.Contains( "image text", StringComparison.Ordinal ) && !sanitized.Text.Contains( "Version:", StringComparison.Ordinal ) );
        var fallback = ClipboardSanitizer.Prepare( new( "literal fallback", "<script>run()</script>" ), PasteMode.SupportedFormatting, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( fallback is { Text: "literal fallback", HasFormatting: false } );
    }

    [ Fact( DisplayName = "Plain and target-style paste use native clipboard text with XML escaping Unicode and explicit line breaks" ) ]
    public void UsesNativeText()
    {
        foreach ( var mode in new[] { PasteMode.PlainText, PasteMode.MatchTargetStyle }

        )
        {
            var sanitized = ClipboardSanitizer.Prepare( new( "<literal> & č😀\r\nnext", "<strong>different HTML</strong>" ), mode, new(), ct: TestContext.Current.CancellationToken );
            var xml = PasteXml( sanitized.Xhtml );
            Assert.True( sanitized is { Text: "<literal> & č😀\nnext", HasFormatting: false } );
            Assert.True( xml.Descendants().Single().Name.LocalName == "br" && xml.Value == "<literal> & č😀next" );
            Assert.True( sanitized.Xhtml.Contains( "&lt;literal&gt;", StringComparison.Ordinal )
                && sanitized.Xhtml.Contains( "&amp;", StringComparison.Ordinal ) );
        }
    }

    [ Fact( DisplayName = "Paste modes distinguish paragraph defaults supported clipboard emphasis and existing target inline styles without duplicating IDs" ) ]
    public void AppliesPasteMode()
    {
        var source = XhtmlSource( "<p id='paragraph'>A<strong id='keep' class='author'>Bold</strong>Z</p>" );
        var caret = source.IndexOf( "Bold", StringComparison.Ordinal ) + 2;
        foreach ( var mode in Enum.GetValues<PasteMode>() )
        {
            var result = SourcePaste.Apply( source, caret, caret, new( "NEW", "<em id='copied'>NEW</em>" ), mode, new(), ct: TestContext.Current.CancellationToken );
            var xml = XDocument.Parse( result.Text );
            var paragraph = ListElement( xml, "paragraph" );
            Assert.True( paragraph.Value == "ABoNEWldZ" && result.Anchor == result.Active );
            Assert.Equal( 1, xml.Descendants().Count( element => ( string? ) element.Attribute( "id" ) == "keep" ) );
            Assert.True( xml.Descendants().Attributes( "id" ).All( attribute => attribute.Value != "copied" ) );
            switch ( mode )
            {
                case PasteMode.MatchTargetStyle:
                    Assert.True( ListElement( xml, "keep" ).Value == "BoNEWld" && paragraph.Elements().Count() == 1 );
                    break;
                case PasteMode.SupportedFormatting:
                    Assert.Equal( "NEW", paragraph.Elements().Single( element => element.Name.LocalName == "em" ).Value );
                    break;
                case PasteMode.PlainText:
                default:
                    Assert.Contains( paragraph.Nodes().OfType<XText>(), node => node.Value.Contains( "NEW", StringComparison.Ordinal ) );
                    break;
            }
        }
    }

    [ Fact( DisplayName = "Reverse selections across partial inline owners retain surviving IDs markup and unrelated source while sharing draft Undo and export" ) ]
    public async Task PreservesReverseRange()
    {
        var session = await SourceSession();
        var source = XhtmlSource( "<p id='target'>Al<strong id='one'>pha</strong>be<em id='two'>ta</em>end</p><!-- exact --><p id='outside'>Untouched</p>" );
        await session.Project.After!.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
        session.UpdateDraft( other, "<html" );
        var start = source.IndexOf( "pha", StringComparison.Ordinal ) + 1;
        var end = source.IndexOf( ">ta<", StringComparison.Ordinal ) + 2;
        var result = SourcePaste.Apply( source, end, start, new( "NEW", null ), PasteMode.PlainText, new(), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        Assert.Equal( "AlpNEWaend", ListElement( xml, "target" ).Value );
        Assert.True( ListElement( xml, "one" ).Value == "p" && ListElement( xml, "two" ).Value == "a" );
        Assert.EndsWith( "<!-- exact --><p id='outside'>Untouched</p></body></html>", result.Text, StringComparison.Ordinal );
        session.UpdateDraft( buffer, result.Text );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == source && other.Draft == "<html" );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
        session.UpdateDraft( other, other.Baseline );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await ReloadExportAsync( "paste.epub", session.Project.After!, TestContext.Current.CancellationToken );
        Assert.True( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
    }

    [ Fact( DisplayName = "Paste refuses partial entities protected semantics complete ID owners incompatible ranges invalid characters and excessive clipboard markup" ) ]
    public void RefusesUnsafePaste()
    {
        var source = NoteSource( "<p>A&amp;B<span id='page' role='doc-pagebreak' aria-label='1'></span><strong id='keep'>word</strong><a role='doc-noteref' href='#note'>1</a></p><aside id='note' role='doc-footnote'>Note</aside>" );
        var content = new ClipboardContent( "NEW", null );
        var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
        SourceRejected( () => SourcePaste.Apply( source, entity, entity, content, PasteMode.PlainText, new(), ct: TestContext.Current.CancellationToken ) );
        var start = source.IndexOf( "<strong", StringComparison.Ordinal );
        var end = source.IndexOf( "</strong>", StringComparison.Ordinal ) + "</strong>".Length;
        SourceRejected( () => SourcePaste.Apply( source, start, end, content, PasteMode.PlainText, new(), ct: TestContext.Current.CancellationToken ) );
        var reference = source.IndexOf( ">1</a>", StringComparison.Ordinal ) + 1;
        SourceRejected( () => SourcePaste.Apply( source, reference, reference, content, PasteMode.PlainText, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourcePaste.Apply( source, 0, 0, content, PasteMode.PlainText, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => ClipboardSanitizer.Prepare( new( "\0", null ), PasteMode.PlainText, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => ClipboardSanitizer.Prepare( new( new string( 'x', ClipboardSanitizer.MaximumCharacters + 1 ), null ), PasteMode.PlainText, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => ClipboardSanitizer.Prepare( new( null, "<script>run()</script>" ), PasteMode.SupportedFormatting, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => ClipboardSanitizer.Prepare( new( "a\nb", null ), PasteMode.PlainText, new()
        {
            AllowedElements = ValidationProfile.Set( [] )
        }, ct: TestContext.Current.CancellationToken ) );
    }

    private static XElement PasteXml( string fragment ) => XElement.Parse( "<span xmlns='http://www.w3.org/1999/xhtml'>" + fragment + "</span>" );
}
