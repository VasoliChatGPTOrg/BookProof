namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static SourceStructureResult InlineTextSelection( string source, string first, string last )
    {
        var start = source.IndexOf( first, StringComparison.Ordinal );
        var finish = source.IndexOf( last, start, StringComparison.Ordinal ) + last.Length;
        return new( source, start, finish );
    }

    private async Task CharacterFormatting()
    {
        await Test( "Superscript replaces subscript only in the selected text and preserves author links and IDs",
            () =>
            {
                var source = XhtmlSource( "<p><a id='anchor' href='#anchor'><sub id='original'>ABČ😀D</sub></a></p>" );
                var start = source.IndexOf( "Č😀", StringComparison.Ordinal );
                var result = SourceInlineFormatting.Toggle( source, start, start + "Č😀".Length, InlineFormat.Superscript );
                var state = SourceInlineFormatting.Inspect( source, start, start + "Č😀".Length );
                Check( state.Common.HasFlag( InlineFormat.Subscript ) );
                var mixedSource = XhtmlSource( "<p><sub>low</sub> and <sup>high</sup></p>" );
                var low = mixedSource.IndexOf( "low", StringComparison.Ordinal );
                var high = mixedSource.IndexOf( "high", StringComparison.Ordinal ) + "high".Length;
                var mixed = SourceInlineFormatting.Inspect( mixedSource, low, high );
                Check( mixed is { Common: InlineFormat.None, Present: ( InlineFormat.Superscript | InlineFormat.Subscript ) } );
                var parsed = XDocument.Parse( result.Text );
                Check( parsed.Descendants().Single( element => element.Name.LocalName == "sup" ).Value == "Č😀" );
                Check( parsed.Descendants().Where( element => element.Name.LocalName == "sub" ).Select( element => element.Value ).SequenceEqual( [ "AB", "D" ] ) );
                Check( parsed.Descendants().Count( element => element.Attribute( "id" )?.Value == "original" ) == 1 );
                Check( parsed.Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value == "#anchor" );
                return Task.CompletedTask;
            } );

        await Test( "Format capture reads the first selected text or caret and keeps plain formatting as an explicit empty set",
            () =>
            {
                var source = XhtmlSource( "<p><strong><em><u><s>Source</s></u></em></strong> plain</p>" );
                var selection = InlineTextSelection( source, "Source", "plain" );
                const InlineFormat marked = InlineFormat.Bold | InlineFormat.Italic | InlineFormat.Underline | InlineFormat.Strikethrough;
                Check( SourceInlineFormatting.Capture( source, selection.Anchor + 1, selection.Anchor + 1 ) == marked );
                Check( SourceInlineFormatting.Capture( source, selection.Active, selection.Anchor ) == marked );
                Check( SourceInlineFormatting.Capture( source, selection.Active - 2, selection.Active - 2 ) == InlineFormat.None );
                return Task.CompletedTask;
            } );

        await Test( "Clearing mixed nested marks retains links footnotes page markers every ID and the formatting outside a reverse selection",
            () =>
            {
                var source = NoteSource( "<p id='paragraph'>before <b id='bold'>Left <i id='italic'><u id='under'><s id='strike'>one <a id='ref' epub:type='noteref' href='#note'>1</a> two</s></u></i> Right</b> after<span id='page' role='doc-pagebreak' aria-label='3'></span></p>" +
                                         "<aside id='note' epub:type='footnote'><p>Note</p><a id='back' role='doc-backlink' href='#ref'>return</a></aside>" );
                var start = source.IndexOf( "one ", StringComparison.Ordinal );
                var end = source.IndexOf( " two", StringComparison.Ordinal ) + 4;
                var result = SourceInlineFormatting.Clear( source, end, start );
                var xml = XDocument.Parse( result.Text );
                var text = xml.DescendantNodes().OfType<XText>().ToArray();
                Check( text.Where( node => node.Value is "one " or "1" or " two" ).All( node => DirectMarks( node ) == InlineFormat.None ) );
                Check( text.Where( node => node.Value is "Left " or " Right" ).All( node => DirectMarks( node ).HasFlag( InlineFormat.Bold ) ) );
                Check( ListElement( xml, "ref" ).Name.LocalName == "a" && ListElement( xml, "ref" ).Attribute( "href" )?.Value == "#note" );
                Check( ListElement( xml, "ref" ).Attribute( XName.Get( "type", NoteNamespace ) )?.Value == "noteref" );
                Check( ListElement( xml, "back" ).Attribute( "href" )?.Value == "#ref" && ListElement( xml, "page" ).Attribute( "aria-label" )?.Value == "3" );
                var ids = xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).ToArray();
                Check( ids.Distinct( StringComparer.Ordinal ).Count() == ids.Length && ids.Length == XDocument.Parse( source ).Descendants().Attributes( "id" ).Count() );
                Check( xml.Root!.Value == XDocument.Parse( source ).Root!.Value && result.Anchor > result.Active );
                Check( result.Text.EndsWith( source[ source.IndexOf( "<aside", StringComparison.Ordinal ) .. ], StringComparison.Ordinal ) );
                return Task.CompletedTask;
            } );

        await Test( "Format painting replaces existing direct marks exactly while retaining semantic anchors and surrounding source",
            () =>
            {
                var source = NoteSource( "<p><strong><em>Source</em></strong> <u id='target'><a id='ref' epub:type='noteref' href='#note'>Target</a></u> plain</p><aside id='note' epub:type='footnote'>Note</aside>" );
                var from = source.IndexOf( "Source", StringComparison.Ordinal );
                var formats = SourceInlineFormatting.Capture( source, from, from );
                var start = source.IndexOf( "Target", StringComparison.Ordinal );
                var result = SourceInlineFormatting.Paint( source, start + 6, start, formats, new() );
                var xml = XDocument.Parse( result.Text );
                var target = xml.DescendantNodes().OfType<XText>().Single( text => text.Value == "Target" );
                Check( DirectMarks( target ) == ( InlineFormat.Bold | InlineFormat.Italic ) );
                Check( ListElement( xml, "ref" ).Attribute( "href" )?.Value == "#note" && ListElement( xml, "target" ).Value == "Target" );
                Check( result.Anchor > result.Active && ListElement( xml, "note" ).Value == "Note" );
                result = SourceInlineFormatting.Paint( result.Text, result.Anchor, result.Active, InlineFormat.None, new() );
                xml = XDocument.Parse( result.Text );
                Check( DirectMarks( xml.DescendantNodes().OfType<XText>().Single( text => text.Value == "Target" ) ) == InlineFormat.None );
                Check( DirectMarks( xml.DescendantNodes().OfType<XText>().Single( text => text.Value == "Source" ) ) == formats );
                return Task.CompletedTask;
            } );

        await Test( "Clear and paint share draft history and export without changing unrelated archive bytes",
            async () =>
            {
                var session = await SourceSession();
                var book = session.Project.After!;
                await book.ReplaceDocumentSourceAsync( "book.xhtml", XhtmlSource( "<p id='target'><b id='word'>Alpha</b></p>" ) );
                var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var source = buffer.Draft;
                var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
                var result = SourceInlineFormatting.Clear( source, start, start + 5 );
                session.UpdateDraft( buffer, result.Text );
                Check( session.UndoDraft( buffer ) && buffer.Draft == source );
                Check( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
                result = SourceInlineFormatting.Paint( result.Text, result.Anchor, result.Active, InlineFormat.Italic | InlineFormat.Strikethrough, new() );
                session.UpdateDraft( buffer, result.Text );
                await session.ApplyDraftsAsync();
                var reloaded = await Book.LoadBytesAsync( "paint.epub", await session.Project.After!.ExportBytesAsync() );
                Check( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
                Check( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
            } );

        await Test( "Plain-format operations are exact no-ops and invalid boundaries unsupported flags and forbidden marks are refused",
            () =>
            {
                var source = XhtmlSource( "<p id='paragraph'>A&amp;😀 plain</p>" );
                var start = source.IndexOf( "plain", StringComparison.Ordinal );
                Check( SourceInlineFormatting.Clear( source, start, start + 5 ).Text == source );
                Check( SourceInlineFormatting.Paint( source, start, start + 5, InlineFormat.None, new() ).Text == source );
                SourceRejected( () => SourceInlineFormatting.Clear( source, start, start ) );
                var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
                SourceRejected( () => SourceInlineFormatting.Capture( source, entity, entity ) );
                SourceRejected( () => SourceInlineFormatting.Paint( source, start, start + 5, ( InlineFormat ) 1024, new() ) );
                SourceRejected( () => SourceInlineFormatting.Paint( source, start, start + 5, InlineFormat.Bold, new()
                {
                    AllowedElements = ValidationProfile.Set( [] )
                } ) );
                return Task.CompletedTask;
            } );

        // #370 (e52ca3fb), moved from GuiSuite.HomeTypography in #667. Only the CSS size calculation belongs to Core.
        await Test( "Font size steps follow each unit's ladder, stay inside their limits and fall back to a relative size",
            () =>
            {
                ( string? Current, bool Larger, string Expected )[] cases =
                [
                    ( "12pt", true, "14pt" ),
                    ( "12pt", false, "11pt" ),
                    ( "10.5pt", true, "11pt" ),
                    ( "72pt", true, "72pt" ),
                    ( "6pt", false, "6pt" ),
                    ( "16px", true, "18px" ),
                    ( "16px", false, "14px" ),
                    ( "15px", true, "16px" ),
                    ( "1em", true, "1.1em" ),
                    ( "1.25rem", false, "1.15rem" ),
                    ( "4em", true, "4em" ),
                    ( "0.5em", false, "0.5em" ),
                    ( "100%", true, "110%" ),
                    ( "50%", false, "50%" ),
                    ( null, true, "1.1em" ),
                    ( "inherit", false, "0.9em" ),
                    ( "medium", true, "1.1em" ),
                    // #370 also requires stable limits and a relative step when the size is not positive and finite.
                    ( " 16PX ", true, "18px" ),
                    ( "8px", false, "8px" ),
                    ( "96px", true, "96px" ),
                    ( "400%", true, "400%" ),
                    ( "375%", true, "385%" ),
                    ( "0pt", false, "0.9em" ),
                    ( "-1px", true, "1.1em" ),
                    ( "NaNrem", true, "1.1em" ),
                    ( "1e999em", false, "0.9em" )
                ];
                foreach ( var ( current, larger, expected ) in cases )
                {
                    var stepped = FontSizeSteps.Step( current, larger );
                    Check( stepped == expected, $"{current ?? "no size"} {( larger ? "larger" : "smaller" )} gave {stepped}, expected {expected}" );
                }
                return Task.CompletedTask;
            } );
    }

    private static InlineFormat DirectMarks( XText text ) => text.Ancestors().Aggregate( InlineFormat.None,
        ( formats, element ) => formats | InlineFormats.ForTag( element.Name.LocalName ) );
}
