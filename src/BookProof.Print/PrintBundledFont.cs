namespace Vipl.BookProof.Print;

/// <summary>
/// A font a host ships with the application and hands to the print engine, for a platform without installed fonts such as
/// the WebAssembly head (#567). The layout can set text in it by its family name, and a CSS generic family the platform
/// cannot resolve falls back to the first bundled family instead of to a family that is not there.
/// </summary>
/// <param name="Family">The family name the layout knows the font by.</param>
/// <param name="Data">The TrueType, OpenType, WOFF or WOFF2 data of the font.</param>
public sealed record PrintBundledFont( string Family, ImmutableArray<byte> Data );
