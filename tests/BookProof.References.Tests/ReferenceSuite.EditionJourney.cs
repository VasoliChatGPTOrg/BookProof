using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // Issue #428, representative scenario 2: "Compare two Aristotle editions or translations using Bekker references, including missing or ambiguous
    // correspondences." BekkerEditionComparison protects the matching of coordinates that are already in a project. Here the two editions arrive as
    // EPUB files that carry only their printed labels, and one project reads, compares, corrects, saves and reopens them.
    [ Fact( DisplayName = "Two Aristotle editions with printed Bekker labels are compared from their EPUB files through a correction, Undo and a reopened project" ) ]
    public async Task EditionsLeadToComparison()
    {
        const string many = "Since there are many actions, arts and sciences.";
        var token = TestContext.Current.CancellationToken;
        var greek = await Published( await EthicsOriginal(), BookSide.Original );
        var session = new EditingSession( new()
        {
            Before = greek,
            After = await Published( await EthicsTranslation(), BookSide.Revision )
        } );
        var project = session.Project;
        var bytes = greek.OriginalContent.ToArray();
        session.ChangeReferences( project.References, EthicsSystems() with
        {
            Coordinates = []
        } );
        foreach ( var ( side, edition ) in new[]
        {
            ( BookSide.Original, project.Before! ), ( BookSide.Revision, project.After! )
        } )
        {
            var captured = ReferenceBookMarkers.Capture( project.References, edition, side, Bekker.Id, token );
            Assert.True( captured.Unplaced == 0 && captured.Count( ScanMarkerOutcome.Added ) == 4, $"The labels printed in the {side} were not all taken" );
            session.ChangeReferences( project.References, captured.Library );
        }

        string[] read = [ "1094a1 Exact Exact", "1094a6 Missing Exact", "1094a18 Ambiguous Exact", "1095a14 Ambiguous Exact", "1095a15 Ambiguous Missing", "1099a1 Missing Missing" ];
        Assert.Equal( read, Compared( project ) );

        // A person confirms one uncertain reading, translates the missing passage and gives it its label.
        var uncertain = project.References.Coordinates.Single( coordinate => !coordinate.Alternatives.IsEmpty );
        session.ChangeReferences( project.References, ReferenceCapture.Verify( project.References, uncertain.Id ) );
        var buffer = session.Open( BookSide.Revision, EthicsEnglish );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "<p id='r3'>", $"<p id='r2'>{many}</p>\n<p id='r3'>", StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: token );
        var before = project.References;
        session.ChangeReferences( before, ReferenceCapture.Assign( before, Bekker.Id, BekkerLabel( "1094a6" ), new( EthicsEnglish, "r2", many ), scan: null, pdfPage: null, source: null ).Library );

        string[] corrected = [ "1094a1 Exact Exact", "1094a6 Exact Exact", "1094a18 Ambiguous Exact", "1095a14 Exact Exact", "1095a15 Missing Missing", "1099a1 Missing Missing" ];
        Assert.Equal( corrected, Compared( project ) );
        LeadsToPassages( project );

        await session.UndoAsync( ct: token );
        Assert.Equal( "1094a6 Missing Exact", Compared( project )[ 1 ] );
        await session.RedoAsync( ct: token );

        await WithTemporaryProjectAsync( async path =>
        {
            var reopened = await ReopenAtAsync( project, path );
            Assert.Equal( corrected, Compared( reopened ) );
            LeadsToPassages( reopened );
            // docs/PROJECT-FORMAT.md, "Writes and byte boundaries": a saved project keeps the bytes of each file of an edition. Its ZIP container is written
            // anew, with the time of saving, so the containers are the same only when both are written within two seconds.
            Assert.Equal( greek.Resources.Count, reopened.Before!.Resources.Count );
            Assert.All( greek.Resources, file => Assert.True( reopened.Before.Resources[ file.Key ].AsSpan().SequenceEqual( file.Value.AsSpan() ), file.Key ) );
        } );
        Assert.True( project.Before!.OriginalContent.AsSpan().SequenceEqual( bytes ), "Comparing changed the read-only edition" );
        return;

        // The edition as its publisher gives it out: the text and the labels printed in it, without the project that placed them.
        async Task<Book> Published( Book edition, BookSide side )
        {
            var systems = EthicsSystems();
            var printed = systems with
            {
                Coordinates = [ .. systems.Coordinates
                    .Where( coordinate => coordinate.Side == side )
                    .Select( coordinate => coordinate with
                    {
                        Side = BookSide.Revision
                    } ) ]
            };
            var exported = await ReferenceExport.ExportAsync( edition, printed, Bekker.Id, pageList: false, token );
            return await Book.LoadBytesAsync( $"{side}.epub", exported.Bytes, ct: token );
        }

        ReferenceComparison Compare( ReviewProject current, string label ) => ReferenceComparisons.Compare( current.References, new( Bekker.Id, BekkerLabel( label ) ), Witnesses( current ), ct: token );

        string[] Compared( ReviewProject current ) => [ .. read.Select( row => row.Split( ' ' )[ 0 ] ).Select( label => string.Join( ' ', Statuses( Compare( current, label ) ).Select( status => $"{status}" ).Prepend( label ) ) ) ];

        static ReferenceWitness[] Witnesses( ReviewProject current ) => [ ReferenceWitness.Text( BookSide.Revision, current.After! ), ReferenceWitness.Text( BookSide.Original, current.Before! ) ];

        void LeadsToPassages( ReviewProject current )
        {
            var match = Compare( current, "1094a6" );
            var witnesses = Witnesses( current );
            Assert.Equal( OffsetOf( current.After!.GetDocumentSource( EthicsEnglish ), many ), match.Target( witnesses[ 0 ] )?.Span?.Start.Offset );
            Assert.Equal( OffsetOf( current.Before!.GetDocumentSource( EthicsGreek ), "Πολλῶν δὲ" ), match.Target( witnesses[ 1 ] )?.Span?.Start.Offset );
        }
    }
}
