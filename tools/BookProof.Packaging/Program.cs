using Vipl.BookProof.Packaging;

if ( args is not [ var runtime, var version, var publish, var output ] )
{
    Console.Error.WriteLine( "Usage: BookProof.Packaging <runtime> <version> <publish-directory> <output-directory>" );
    return 2;
}

Console.WriteLine( new DesktopPackage( Directory.GetCurrentDirectory() ).Create( runtime, version, publish, output ) );

return 0;
