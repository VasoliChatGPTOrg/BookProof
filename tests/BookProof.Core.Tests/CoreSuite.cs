using System.Xml.Linq;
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
        var anchor = new DocumentLocation( BookSide.Revision, "chapter.xhtml" )
        {
            SourceOffset = start,
            BlockIndex = first
        };
        var active = anchor with
        {
            SourceOffset = end,
            BlockIndex = last
        };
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

    // #643 and #675. The portable file format accepts 64 characters including the first and last.
    [ Fact ]
    public void PortableNameLengthBoundary()
    {
        Assert.Equal( 64, PortableIdentifier.MaximumLength );
        var longest = new string( 'x', PortableIdentifier.MaximumLength );
        Assert.True( PortableIdentifier.IsValid( longest ) );
        Assert.False( PortableIdentifier.IsValid( longest + "x" ) );
    }

    // #643. A feature dependency or embedded catalog would make feature edits rebuild the shared assembly.
    [ Fact ]
    public void ContractsStayIndependent()
    {
        var assembly = typeof( DocumentLocation ).Assembly;
        Assert.Empty( assembly.GetManifestResourceNames() );
        using var source = typeof( CoreSuite ).Assembly.GetManifestResourceStream( "CoreProject" )!;
        var project = XElement.Load( source );
        Assert.Empty( project.Descendants( "BookProofModuleReference" ) );
        Assert.Empty( project.Descendants( "ProjectReference" ) );
        Assert.Empty( project.Descendants( "PackageReference" ) );
    }

    // #643. Immutable values from separate modules must hash alike regardless of backing storage.
    [ Fact ]
    public void ContentBasedEquality()
    {
        ImmutableArray<int> first = [ 3, 7 ];
        ImmutableArray<int> second = [ 3, 7 ];
        Assert.True( ContentEquality.Same( first, second ) );
        Assert.Equal( ContentEquality.Hash( first ), ContentEquality.Hash( second ) );
        Assert.False( ContentEquality.Same( default, ImmutableArray<int>.Empty ) );
        Assert.False( ContentEquality.Same( first, [ 7, 3 ] ) );
    }

    // #643. Disposing a nested callback guard twice must leave its outer owner suppressed.
    [ Fact ]
    public void NestedSuppression()
    {
        var scope = new SuppressionScope();
        using ( scope.Enter() )
        {
            var nested = scope.Enter();
            nested.Dispose();
            nested.Dispose();
            Assert.True( scope.Suppressed );
        }
        Assert.False( scope.Suppressed );
    }
}
