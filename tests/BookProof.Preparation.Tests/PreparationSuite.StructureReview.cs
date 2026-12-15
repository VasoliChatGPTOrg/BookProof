using Vipl.BookProof.PrintModel;

namespace Vipl.BookProof.Preparation.Tests;

// The structure review over the Revision (#453): the print profile's structure settings read and stored, and their preview over
// the staged Revision as a list of matches in reading order with source anchors, which never changes the book.
internal sealed partial class PreparationSuite
{
    /// <summary>The settings the session checks preview: chapters with a rule and a page break, scene breaks, a start, the first image and two contents levels.</summary>
    private static readonly StructureReviewOptions ReviewedStructure = new( new( "//h1", ChapterMark.Both, "//hr", "//p[@class='start']", true ), [ "//h1", "//h2", "" ] );

    private async Task StructureReviewChecks()
    {
        // Issue #453 (chapterXpath, chapterMark, breakXpath, startXpath, removeFirstImage; separate output chapter detection from
        // canonical TOC changes): the review starts from what the profile resolves, including its contents level expressions, and
        // stores only the settings a person changed, so an unchanged review leaves the profile as it was.
        await Test( "The structure review reads its settings from the print profile and stores only the settings that differ",
            () =>
            {
                var profile = PrintProfiles.Create( "structure", "Structure" );
                var defaults = StructureReviewOptions.Read( profile );
                Check( defaults == new StructureReviewOptions( new( "//h1 | //h2", ChapterMark.None, "", "", false ), [ "//h1", "//h2", "//h3" ] )
                       && ReferenceEquals( defaults.WriteTo( profile ), profile ),
                    "The review did not start from the profile's resolved settings, or an unchanged review edited the profile" );

                var edited = defaults with
                {
                    Detection = defaults.Detection with
                    {
                        ChapterMark = ChapterMark.Recto,
                        BreakXpath = "//h:hr"
                    },
                    LevelXPaths = [ "//h1", "", "//h3" ]
                };
                var stored = edited.WriteTo( profile );
                Check( stored.Values.Keys.Order( StringComparer.Ordinal ).SequenceEqual( [ "breakXpath", "chapterMark", "tocLevel2" ] )
                       && PrintProfiles.Value( stored, "chapterMark" ).Text == "recto" && StructureReviewOptions.Read( stored ) == edited
                       && edited.GetHashCode() == StructureReviewOptions.Read( stored ).GetHashCode(),
                    "The review did not store exactly the changed settings: " + string.Join( ", ", stored.Values.Keys ) );
                return Task.CompletedTask;
            } );

        // Issue #453 (matched-element preview/count, chapter markers and start anchor, stable anchors, exact break parity): a preview
        // of the Revision with its valid draft lists every chapter start with its rule and break, every break element, the start,
        // the image left out and each contents entry, in reading order with document, line, column, element and fragment, and it
        // changes neither book, the draft nor the history.
        await Test( "A structure review of the Revision lists chapter starts, breaks, the start, the removed image and contents entries in reading order with source anchors",
            CheckRevisionStructure );
        // Issue #453 (validate invalid XPath; bounded evaluator; no external access): an invalid or over-limit expression, an invalid
        // draft, a missing Revision and a cancelled preview are refused with their reasons and change nothing, and a document that
        // cannot be read is listed once.
        await Test( "A structure review refuses an invalid or over-limit expression, an invalid draft and a missing Revision, and lists an unreadable document once",
            CheckRevisionStructureRefusals );
    }

    private static Task<EditingSession> StructureSession() => ChapterSession( ( "ch1.xhtml", "<h1>Original</h1>" ),
        ( "front.xhtml", "<p>Front</p><img src='images/cover.jpg' alt=''/><img src='images/second.jpg' alt=''/>" ),
        ( "ch1.xhtml", "<h1 id='c1'>One</h1><hr class='scene'/><p class='start'>Begin</p><h2>Part</h2>" ),
        ( "ch2.xhtml", "<h1>Two</h1><p class='start'>Later</p>" ) );

    private static async Task CheckRevisionStructure()
    {
        var drafted = await WithRevisionDraft( StructureSession(), "ch2.xhtml", "<p class='start'>Later</p>", "<p class='start'>Later</p><h1>Draft</h1>" );
        var preview = await drafted.Session.PreviewStructureAsync( ReviewedStructure );
        var listed = preview.Entries.Select( entry => $"{entry.Number}:{entry.Role}:{entry.Level}:{entry.Match.Anchor.Path}#{entry.Match.Anchor.Fragment}:{entry.Mark?.Rule}:{entry.Mark?.Break}" ).ToArray();
        Check( listed.SequenceEqual( [
            "1:RemovedImage:0:front.xhtml#/html/body[1]/img[1]::", "2:Chapter:0:ch1.xhtml#c1:True:Page", "3:ContentsLevel:1:ch1.xhtml#c1::",
            "4:PageBreak:0:ch1.xhtml#/html/body[1]/hr[1]:False:Page", "5:Start:0:ch1.xhtml#/html/body[1]/p[1]::", "6:ContentsLevel:2:ch1.xhtml#/html/body[1]/h2[1]::",
            "7:Chapter:0:ch2.xhtml#/html/body[1]/h1[1]:True:Page", "8:ContentsLevel:1:ch2.xhtml#/html/body[1]/h1[1]::", "9:Chapter:0:ch2.xhtml#/html/body[1]/h1[2]:True:Page",
            "10:ContentsLevel:1:ch2.xhtml#/html/body[1]/h1[2]::"
            ] ),
            "The review did not list every match in reading order with its role and output mark: " + string.Join( " | ", listed ) );
        Check( preview.LevelCounts.SequenceEqual( [ 3, 1, 0 ] ) && preview.Count( StructureReviewRole.Chapter ) == 3 && preview.Count( StructureReviewRole.PageBreak ) == 1
            && preview.Unreadable.IsEmpty && preview.Output.RemovedImage!.Source == "images/cover.jpg" && preview.Options == ReviewedStructure,
            "The counts of the chapters, breaks and contents levels were wrong" );

        // Each anchor names the start tag's line and column in the source the preview read, and the source around it marks that tag.
        foreach ( var ( number, _, match, _, _ ) in preview.Entries )
        {
            var source = preview.Sources.Single( candidate => candidate.Path == match.Anchor.Path ).Source;
            var lineStart = source.Split( '\n' ).Take( match.Line - 1 ).Sum( line => line.Length + 1 );
            var ( around, startTag ) = preview.SourceAround( number, 12 );
            var tag = around.Substring( startTag.Offset, startTag.Length );
            Check( lineStart + match.Column - 1 == match.SourceOffset && tag.StartsWith( "<" + match.Element, StringComparison.Ordinal ) && tag.EndsWith( '>' ),
                $"Match {number} was not anchored at its start tag: line {match.Line}, column {match.Column}, tag {tag}" );
        }

        Check( drafted.Unchanged, "The preview changed a book, the draft or the history" );
    }

    private static async Task CheckRevisionStructureRefusals()
    {
        var session = await StructureSession();
        var ( original, revision ) = BookSnapshots( session );
        ImmutableArray<StructureSource> sources = [ new( "a.xhtml", StructureXhtml( "<h1>A</h1>" ) ) ];
        Check( Refusal( () => StructureReview.Preview( sources, ReviewedStructure with
        {
            LevelXPaths = [ "//h1", "//h2[", "" ]
        } ) )
                == ErrorText.Format( PreparationText.XPathExpressionNotValid, "//h2[" )
                && Refusal( () => StructureReview.Preview( sources, ReviewedStructure with
                {
                    Detection = ReviewedStructure.Detection with
                    {
                        StartXpath = "count(//p)"
                    }
                } ) )
                == ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, "count(//p)" ),
            "An invalid level or start expression was not refused with its reason" );

        // A contents level, like a chapter or break expression, must keep every entry the output would list.
        ImmutableArray<StructureSource> crowded = [ new( "crowded.xhtml", StructureXhtml( string.Concat( Enumerable.Repeat( "<h2/>", StructureDetection.MaximumMatchesPerDocument + 1 ) ) ) ) ];
        var limit = ErrorText.Format( PreparationText.XPathMatchLimitReached, "//h2", StructureDetection.MaximumMatchesPerDocument, StructureDetection.MaximumMatches );
        Check( Refusal( () => StructureReview.Preview( crowded, ReviewedStructure ) ) == limit
               && Refusal( () => StructureReview.Preview( crowded, ReviewedStructure with
               {
                   Detection = ReviewedStructure.Detection with
                   {
                       ChapterXpath = "//h2"
                   },
                   LevelXPaths = []
               } ) ) == limit,
            "An expression over the match limit was not refused" );

        var unreadable = StructureReview.Preview( [ .. sources, new( "broken.xhtml", "<p>broken" ) ], ReviewedStructure );
        Check( unreadable.Unreadable is [ { Path: "broken.xhtml" } ] && unreadable.Entries.All( entry => entry.Match.Anchor.Path == "a.xhtml" ),
            "A document that cannot be read was not listed exactly once" );

        var invalid = ReplaceRevisionDraftText( session, "ch1.xhtml", "</html>", "</html><broken>" );
        var broken = invalid.Draft;
        Check( await TransformRefusal( () => session.PreviewStructureAsync( ReviewedStructure ) ) == ErrorText.Format( ErrorText.FixOrDiscardTheInvalidDraftOf, "ch1.xhtml" )
               && invalid.Draft == broken && SameBooks( session, original, revision ) && !session.CanUndo,
            "An invalid draft did not refuse the preview, or it was changed" );
        invalid.Discard();
        Check( await TransformCanceled( () => session.PreviewStructureAsync( ReviewedStructure, new CancellationToken( true ) ) ), "A cancelled preview ran to its end" );

        var originalOnly = new EditingSession();
        originalOnly.SetBook( BookSide.Original, session.Project.Before! );
        Check( await TransformRefusal( () => originalOnly.PreviewStructureAsync( ReviewedStructure ) ) == ErrorText.OpenARevisionEPUBFirst && SameBooks( session, original, revision ),
            "A review without a Revision read the Original" );
    }
}
