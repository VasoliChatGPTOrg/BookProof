using System.Runtime.Versioning;

// #700 and #446. Exercise the preview on the desktop targets supported by the shared PDF renderer.
[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]
