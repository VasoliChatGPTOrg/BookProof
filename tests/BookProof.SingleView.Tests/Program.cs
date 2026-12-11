using Vipl.BookProof.App.Tests;
using Vipl.BookProof.SingleView.Tests;

// Renders the single-view build of the workspace at tablet, phone and desktop-browser sizes and checks its in-app dialogs.
return HeadlessApplication.Run( "bookproof-single-view-", _ => args is [ "--without-lexicon" ]
    ? new SingleViewSuite( null ).RunWithoutLexicon()
    : new SingleViewSuite( args is [ "--capture", var output ] ? output : null ).Run() );
