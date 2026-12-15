using System.Runtime.Versioning;

// The package under test renders through PDFium and states its platforms; the suite runs on the desktop ones.
[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]
