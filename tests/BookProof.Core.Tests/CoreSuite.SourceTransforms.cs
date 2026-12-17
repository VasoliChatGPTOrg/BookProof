using CompareOptions = Vipl.BookProof.Core.CompareOptions;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    [ Fact( DisplayName = "Incremental comparison reuses stable outer regions and retains a changed original anchor" ) ]
    public async Task IncrementalComparison()
    {
        var body = string.Join( "",
            Enumerable.Range( 0, 120 ).Select( i => $"<p id='p{i}'>Paragraph {i} alpha{i} beta{i} gamma{i} delta{i} epsilon{i} zeta{i} eta{i} theta{i} final{i}.</p>" ) );
        var before = await Html( body, name: "original.html" );
        var text = body.Replace( "gamma20", "changed20" ).Replace( "gamma80", "changed80" );
        var after = await Html( text, name: "revision.html" );
        var previous = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        var selected = previous.Changes.Last();
        var revised = await Html( text.Replace( "gamma50", "changed50" ), name: "revision.html" );
        var updated = ComparisonEngine.Update( previous, before, revised, new(), ct: TestContext.Current.CancellationToken );
        var full = ComparisonEngine.Compare( before, revised, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( updated.Changes.SequenceEqual( full.Changes ) );
        Assert.True( updated.RecomputedTokens < full.RecomputedTokens / 2 );
        Assert.True( ComparisonEngine.RetainSelection( previous, selected, updated )?.Fingerprint == selected.Fingerprint );
        var edited = await Html( text.Replace( "changed80", "revised80" ), name: "revision.html" );
        var next = ComparisonEngine.Update( previous, before, edited, new(), ct: TestContext.Current.CancellationToken );
        var retained = ComparisonEngine.RetainSelection( previous, selected, next );
        Assert.True( retained is not null && retained.BeforeStart == selected.BeforeStart && retained.Fingerprint != selected.Fingerprint );
        var resolved = await Html( text.Replace( "changed80", "gamma80" ), name: "revision.html" );
        Assert.True( ComparisonEngine.RetainSelection( previous, selected, ComparisonEngine.Update( previous, before, resolved, new(), ct: TestContext.Current.CancellationToken ) ) is null );
        for ( var round = 0; round < 12; round ++ )
        {
            var current = await Html( body.Replace( $"gamma{10 + round * 8}", $"updated{round} čćž" ), name: "revision.html" );
            var actual = ComparisonEngine.Update( previous, before, current, new(), ct: TestContext.Current.CancellationToken );
            var expected = ComparisonEngine.Compare( before, current, new(), ct: TestContext.Current.CancellationToken );
            Assert.True( actual.Changes.SequenceEqual( expected.Changes ), "Incremental result differs from a fresh comparison." );
            previous = actual;
        }
    }

    // Issue #138 (DIFF-13): after revision edits only the necessary diff regions are recomputed; repeated anchors fall
    // back to a full comparison, and changed options invalidate the incremental state.
    [ Fact( DisplayName = "Incremental comparison falls back for repeated anchors and invalidates changed options" ) ]
    public async Task IncrementalComparisonChanges()
    {
        var repeated = Enumerable.Repeat( "<p>The same repeated sentence has many common words and no unique textual anchor at all.</p>", 100 ).ToArray();
        var before = await Html( string.Concat( repeated ) );
        var old = ComparisonEngine.Compare( before, before, new(), ct: TestContext.Current.CancellationToken );
        repeated[ 50 ] = "<p>A changed sentence with punctuation!</p>";
        var after = await Html( string.Concat( repeated ) );
        var updated = ComparisonEngine.Update( old, before, after, new(), ct: TestContext.Current.CancellationToken );
        var full = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( updated.Changes.SequenceEqual( full.Changes ) && updated.RecomputedTokens == full.RecomputedTokens );
        var options = new CompareOptions( IgnoreWhitespace: false );
        var changed = ComparisonEngine.Update( updated, before, after, options, ct: TestContext.Current.CancellationToken );
        Assert.True( changed.Changes.SequenceEqual( ComparisonEngine.Compare( before, after, options, ct: TestContext.Current.CancellationToken ).Changes ) );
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
    }

    [ Fact( DisplayName = "PDF reference rectangles validate explicit coordinates and persist their exact source identity" ) ]
    public async Task PdfReference()
    {
        var hash = new string( 'A', 64 );
        var region = new PdfReferenceRegion( hash, 2, .1, .2, .3, .4 );
        Assert.True( region.IsValid( 3 ) );
        Assert.True( !( region with
        {
            X = .9
        } ).IsValid( 3 )
            && !( region with
            {
                Width = 0
            } ).IsValid( 3 )
            && !( region with
            {
                Y = double.NaN
            } ).IsValid( 3 )
            && !region.IsValid( 1 )
            && !( region with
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( loaded.PdfRegions.Single() == region );
        }
        finally
        {
            File.Delete( path );
        }
    }

    [ Fact( DisplayName = "PDF verification records exact change and source context and ignores only its display timestamp" ) ]
    public async Task PdfVerification()
    {
        var proof = new PdfVerification( "change", new string( 'A', 64 ), 2, 10, 3, 15, 4, "a.xhtml", "b.xhtml", "anchor", null, DateTimeOffset.UtcNow );
        Assert.True( proof.Matches( proof with
        {
            RecordedAt = proof.RecordedAt.AddHours( 1 )
        } ) );
        Assert.True( !proof.Matches( proof with
        {
            AfterStart = 16
        } )
            && !proof.Matches( proof with
            {
                MappingSignature = "new anchor"
            } )
            && !proof.Matches( proof with
            {
                SourceHash = new string( 'B', 64 )
            } )
            && !proof.Matches( proof with
            {
                Fingerprint = "edited"
            } )
            && !proof.Matches( proof with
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( ( await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken ) ).PdfVerifications.Single() == proof );
        }
        finally
        {
            File.Delete( path );
        }
    }

    [ Fact( DisplayName = "PDF scans rectangles verifications anchors offset and comparison options change only through the session and each edit advances its version" ) ]
    public void PdfScans()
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
        Assert.True( session.Project.PdfRegions.Single().X == .3 && session.ChangeVersion == version + 1 && session.Dirty );
        Assert.True( !session.ClearPdfRegion( hash, 3 ) && session.ChangeVersion == version + 1 );
        Assert.True( session.ClearPdfRegion( hash, 2 ) && session.Project.PdfRegions.Count == 0 && session.ChangeVersion == version + 2 );
        var relocated = proof with
        {
            Fingerprint = "edited",
            Page = 3
        };
        session.RecordPdfVerification( relocated );
        Assert.True( session.Project.PdfVerifications.Single() == relocated && session.ChangeVersion == version + 3 );
        Assert.True( !session.ClearPdfVerification( "change" )
            && session.ClearPdfVerification( "edited" )
            && session.Project.PdfVerifications.Count == 0
            && session.ChangeVersion == version + 4 );
        var marker = new PageMarker( "book.xhtml#p7", "7", "book.xhtml", 0, 0 );
        session.CalibratePdfPage( marker, 9 );
        Assert.True( session.Project.PageMapping.Anchors.Single() == new PageCalibration( marker.Key, 9 ) && session.ChangeVersion == version + 5 );
        Assert.True( session.RemovePdfAnchors( marker.Key )
            && !session.RemovePdfAnchors( marker.Key )
            && !session.ResetPdfAnchors()
            && session.ChangeVersion == version + 6 );
        Assert.True( session.SetPdfPageOffset( 2 )
            && !session.SetPdfPageOffset( 2 )
            && session.Project.PageMapping.Offset == 2
            && session.ChangeVersion == version + 7 );
        Assert.True( !session.ChangeComparisonOptions( session.Project.Options ) && session.ChangeVersion == version + 7 );
        Assert.True( session.ChangeComparisonOptions( session.Project.Options with
        {
            Scope = TextScope.Footnotes
        } )
            && session.Project.Options.Scope == TextScope.Footnotes
            && session.ChangeVersion == version + 8 );
        session.SetPdfRegion( PdfReferenceRegion.Default( hash, 1 ) );
        session.RecordPdfVerification( proof );
        session.CalibratePdfPage( marker, 4 );
        session.ShowPdfPage( 5 );
        version = session.ChangeVersion;
        session.ReplacePdf( [ 1, 2 ], "kept.pdf", 3, preserveAlignment: true, markChanged: false );
        Assert.True( session.Project is { PdfPage: 3, PdfName: "kept.pdf", PdfRegions.Count: 1, PdfVerifications.Count: 1 }
            && session.ChangeVersion == version );
        session.ReplacePdf( [ 3 ], "new.pdf", 9, preserveAlignment: false );
        Assert.True( session.Project.PdfRegions.Count == 0
            && session.Project.PdfVerifications.Count == 0
            && session.Project.PageMapping is { Offset: 0, Anchors.Count: 0 } );
        Assert.True( session.Project is { PdfPage: 1, PdfName: "new.pdf" }
            && session.Project.PdfContent.SequenceEqual( new byte[] { 3 } )
            && session.ChangeVersion == version + 1 );
    }

    // Issue #154 (CODE-04): diagnostics identify the actual line, column and range; this protects CRLF, Unicode,
    // end-of-file and root ranges and clearing only once the text is valid.
    [ Fact( DisplayName = "Source diagnostics retain exact CRLF Unicode EOF and root ranges and clear only with valid text" ) ]
    public async Task SourceDiagnostics()
    {
        const string valid = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Valid</p></body></html>";
        var buffer = new SourceBuffer( BookSide.Revision, "chapter.xhtml", valid, false );
        const string bad = "<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body>\r\n<p>Čć 😀</wrong></body></html>";
        buffer.Update( bad );
        var error = buffer.Diagnostic!;
        Assert.True( buffer.Error is not null && error.Line == 3 && bad.Substring( error.Offset, error.Length ) == "wrong" && buffer.ValidPreview == valid );
        Assert.True( error.Column == error.Offset - bad.LastIndexOf( '\n', error.Offset ) && buffer.Draft == bad );
        buffer.Update( "<html xmlns='http://www.w3.org/1999/xhtml'>" );
        Assert.True( buffer.Diagnostic is { Length: 0 } eof && eof.Offset == buffer.Draft.Length );
        buffer.Update( "<?xml version='1.0'?>\r\n<html><head/><body/></html>" );
        Assert.True( buffer.Diagnostic is { Rule: "XHTML root", Line: 2, Column: 1 } root && buffer.Draft.Substring( root.Offset, root.Length ) == "<html>" );
        buffer.Discard();
        Assert.True( buffer is { Draft: valid, Error: null, Diagnostic: null } );
        var book = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ), ct: TestContext.Current.CancellationToken );
        book.Resources[ "book.xhtml" ] = [ .. Encoding.UTF8.GetBytes( bad ) ];
        var imported = await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, imported );
        var baseline = session.Open( BookSide.Revision, "book.xhtml" );
        Assert.True( baseline is { Modified: false, Diagnostic: not null } );
        baseline.Update( valid );
        Assert.True( baseline.Diagnostic is null );
        baseline.Discard();
        Assert.True( baseline is { Modified: false, Diagnostic: not null, Draft: bad } );
    }
}
