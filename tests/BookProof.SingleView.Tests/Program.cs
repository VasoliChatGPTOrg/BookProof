using Vipl.BookProof.App.Tests;
using Vipl.BookProof.SingleView.Tests;

// Renders the single-view build of the workspace at tablet, phone and desktop-browser sizes and checks its in-app dialogs.
return HeadlessApplication.Run( "bookproof-single-view-", _ => new SingleViewSuite( args.Length == 2 && args[ 0 ] == "--capture" ? args[ 1 ] : null ).Run() );
