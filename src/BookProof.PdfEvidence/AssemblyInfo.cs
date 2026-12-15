using System.Runtime.Versioning;

// The PDF display renders through PDFium (PDFtoImage), which exists on the platforms of both hosts: the desktop
// application and the single-view heads. The package states them once, so its callers need no platform guard.
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]
[ assembly: SupportedOSPlatform( "browser" ) ]
[ assembly: SupportedOSPlatform( "android31.0" ) ]
[ assembly: SupportedOSPlatform( "ios17.0" ) ]
