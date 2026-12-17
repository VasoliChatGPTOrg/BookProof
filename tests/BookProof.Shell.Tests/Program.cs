using Avalonia.Headless;
using Vipl.BookProof.Shell.Tests;

// #651. Control creation, command dispatch and lease disposal share the UI thread across awaits.
var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( ShellSuite ).Assembly );
return await ui.Dispatch<int>( new ShellSuite().RunAsync, CancellationToken.None );
