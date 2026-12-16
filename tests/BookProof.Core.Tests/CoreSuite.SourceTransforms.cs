using System.Xml;
using CompareOptions = Vipl.BookProof.Core.CompareOptions;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task SourceTransforms()
    {
        await Test( "Incremental comparison reuses stable outer regions and retains a changed original anchor",
            async () =>
            {
                var body = string.Join( "",
                    Enumerable.Range( 0, 120 ).Select( i => $"<p id='p{i}'>Paragraph {i} alpha{i} beta{i} gamma{i} delta{i} epsilon{i} zeta{i} eta{i} theta{i} final{i}.</p>" ) );
                var before = await Html( body, name: "original.html" );
                var text = body.Replace( "gamma20", "changed20" ).Replace( "gamma80", "changed80" );
                var after = await Html( text, name: "revision.html" );
                var previous = ComparisonEngine.Compare( before, after, new() );
                var selected = previous.Changes.Last();
                var revised = await Html( text.Replace( "gamma50", "changed50" ), name: "revision.html" );
                var updated = ComparisonEngine.Update( previous, before, revised, new() );
                var full = ComparisonEngine.Compare( before, revised, new() );
                Check( updated.Changes.SequenceEqual( full.Changes ) );
                Check( updated.RecomputedTokens < full.RecomputedTokens / 2 );
                Check( ComparisonEngine.RetainSelection( previous, selected, updated )?.Fingerprint == selected.Fingerprint );
                var edited = await Html( text.Replace( "changed80", "revised80" ), name: "revision.html" );
                var next = ComparisonEngine.Update( previous, before, edited, new() );
                var retained = ComparisonEngine.RetainSelection( previous, selected, next );
                Check( retained is not null && retained.BeforeStart == selected.BeforeStart && retained.Fingerprint != selected.Fingerprint );
                var resolved = await Html( text.Replace( "changed80", "gamma80" ), name: "revision.html" );
                Check( ComparisonEngine.RetainSelection( previous, selected, ComparisonEngine.Update( previous, before, resolved, new() ) ) is null );
                for ( var round = 0; round < 12; round ++ )
                {
                    var current = await Html( body.Replace( $"gamma{10 + round * 8}", $"updated{round} čćž" ), name: "revision.html" );
                    var actual = ComparisonEngine.Update( previous, before, current, new() );
                    var expected = ComparisonEngine.Compare( before, current, new() );
                    Check( actual.Changes.SequenceEqual( expected.Changes ), "Incremental result differs from a fresh comparison." );
                    previous = actual;
                }
            } );
        // Issue #138 (DIFF-13): after revision edits only the necessary diff regions are recomputed; repeated anchors fall
        // back to a full comparison, and changed options invalidate the incremental state.
        await Test( "Incremental comparison falls back for repeated anchors and invalidates changed options",
            async () =>
            {
                var repeated = Enumerable.Repeat( "<p>The same repeated sentence has many common words and no unique textual anchor at all.</p>", 100 ).ToArray();
                var before = await Html( string.Concat( repeated ) );
                var old = ComparisonEngine.Compare( before, before, new() );
                repeated[ 50 ] = "<p>A changed sentence with punctuation!</p>";
                var after = await Html( string.Concat( repeated ) );
                var updated = ComparisonEngine.Update( old, before, after, new() );
                var full = ComparisonEngine.Compare( before, after, new() );
                Check( updated.Changes.SequenceEqual( full.Changes ) && updated.RecomputedTokens == full.RecomputedTokens );
                var options = new CompareOptions( IgnoreWhitespace: false );
                var changed = ComparisonEngine.Update( updated, before, after, options );
                Check( changed.Changes.SequenceEqual( ComparisonEngine.Compare( before, after, options ).Changes ) );
                using var cancel = new CancellationTokenSource();
                await cancel.CancelAsync();
                try
                {
                    ComparisonEngine.Update( old, before, after, new(), cancel.Token );
                    throw new CheckFailedException( "Ignored cancellation" );
                }
                catch ( OperationCanceledException )
                {
                }
            } );
        await Test( "PDF reference rectangles validate explicit coordinates and persist their exact source identity",
            async () =>
            {
                var hash = new string( 'A', 64 );
                var region = new PdfReferenceRegion( hash, 2, .1, .2, .3, .4 );
                Check( region.IsValid( 3 ) );
                Check( !( region with
                {
                    X = .9
                } ).IsValid( 3 ) && !( region with
                {
                    Width = 0
                } ).IsValid( 3 ) && !( region with
                {
                    Y = double.NaN
                } ).IsValid( 3 ) && !region.IsValid( 1 ) && !( region with
                {
                    SourceHash = "bad"
                } ).IsValid( 3 ) );
                var project = new ReviewProject
                {
                    PdfRegions = [ region ]
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.PdfRegions.Single() == region );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        await Test( "PDF verification records exact change and source context and ignores only its display timestamp",
            async () =>
            {
                var proof = new PdfVerification( "change", new string( 'A', 64 ), 2, 10, 3, 15, 4, "a.xhtml", "b.xhtml", "anchor", null, DateTimeOffset.UtcNow );
                Check( proof.Matches( proof with
                {
                    RecordedAt = proof.RecordedAt.AddHours( 1 )
                } ) );
                Check( !proof.Matches( proof with
                {
                    AfterStart = 16
                } ) && !proof.Matches( proof with
                {
                    MappingSignature = "new anchor"
                } ) && !proof.Matches( proof with
                {
                    SourceHash = new string( 'B', 64 )
                } ) && !proof.Matches( proof with
                {
                    Fingerprint = "edited"
                } ) && !proof.Matches( proof with
                {
                    Scope = TextScope.Footnotes
                } ) );
                var project = new ReviewProject
                {
                    PdfVerifications = [ proof ]
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path );
                    Check( ( await ReviewProject.LoadAsync( path ) ).PdfVerifications.Single() == proof );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        await Test( "PDF scans rectangles verifications anchors offset and comparison options change only through the session and each edit advances its version",
            () =>
            {
                var hash = new string( 'A', 64 );
                var proof = new PdfVerification( "change", hash, 2, 10, 3, 15, 4, "a.xhtml", "b.xhtml", "anchor", null, DateTimeOffset.UtcNow );
                var session = new EditingSession( new ReviewProject
                {
                    PdfVerifications = [ proof ],
                    PdfRegions = [ PdfReferenceRegion.Default( hash, 2 ) ]
                } );
                var version = session.ChangeVersion;
                session.SetPdfRegion( PdfReferenceRegion.Default( hash, 2 ) with
                {
                    X = .3
                } );
                Check( session.Project.PdfRegions.Single().X == .3 && session.ChangeVersion == version + 1 && session.Dirty );
                Check( !session.ClearPdfRegion( hash, 3 ) && session.ChangeVersion == version + 1 );
                Check( session.ClearPdfRegion( hash, 2 ) && session.Project.PdfRegions.Count == 0 && session.ChangeVersion == version + 2 );
                var relocated = proof with
                {
                    Fingerprint = "edited",
                    Page = 3
                };
                session.RecordPdfVerification( relocated );
                Check( session.Project.PdfVerifications.Single() == relocated && session.ChangeVersion == version + 3 );
                Check( !session.ClearPdfVerification( "change" ) && session.ClearPdfVerification( "edited" ) && session.Project.PdfVerifications.Count == 0 && session.ChangeVersion == version + 4 );
                var marker = new PageMarker( "book.xhtml#p7", "7", "book.xhtml", 0, 0 );
                session.CalibratePdfPage( marker, 9 );
                Check( session.Project.PageMapping.Anchors.Single() == new PageCalibration( marker.Key, 9 ) && session.ChangeVersion == version + 5 );
                Check( session.RemovePdfAnchors( marker.Key ) && !session.RemovePdfAnchors( marker.Key ) && !session.ResetPdfAnchors() && session.ChangeVersion == version + 6 );
                Check( session.SetPdfPageOffset( 2 ) && !session.SetPdfPageOffset( 2 ) && session.Project.PageMapping.Offset == 2 && session.ChangeVersion == version + 7 );
                Check( !session.ChangeComparisonOptions( session.Project.Options ) && session.ChangeVersion == version + 7 );
                Check( session.ChangeComparisonOptions( session.Project.Options with
                {
                    Scope = TextScope.Footnotes
                } ) && session.Project.Options.Scope == TextScope.Footnotes && session.ChangeVersion == version + 8 );
                session.SetPdfRegion( PdfReferenceRegion.Default( hash, 1 ) );
                session.RecordPdfVerification( proof );
                session.CalibratePdfPage( marker, 4 );
                session.ShowPdfPage( 5 );
                version = session.ChangeVersion;
                session.ReplacePdf( [ 1, 2 ], "kept.pdf", 3, preserveAlignment: true, markChanged: false );
                Check( session.Project is { PdfPage: 3, PdfName: "kept.pdf", PdfRegions.Count: 1, PdfVerifications.Count: 1 } && session.ChangeVersion == version );
                session.ReplacePdf( [ 3 ], "new.pdf", 9, preserveAlignment: false );
                Check( session.Project.PdfRegions.Count == 0 && session.Project.PdfVerifications.Count == 0 && session.Project.PageMapping is { Offset: 0, Anchors.Count: 0 } );
                Check( session.Project is { PdfPage: 1, PdfName: "new.pdf" } && session.Project.PdfContent.SequenceEqual( new byte[] { 3 } ) && session.ChangeVersion == version + 1 );
                return Task.CompletedTask;
            } );
        // Introduced by 09ab2960 "Implement safe undoable XHTML source formatting" (no issue cited): source formatting
        // preserves mixed text, opaque XML sections and selection offsets.
        await Test( "Source structural commands preserve ranges identities Unicode and reject unsafe boundaries",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Structure</title></head><body><p id='p'>Čć word <em id='mark' title='1 > 0'>nested</em> tail.</p><p>Second</p><c:box>foreign</c:box></body></html>";
                var start = OffsetOf( source, "word" );
                var end = OffsetOf( source, " tail" );
                var wrapped = SourceStructure.Wrap( source, end, start, "strong" );
                Check( wrapped.Text.Contains( "<strong>word <em id='mark' title='1 > 0'>nested</em></strong>" ) );
                Check( wrapped.Anchor > wrapped.Active && wrapped.Text[ wrapped.Active .. wrapped.Anchor ] == source[ start .. end ] );
                var unwrapped = SourceStructure.Unwrap( wrapped.Text, wrapped.Anchor, wrapped.Active );
                Check( unwrapped.Text == source && unwrapped.Anchor == end && unwrapped.Active == start );
                var nested = OffsetOf( source, "nested" );
                var renamed = SourceStructure.Rename( source, nested, nested + 6, "strong" );
                Check( renamed.Text.Contains( "<strong id='mark' title='1 > 0'>nested</strong>" ) && renamed.Text[ renamed.Anchor .. renamed.Active ] == "nested" );
                var paragraph = SourceStructure.Rename( source, start, start + 4, "h2" );
                Check( paragraph.Text.Contains( "<h2 id='p'>" ) && paragraph.Text.Contains( "</h2><p>Second" ) );
                RefusesEdit( () => SourceStructure.Unwrap( source, nested, nested ) );
                RefusesEdit( () => SourceStructure.Rename( source, start, start, "span" ) );
                RefusesEdit( () => SourceStructure.Wrap( source, source.IndexOf( "<p id=", StringComparison.Ordinal ), source.IndexOf( "<c:box>", StringComparison.Ordinal ), "span" ) );
                RefusesEdit( () => SourceStructure.Wrap( source, source.IndexOf( "id='p'", StringComparison.Ordinal ) + 4, start, "em" ) );
                RefusesEdit( () => SourceStructure.Rename( source, source.IndexOf( "foreign", StringComparison.Ordinal ), source.IndexOf( "foreign", StringComparison.Ordinal ), "span" ) );
                var title = source.IndexOf( "Structure", StringComparison.Ordinal );
                RefusesEdit( () => SourceStructure.Wrap( source, title, title + 9, "em" ) );
                const string restricted = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><style>text</style><ul> </ul></body></html>";
                var raw = restricted.IndexOf( "text", StringComparison.Ordinal );
                RefusesEdit( () => SourceStructure.Wrap( restricted, raw, raw + 4, "span" ) );
                var space = restricted.IndexOf( "<ul>", StringComparison.Ordinal ) + 4;
                RefusesEdit( () => SourceStructure.Wrap( restricted, space, space + 1, "span" ) );
                var unicode = source.Replace( "Čć", "😀" );
                var split = unicode.IndexOf( "😀", StringComparison.Ordinal ) + 1;
                RefusesEdit( () => SourceStructure.Wrap( unicode, split, split + 1, "em" ) );
                const string prefixed = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'>\r<h:head/><h:body><h:em>word</h:em></h:body></h:html>";
                var caret = prefixed.IndexOf( "word", StringComparison.Ordinal );
                Check( SourceStructure.Rename( prefixed, caret, caret, "strong" ).Text.Contains( "<h:strong>word</h:strong>" ) );
                return Task.CompletedTask;

                void RefusesEdit( Action action )
                {
                    try
                    {
                        action();
                        throw new CheckFailedException( "Unsafe structural command accepted" );
                    }
                    catch ( InvalidDataException )
                    {
                    }
                    catch ( XmlException )
                    {
                    }
                }
            } );
        // Issue #154 (CODE-04): diagnostics identify the actual line, column and range; this protects CRLF, Unicode,
        // end-of-file and root ranges and clearing only once the text is valid.
        await Test( "Source diagnostics retain exact CRLF Unicode EOF and root ranges and clear only with valid text",
            async () =>
            {
                const string valid = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Valid</p></body></html>";
                var buffer = new SourceBuffer( BookSide.Revision, "chapter.xhtml", valid, false );
                const string bad = "<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body>\r\n<p>Čć 😀</wrong></body></html>";
                buffer.Update( bad );
                var error = buffer.Diagnostic!;
                Check( buffer.Error is not null && error.Line == 3 && bad.Substring( error.Offset, error.Length ) == "wrong" && buffer.ValidPreview == valid );
                Check( error.Column == error.Offset - bad.LastIndexOf( '\n', error.Offset ) && buffer.Draft == bad );
                buffer.Update( "<html xmlns='http://www.w3.org/1999/xhtml'>" );
                Check( buffer.Diagnostic is { Length: 0 } eof && eof.Offset == buffer.Draft.Length );
                buffer.Update( "<?xml version='1.0'?>\r\n<html><head/><body/></html>" );
                Check( buffer.Diagnostic is { Rule: "XHTML root", Line: 2, Column: 1 } root && buffer.Draft.Substring( root.Offset, root.Length ) == "<html>" );
                buffer.Discard();
                Check( buffer is { Draft: valid, Error: null, Diagnostic: null } );
                var book = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ) );
                book.Resources[ "book.xhtml" ] = [ .. Encoding.UTF8.GetBytes( bad ) ];
                var imported = await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync() );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, imported );
                var baseline = session.Open( BookSide.Revision, "book.xhtml" );
                Check( baseline is { Modified: false, Diagnostic: not null } );
                baseline.Update( valid );
                Check( baseline.Diagnostic is null );
                baseline.Discard();
                Check( baseline is { Modified: false, Diagnostic: not null, Draft: bad } );
            } );
    }
}
