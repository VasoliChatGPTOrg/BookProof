using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

public abstract partial class BookFixtureSuite
{
    /// <summary>The same workspace, source files and profile for both halves of the #621 serialization check.</summary>
    protected static async Task<EditingSession> GeneratedProjectSession()
    {
        var profile = new ValidationProfile
        {
            AllowedClasses = ValidationProfile.Set( [ "zeta", "alpha", "čitanje \"quoted\"" ] ),
            AllowInlineStyles = true
        };
        var state = new WorkspaceState
        {
            ActiveSide = BookSide.Revision,
            ActivePath = "book.xhtml",
            Bookmarks =
            {
                new( "b1", BookSide.Revision, "book.xhtml", 3, 4, "Mark", "text" )
            },
            ProofingIgnoreRules = { new( OcrArtifact.LineWrap, "teh", "en", ProofingScopeKind.Book ) },
            ProofingExclusions =
            {
                new( "book.xhtml", 1, 2, new( 'f', 64 ) )
            },
            DisabledProofingRules = { new( ProofingRuleKind.OcrLookalike, null ) },
            Annotations = [ new( "a1", AnnotationKind.Note, "yellow", BookSide.Revision, "book.xhtml", 3, 4, "text", "čitanje" ) ],
            Ink = [ new( "i1", InkTool.Pen, "#000000", 2, BookSide.Revision, "book.xhtml", 3, 4, "text", [ new( 0.25, 0.5 ), new( 0.75, 0.5, 0.4 ) ] ) ]
        };
        state.Split( BookSide.Revision, "book.xhtml", DocumentSplitOrientation.Down );
        var project = new ReviewProject
        {
            Before = await LoadSourceSample( "original.html" ),
            After = await LoadSourceSample( "revision.epub" ),
            Profile = profile
        };
        return new EditingSession( project, state );
    }
}
