using System.Xml.Linq;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Markup;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.LinkEditing cases and assertions with their owner.
public sealed partial class RichContentSuite
{
    [ Fact( DisplayName = "Link insertion preserves selected inline markup reversed ranges entities and exact surrounding source" ) ]
    public async Task LinkInsertion()
    {
        var session = await SourceSession();
        var targets = LinkTargets.Capture( session );
        var source = XhtmlSource( "<p id='a'>Before Alpha <em id='word'>č&amp;😀</em> after</p><p id='target' class='author'>Unchanged</p>" );
        var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
        var end = source.IndexOf( " after", StringComparison.Ordinal );
        var result = SourceLinks.Apply( source, end, start, new( "#target" ), session.Project.Profile, targets, "book.xhtml", ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        var link = xml.Descendants().Single( element => element.Name.LocalName == "a" );
        Assert.True( link.Attribute( "href" )?.Value == "#target" && link.Value == "Alpha č&😀" );
        Assert.True( link.Descendants().Single().Name.LocalName == "em" && link.Descendants().Single().Attribute( "id" )?.Value == "word" );
        Assert.True( result.Text.StartsWith( source[ .. start ], StringComparison.Ordinal )
            && result.Text.EndsWith( source[ end .. ], StringComparison.Ordinal ) );
        Assert.True( result.Anchor > result.Active && result.Text[ result.Active .. result.Anchor ] == source[ start .. end ] );
        Assert.True( SourceLinks.Describe( result.Text, result.Active, result.Active, ct: TestContext.Current.CancellationToken ).Href == "#target" );
    }

    [ Fact( DisplayName = "Editing and removing links retain author IDs classes languages inline nodes and unrelated source" ) ]
    public async Task LinkRemoval()
    {
        var session = await SourceSession();
        var targets = LinkTargets.Capture( session );
        var source = XhtmlSource( "<p><a id='author' class='reference' lang='sr' href='#target'><strong id='mark'>Word</strong></a> exact <a href='#target'>plain</a></p>" );
        var caret = source.IndexOf( "Word", StringComparison.Ordinal ) + 2;
        var changed = SourceLinks.Apply( source, caret, caret, new( "https://example.com/?a=1&b=2" ), session.Project.Profile, targets, "book.xhtml", ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( changed.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "author" ).Attribute( "href" )?.Value == "https://example.com/?a=1&b=2" );
        Assert.Contains( " exact <a href='#target'>plain</a>", changed.Text, StringComparison.Ordinal );
        var blocked = session.Project.Profile with
        {
            AllowedElements = ValidationProfile.Set( [] )
        };
        var removed = SourceLinks.Apply( changed.Text, changed.Anchor, changed.Active, new( "", Remove: true ), blocked, targets, "book.xhtml", ct: TestContext.Current.CancellationToken );
        xml = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
        var owner = ListElement( xml, "author" );
        Assert.True( owner.Name.LocalName == "span" && owner.Attribute( "href" ) is null );
        Assert.True( owner.Attribute( "class" )?.Value == "reference" && owner.Attribute( "lang" )?.Value == "sr" );
        Assert.True( ListElement( xml, "mark" ).Name.LocalName == "strong" && ListElement( xml, "mark" ).Value == "Word" );
        var plain = removed.Text.IndexOf( "plain", StringComparison.Ordinal );
        var unwrapped = SourceLinks.Apply( removed.Text, plain, plain, new( "", Remove: true ), blocked, targets, "book.xhtml", ct: TestContext.Current.CancellationToken );
        Assert.Contains( " exact plain</p>", unwrapped.Text, StringComparison.Ordinal );
    }

    [ Fact( DisplayName = "Internal link targets use immutable current drafts with unique escaped IDs and reject missing ambiguous invalid and escaping references" ) ]
    public async Task InternalTargets()
    {
        var session = await SourceSession();
        var draft = session.Open( BookSide.Revision, "chapters/next.xhtml" );
        session.UpdateDraft( draft, XhtmlSource( "<p id='ново'>Draft</p><p id='duplicate'>One</p><p id='duplicate'>Two</p>" ) );
        var targets = LinkTargets.Capture( session );
        var reference = "chapters/next.xhtml#" + Uri.EscapeDataString( "ново" );
        Assert.Contains( reference, targets.Suggestions( "book.xhtml", ct: TestContext.Current.CancellationToken ) );
        Assert.True( !targets.Suggestions( "book.xhtml", ct: TestContext.Current.CancellationToken ).Any( item => item.EndsWith( "#duplicate", StringComparison.Ordinal ) ) );
        targets.Validate( "book.xhtml", reference, ct: TestContext.Current.CancellationToken );
        targets.Validate( "book.xhtml", "chapters/next.xhtml", ct: TestContext.Current.CancellationToken );
        foreach ( var invalid in new[]
        {
            "#missing",
            "missing.xhtml",
            "chapters/next.xhtml#duplicate",
            "../../escape.xhtml",
            "#target\n"
        }

        )
        {
            SourceRejected( () => targets.Validate( "book.xhtml", invalid, ct: TestContext.Current.CancellationToken ) );
        }

        session.UpdateDraft( draft, "<html" );
        targets.Validate( "book.xhtml", reference, ct: TestContext.Current.CancellationToken );
        var newer = LinkTargets.Capture( session );
        Assert.True( !newer.Suggestions( "book.xhtml", ct: TestContext.Current.CancellationToken ).Contains( reference ) );
        SourceRejected( () => newer.Validate( "book.xhtml", reference, ct: TestContext.Current.CancellationToken ) );
    }

    [ Fact( DisplayName = "Active profiles and URI policy block executable URLs without preventing removal of existing unsafe links" ) ]
    public async Task LinkPolicies()
    {
        var session = await SourceSession();
        var targets = LinkTargets.Capture( session );
        foreach ( var safe in new[]
        {
            "https://example.com/a",
            "http://example.com/",
            "mailto:reader@example.com",
            "tel:+381111234"
        }

        )
        {
            targets.Validate( "book.xhtml", safe, ct: TestContext.Current.CancellationToken );
        }

        foreach ( var unsafeReference in new[]
        {
            "javascript:alert(1)",
            "JaVa\nScript:alert(1)",
            "vbscript:run",
            "data:text/html,test",
            "file:///tmp/test",
            "custom:run",
            "//example.com/a",
            " https://example.com/"
        }

        )
        {
            SourceRejected( () => targets.Validate( "book.xhtml", unsafeReference, ct: TestContext.Current.CancellationToken ) );
        }

        Assert.True( LinkUris.IsExecutable( "JaVa\nScript:alert(1)" ) && LinkUris.IsExecutable( " vbscript:run" ) );
        var source = XhtmlSource( "<p>Alpha <a href='javascript:run'>unsafe</a></p>" );
        var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
        foreach ( var profile in new[]
        {
            session.Project.Profile with
            {
                AllowedElements = ValidationProfile.Set( [] )
            },
            session.Project.Profile with
            {
                AllowedAttributes = ValidationProfile.Set( [] )
            }
        }

        )
        {
            SourceRejected( () => SourceLinks.Apply( source, start, start + 5, new( "#target" ), profile, targets, "book.xhtml", ct: TestContext.Current.CancellationToken ) );
        }

        var caret = source.IndexOf( "unsafe", StringComparison.Ordinal );
        var result = SourceLinks.Apply( source, caret, caret, new( "", Remove: true ), session.Project.Profile, targets, "book.xhtml", ct: TestContext.Current.CancellationToken );
        Assert.Contains( "Alpha unsafe</p>", result.Text, StringComparison.Ordinal );
    }

    [ Fact( DisplayName = "Link structure rejects partial markup nested anchors and base URIs while preserving prefixed XHTML" ) ]
    public async Task PartialMarkup()
    {
        var session = await SourceSession();
        var targets = LinkTargets.Capture( session );
        foreach ( var ( body, first, last ) in new[]
        {
            ( "<p>Alpha <em>Beta</em></p>", "Alpha", "Beta" ),
            ( "<p>Alpha <a href='#target'>Beta</a> Gamma</p>", "Alpha", " Gamma" ),
            ( "<p xml:base='other/'>Alpha</p>", "Alpha", "Alpha" )
        }

        )
        {
            var source = XhtmlSource( body + "<p id='target'>Target</p>" );
            var start = source.IndexOf( first, StringComparison.Ordinal );
            var end = source.IndexOf( last, StringComparison.Ordinal ) + last.Length;
            SourceRejected( () => SourceLinks.Apply( source, start, end, new( "#target" ), session.Project.Profile, targets, "book.xhtml", ct: TestContext.Current.CancellationToken ) );
        }

        const string prefixed = "<x:html xmlns:x='http://www.w3.org/1999/xhtml'><x:head><x:title>Test</x:title></x:head><x:body><x:p id='target'>Alpha</x:p></x:body></x:html>";
        var offset = prefixed.IndexOf( "Alpha", StringComparison.Ordinal );
        var linked = SourceLinks.Apply( prefixed, offset, offset + 5, new( "#target" ), session.Project.Profile, targets, "book.xhtml", ct: TestContext.Current.CancellationToken );
        var anchor = XDocument.Parse( linked.Text ).Descendants().Single( element => element.Name.LocalName == "a" );
        Assert.True( anchor.Name.NamespaceName == XmlNamespaces.Xhtml && anchor.Value == "Alpha" );
    }

    [ Fact( DisplayName = "Link edits share draft history and export valid XHTML while Original and unrelated resources retain their bytes" ) ]
    public async Task LinkHistory()
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
        var original = await LoadSourceSample( "original.html" );
        session.SetBook( BookSide.Original, original );
        var originalBytes = original.OriginalContent;
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
        var result = SourceLinks.Apply( source, start, start + 5, new( "#target" ), session.Project.Profile, LinkTargets.Capture( session ), buffer.Path, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        Assert.True( buffer.Error is null && book.GetDocumentSource( buffer.Path ) == source );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == source );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "links.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( reloaded.GetDocumentSource( buffer.Path ) );
        Assert.True( xml.Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value == "#target" );
        Assert.True( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
        Assert.True( original.OriginalContent == originalBytes && ReferenceEquals( session.Project.Before, original ) );
    }
}
