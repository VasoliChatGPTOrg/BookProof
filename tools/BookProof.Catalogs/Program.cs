using Vipl.BookProof.Catalogs;

// Rewrites every generated Serbian Cyrillic catalog under src/ from its Serbian Latin catalog, issue #521:
//     dotnet run --project tools/BookProof.Catalogs -c Release             rewrite the catalogs that differ
//     dotnet run --project tools/BookProof.Catalogs -c Release -- --check  exit 1 when one differs, writing nothing
var check = args.Contains( "--check" );

var root = Directory.GetCurrentDirectory();

while ( !File.Exists( Path.Combine( root, "BookProof.slnx" ) ) )
{
    root = Path.GetDirectoryName( root ) ?? throw new DirectoryNotFoundException( "Run the catalog generator inside the BookProof repository." );
}

var stale = 0;

foreach ( var catalog in SerbianCyrillicCatalog.Generate( Path.Combine( root, "src" ) )
    .Where( generated => !File.Exists( generated.CyrillicPath ) || File.ReadAllText( generated.CyrillicPath ) != generated.Text ) )
{
    stale ++;
    Console.WriteLine( ( check ? "Out of date: " : "Wrote " ) + Path.GetRelativePath( root, catalog.CyrillicPath ) );
    if ( !check )
    {
        File.WriteAllText( catalog.CyrillicPath, catalog.Text );
    }
}

return check && stale > 0 ? 1 : 0;
