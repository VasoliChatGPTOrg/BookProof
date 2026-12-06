namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task LinkEditing()
    {
        await Test( "Link insertion preserves selected inline markup reversed ranges entities and exact surrounding source",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var targets = LinkTargets.Capture( session );
                var source = XhtmlSource( "<p id='a'>Before Alpha <em id='word'>č&amp;😀</em> after</p><p id='target' class='author'>Unchanged</p>" );
                var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
                var end = source.IndexOf( " after", StringComparison.Ordinal );
                var result = SourceLinks.Apply( source, end, start, new( "#target" ), session.Project.Profile, targets, "book.xhtml" );
                var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                var link = xml.Descendants().Single( element => element.Name.LocalName == "a" );
                Check( link.Attribute( "href" )?.Value == "#target" && link.Value == "Alpha č&😀" );
                Check( link.Descendants().Single().Name.LocalName == "em" && link.Descendants().Single().Attribute( "id" )?.Value == "word" );
                Check( result.Text.StartsWith( source[ .. start ], StringComparison.Ordinal ) && result.Text.EndsWith( source[ end .. ], StringComparison.Ordinal ) );
                Check( result.Anchor > result.Active && result.Text[ result.Active .. result.Anchor ] == source[ start .. end ] );
                Check( SourceLinks.Describe( result.Text, result.Active, result.Active ).Href == "#target" );
            } ).ConfigureAwait( false );

        await Test( "Editing and removing links retain author IDs classes languages inline nodes and unrelated source",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var targets = LinkTargets.Capture( session );
                var source = XhtmlSource( "<p><a id='author' class='reference' lang='sr' href='#target'><strong id='mark'>Word</strong></a> exact <a href='#target'>plain</a></p>" );
                var caret = source.IndexOf( "Word", StringComparison.Ordinal ) + 2;
                var changed = SourceLinks.Apply( source, caret, caret, new( "https://example.com/?a=1&b=2" ), session.Project.Profile, targets, "book.xhtml" );
                var xml = XDocument.Parse( changed.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "author" ).Attribute( "href" )?.Value == "https://example.com/?a=1&b=2" );
                Check( changed.Text.Contains( " exact <a href='#target'>plain</a>", StringComparison.Ordinal ) );
                var blocked = session.Project.Profile with
                {
                    AllowedElements = ValidationProfile.Set( [] )
                };
                var removed = SourceLinks.Apply( changed.Text, changed.Anchor, changed.Active, new( "", Remove: true ), blocked, targets, "book.xhtml" );
                xml = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
                var owner = ListElement( xml, "author" );
                Check( owner.Name.LocalName == "span" && owner.Attribute( "href" ) is null );
                Check( owner.Attribute( "class" )?.Value == "reference" && owner.Attribute( "lang" )?.Value == "sr" );
                Check( ListElement( xml, "mark" ).Name.LocalName == "strong" && ListElement( xml, "mark" ).Value == "Word" );
                var plain = removed.Text.IndexOf( "plain", StringComparison.Ordinal );
                var unwrapped = SourceLinks.Apply( removed.Text, plain, plain, new( "", Remove: true ), blocked, targets, "book.xhtml" );
                Check( unwrapped.Text.Contains( " exact plain</p>", StringComparison.Ordinal ) );
            } ).ConfigureAwait( false );

        await Test( "Internal link targets use immutable current drafts with unique escaped IDs and reject missing ambiguous invalid and escaping references",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var draft = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                session.UpdateDraft( draft, XhtmlSource( "<p id='ново'>Draft</p><p id='duplicate'>One</p><p id='duplicate'>Two</p>" ) );
                var targets = LinkTargets.Capture( session );
                var reference = "chapters/next.xhtml#" + Uri.EscapeDataString( "ново" );
                Check( targets.Suggestions( "book.xhtml" ).Contains( reference ) );
                Check( !targets.Suggestions( "book.xhtml" ).Any( item => item.EndsWith( "#duplicate", StringComparison.Ordinal ) ) );
                targets.Validate( "book.xhtml", reference );
                targets.Validate( "book.xhtml", "chapters/next.xhtml" );
                foreach ( var invalid in new[]
                         {
                             "#missing", "missing.xhtml", "chapters/next.xhtml#duplicate", "../../escape.xhtml", "#target\n"
                         } )
                {
                    SourceRejected( () => targets.Validate( "book.xhtml", invalid ) );
                }
                session.UpdateDraft( draft, "<html" );
                targets.Validate( "book.xhtml", reference );
                var newer = LinkTargets.Capture( session );
                Check( !newer.Suggestions( "book.xhtml" ).Contains( reference ) );
                SourceRejected( () => newer.Validate( "book.xhtml", reference ) );
            } ).ConfigureAwait( false );

        await Test( "Active profiles and URI policy block executable URLs without preventing removal of existing unsafe links",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var targets = LinkTargets.Capture( session );
                foreach ( var safe in new[]
                         {
                             "https://example.com/a", "http://example.com/", "mailto:reader@example.com", "tel:+381111234"
                         } )
                {
                    targets.Validate( "book.xhtml", safe );
                }
                foreach ( var unsafeReference in new[]
                         {
                             "javascript:alert(1)", "JaVa\nScript:alert(1)", "vbscript:run", "data:text/html,test", "file:///tmp/test", "custom:run", "//example.com/a", " https://example.com/"
                         } )
                {
                    SourceRejected( () => targets.Validate( "book.xhtml", unsafeReference ) );
                }
                Check( LinkUris.IsExecutable( "JaVa\nScript:alert(1)" ) && LinkUris.IsExecutable( " vbscript:run" ) );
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
                         } )
                {
                    SourceRejected( () => SourceLinks.Apply( source, start, start + 5, new( "#target" ), profile, targets, "book.xhtml" ) );
                }
                var caret = source.IndexOf( "unsafe", StringComparison.Ordinal );
                var result = SourceLinks.Apply( source, caret, caret, new( "", Remove: true ), session.Project.Profile, targets, "book.xhtml" );
                Check( result.Text.Contains( "Alpha unsafe</p>", StringComparison.Ordinal ) );
            } ).ConfigureAwait( false );

        await Test( "Link structure rejects partial markup nested anchors and base URIs while preserving prefixed XHTML",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var targets = LinkTargets.Capture( session );
                foreach ( var ( body, first, last ) in new[]
                         {
                             ( "<p>Alpha <em>Beta</em></p>", "Alpha", "Beta" ),
                             ( "<p>Alpha <a href='#target'>Beta</a> Gamma</p>", "Alpha", " Gamma" ),
                             ( "<p xml:base='other/'>Alpha</p>", "Alpha", "Alpha" )
                         } )
                {
                    var source = XhtmlSource( body + "<p id='target'>Target</p>" );
                    var start = source.IndexOf( first, StringComparison.Ordinal );
                    var end = source.IndexOf( last, StringComparison.Ordinal ) + last.Length;
                    SourceRejected( () => SourceLinks.Apply( source, start, end, new( "#target" ), session.Project.Profile, targets, "book.xhtml" ) );
                }
                const string prefixed = "<x:html xmlns:x='http://www.w3.org/1999/xhtml'><x:head><x:title>Test</x:title></x:head><x:body><x:p id='target'>Alpha</x:p></x:body></x:html>";
                var offset = prefixed.IndexOf( "Alpha", StringComparison.Ordinal );
                var linked = SourceLinks.Apply( prefixed, offset, offset + 5, new( "#target" ), session.Project.Profile, targets, "book.xhtml" );
                var anchor = XDocument.Parse( linked.Text ).Descendants().Single( element => element.Name.LocalName == "a" );
                Check( anchor.Name.NamespaceName == XmlNamespaces.Xhtml && anchor.Value == "Alpha" );
            } ).ConfigureAwait( false );

        await Test( "Link edits share draft history and export valid XHTML while Original and unrelated resources retain their bytes",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var book = session.Project.After!;
                var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var original = await Sample( "original.html" ).ConfigureAwait( false );
                session.SetBook( BookSide.Original, original );
                var originalBytes = original.OriginalContent;
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var source = buffer.Draft;
                var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
                var result = SourceLinks.Apply( source, start, start + 5, new( "#target" ), session.Project.Profile, LinkTargets.Capture( session ), buffer.Path );
                session.UpdateDraft( buffer, result.Text );
                Check( buffer.Error is null && book.GetDocumentSource( buffer.Path ) == source );
                Check( session.UndoDraft( buffer ) && buffer.Draft == source );
                Check( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "links.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                var xml = XDocument.Parse( reloaded.GetDocumentSource( buffer.Path ) );
                Check( xml.Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value == "#target" );
                Check( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
                Check( original.OriginalContent == originalBytes && ReferenceEquals( session.Project.Before, original ) );
            } ).ConfigureAwait( false );
    }
}
