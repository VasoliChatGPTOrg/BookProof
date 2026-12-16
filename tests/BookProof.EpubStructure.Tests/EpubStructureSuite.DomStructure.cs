namespace Vipl.BookProof.EpubStructure.Tests;

// #650 and #667. Preserve the original CoreSuite.DomStructure cases and assertions with their owner.
internal sealed partial class EpubStructureSuite
{
    private async Task DomStructure()
    {
        await Test( "The DOM outline lists the body elements with their depth, ID and classes, and finds an element's breadcrumb and children",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><section id='s' class='part main'><p>One <em>two</em></p><br/></section><p>Three</p></body></html>";
                var nodes = DomOutline.Read( source );
                Check( nodes.Select( node => ( node.Name, node.Depth ) ).SequenceEqual( new[]
                       {
                           ( "body", 0 ), ( "section", 1 ), ( "p", 2 ), ( "em", 3 ), ( "br", 2 ), ( "p", 1 )
                       } )
                       && nodes[ 1 ].Id == "s" && nodes[ 1 ].Classes == "part main",
                    "The outline did not list the body elements in document order" );
                Check( DomOutline.Breadcrumb( nodes, source.IndexOf( "two", StringComparison.Ordinal ) ).Select( node => node.Name ).SequenceEqual( new[] { "body", "section", "p", "em" } )
                       && DomOutline.Children( nodes, nodes[ 1 ] ).Select( node => node.Name ).SequenceEqual( new[] { "p", "br" } ),
                    "The breadcrumb or the children of an element were wrong" );
                return Task.CompletedTask;
            } );
    }
}
