using System.Collections.Immutable;
using System.Globalization;
using Vipl.BookProof.Catalogs;
using Vipl.BookProof.Preferences;

// The interface catalogs under src/, issue #521 (docs/design/localization.md):
//     dotnet run --project tools/BookProof.Catalogs -c Release                          rewrite the generated Serbian Cyrillic catalogs that differ
//     dotnet run --project tools/BookProof.Catalogs -c Release -- --check               exit 1 when one differs, writing nothing
//     dotnet run --project tools/BookProof.Catalogs -c Release -- status                what every registered language has and lacks
//     dotnet run --project tools/BookProof.Catalogs -c Release -- missing <tag>         the keys a language lacks; exit 1 when there are any
//     dotnet run --project tools/BookProof.Catalogs -c Release -- problems <tag>        what is wrong with its text; exit 1 when anything is
//     dotnet run --project tools/BookProof.Catalogs -c Release -- export <tag> <file>   the missing entries as a numbered list
//     dotnet run --project tools/BookProof.Catalogs -c Release -- import <tag> <file>   write a translated list into languages/
//     dotnet run --project tools/BookProof.Catalogs -c Release -- import <tag> <file> <list>  the same for the answer to an earlier list
//     dotnet run --project tools/BookProof.Catalogs -c Release -- prune                 drop translations whose English entry is gone or takes other arguments
//     dotnet run --project tools/BookProof.Catalogs -c Release -- changes <list>        the entries that are new, gone or changed since a list
const int tagColumn = 14, nameColumn = 32;

var root = Directory.GetCurrentDirectory();

while ( !File.Exists( Path.Combine( root, "BookProof.slnx" ) ) )
{
    root = Path.GetDirectoryName( root ) ?? throw new DirectoryNotFoundException( "Run the catalog program inside the BookProof repository." );
}

var source = Path.Combine( root, "src" );

try
{
    return args switch
    {
        [] or [ "--check" ] => Generate( args.Length > 0 ),
        [ "status" ] => Status(),
        [ "missing", var tag ] => Report( InterfaceCatalog.All( source ).SelectMany( catalog => CatalogRules.Missing( catalog, Locale( tag ) ).Select( entry => $"{catalog.Name}.{entry.Key}" ) ) ),
        [ "problems", var tag ] => Report( CatalogRules.Problems( InterfaceCatalog.All( source ), Locale( tag ) ) ),
        [ "export", var tag, var file ] => Export( Locale( tag ), file ),
        [ "import", var tag, var file ] => Import( Locale( tag ), file, null ),
        [ "import", var tag, var file, var list ] => Import( Locale( tag ), file, list ),
        [ "prune" ] => Prune(),
        [ "changes", var list ] => Report( CatalogExchange.Changes( InterfaceCatalog.All( source ), File.ReadAllText( list ) ) ),
        _ => throw new InvalidDataException( "Unknown command: " + string.Join( ' ', args ) )
    };
}
catch ( InvalidDataException refusal )
{
    Console.Error.WriteLine( refusal.Message );
    return 2;
}

int Generate( bool check )
{
    var stale = SerbianCyrillicCatalog.Generate( source )
        .Where( generated => !File.Exists( generated.CyrillicPath ) || File.ReadAllText( generated.CyrillicPath ) != generated.Text )
        .ToArray();
    foreach ( var catalog in stale )
    {
        Console.WriteLine( ( check ? "Out of date: " : "Wrote " ) + Path.GetRelativePath( root, catalog.CyrillicPath ) );
        if ( !check )
        {
            File.WriteAllText( catalog.CyrillicPath, catalog.Text );
        }
    }
    return check && stale.Length > 0 ? 1 : 0;
}

int Status()
{
    var catalogs = InterfaceCatalog.All( source );
    var total = catalogs.Sum( catalog => catalog.English().Length );
    foreach ( var locale in InterfaceLocales.All )
    {
        var missing = catalogs.Sum( catalog => CatalogRules.Missing( catalog, locale ).Length );
        var state = missing == 0 ? "complete" : missing == total ? "none" : $"{missing} of {total} entries missing";
        Console.WriteLine( locale.Tag.PadRight( tagColumn ) + locale.EnglishName.PadRight( nameColumn ) + state );
    }
    return 0;
}

int Export( InterfaceLocale locale, string file )
{
    File.WriteAllText( file, CatalogExchange.Export( InterfaceCatalog.All( source ), locale ) );
    return 0;
}

int Import( InterfaceLocale locale, string file, string? list )
{
    var written = list is null
        ? CatalogExchange.Import( InterfaceCatalog.All( source ), locale, File.ReadAllText( file ) )
        : CatalogExchange.Import( InterfaceCatalog.All( source ), locale, File.ReadAllText( file ), File.ReadAllText( list ) );
    Console.WriteLine( written.ToString( CultureInfo.InvariantCulture ) );
    return 0;
}

int Prune()
{
    var catalogs = InterfaceCatalog.All( source );
    foreach ( var dropped in InterfaceLocales.All.SelectMany( locale => CatalogRules.Prune( catalogs, locale ) ) )
    {
        Console.WriteLine( dropped );
    }
    return 0;
}

static int Report( IEnumerable<string> findings )
{
    ImmutableArray<string> lines = [ .. findings ];
    foreach ( var line in lines )
    {
        Console.WriteLine( line );
    }
    return lines.Length > 0 ? 1 : 0;
}

static InterfaceLocale Locale( string tag ) =>
    InterfaceLocales.All.FirstOrDefault( locale => locale.Tag == tag ) ?? throw new InvalidDataException( "No registered interface language has the tag " + tag );
