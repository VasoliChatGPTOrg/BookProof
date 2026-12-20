using System.Runtime.Versioning;

// The print preview uses the PDF evidence renderer on each supported desktop and single-view platform.
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]
[ assembly: SupportedOSPlatform( "browser" ) ]
[ assembly: SupportedOSPlatform( "android31.0" ) ]
[ assembly: SupportedOSPlatform( "ios17.0" ) ]
