using Vipl.BookProof.App.Tests;
using Vipl.BookProof.SingleView.Tests;

// Renders the single-view build of the workspace at tablet, phone and desktop-browser sizes and checks its in-app dialogs.
return HeadlessApplication.Run( "bookproof-single-view-",
    _ => args switch
{
    [ "--without-publishing" ] => new SingleViewSuite( null ).RunWithoutPublishing(),
    [ "--without-lexicon" ] => new SingleViewSuite( null ).RunWithoutLexicon(),
#if BOOKPROOF_WITHOUT_REFERENCES
    [ "--without-references" ] => new SingleViewSuite( null ).RunWithoutReferences(),
#else
    [ "--without-zotero" ] => new SingleViewSuite( null ).RunWithoutZotero(),
#endif
    _ => new SingleViewSuite( args is [ "--capture", var output ] ? output : null ).Run()
} );
