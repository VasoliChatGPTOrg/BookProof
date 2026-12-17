using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed class CoreSuite
{
    // #643. Selection order must remain stable without an editor, DOM or book loader.
    [ Theory ]
    [ InlineData( 4, 6, 2, 1, SelectionDirection.Forward ) ]
    [ InlineData( 6, 4, 1, 2, SelectionDirection.Backward ) ]
    [ InlineData( null, null, 1, 2, SelectionDirection.Forward ) ]
    [ InlineData( null, null, 2, 1, SelectionDirection.Backward ) ]
    [ InlineData( null, null, 2, 2, SelectionDirection.None ) ]
    public void SelectionOrder( int? start, int? end, int first, int last, SelectionDirection expected )
    {
        var anchor = new DocumentLocation( BookSide.Revision, "chapter.xhtml" ) { SourceOffset = start, BlockIndex = first };
        var active = anchor with { SourceOffset = end, BlockIndex = last };
        Assert.Equal( expected, new DocumentSelection( anchor, active ).Direction );
    }

    // #643. Offsets from separate resources or revisions cannot be compared.
    [ Theory ]
    [ InlineData( BookSide.Original, "chapter.xhtml" ) ]
    [ InlineData( BookSide.Revision, "next.xhtml" ) ]
    public void SeparateDocuments( BookSide side, string path )
    {
        var anchor = new DocumentLocation( BookSide.Revision, "chapter.xhtml" );
        var active = new DocumentLocation( side, path, TextOffset: 10 );
        Assert.Equal( SelectionDirection.None, new DocumentSelection( anchor, active ).Direction );
    }

    // #643. Portable identifiers are shared between independent configuration readers.
    [ Theory ]
    [ InlineData( "en-US_2", true ) ]
    [ InlineData( "../book", false ) ]
    [ InlineData( "", false ) ]
    [ InlineData( null, false ) ]
    public void PortableNames( string? name, bool valid ) => Assert.Equal( valid, PortableIdentifier.IsValid( name ) );

    // #643. Core must resolve its own localized failure even when no application module is loaded.
    [ Theory ]
    [ InlineData( "sr-Latn" ) ]
    [ InlineData( "sr-Cyrl" ) ]
    public void ExportPathError( string language )
    {
        var key = nameof( ErrorText.CannotResolveTheExportPath );
        var translated = ErrorText.Lookup( key, CultureInfo.GetCultureInfo( language ) );
        Assert.NotEqual( ErrorText.Lookup( key, CultureInfo.InvariantCulture ), translated );
        Assert.Contains( "book.epub", ErrorText.Format( translated, "book.epub" ), StringComparison.Ordinal );
    }
}
