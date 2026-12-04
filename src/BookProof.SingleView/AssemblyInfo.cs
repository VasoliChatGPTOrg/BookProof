using System.Runtime.Versioning;

// Adds the single-view platforms to the desktop platforms that the application's own AssemblyInfo.cs declares.
#if BROWSER
[ assembly: SupportedOSPlatform( "browser" ) ]
#else
// The PDF renderer's native library sets the minimum mobile versions.
[ assembly: SupportedOSPlatform( "android31.0" ) ]
[ assembly: SupportedOSPlatform( "ios15.0" ) ]
#endif

[ assembly: System.Runtime.CompilerServices.InternalsVisibleTo( "BookProof.SingleView.Tests" ) ]
