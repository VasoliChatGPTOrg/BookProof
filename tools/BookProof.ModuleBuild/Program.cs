using System.Text.Json;
using Vipl.BookProof.ModuleBuild;

var root = Directory.GetCurrentDirectory();

var plan = JsonSerializer.Deserialize( Console.OpenStandardInput(), BuildJson.Default.ModulePlan ) ?? throw new InvalidDataException();

var store = new PackageStore( root, plan );

switch ( args )
{
    case [ "lock" or "verify" ]:
        var composition = store.Materialize( args[ 0 ] == "verify" ? Path.Combine( root, ".bookproof", "incoming" ) : null );
        Console.WriteLine( $"Verified {composition.Modules.Length} packages." );
        return;
    case [ "select" ]:
        Console.WriteLine( JsonSerializer.Serialize( store.SelectPackages(), BuildJson.Default.PackageHashes ) );
        return;
}

var module = plan.Modules.Single( item => item.Id == args[ 1 ] );

switch ( args )
{
    case [ "index", _, var origin ]:
        store.Index( module, origin );
        break;
    case [ "upstream", _ ]:
        Console.WriteLine( JsonSerializer.Serialize( store.Upstream( module, false ), BuildJson.Default.PackageHashes ) );
        break;
    case [ "status", _ ]:
        Console.WriteLine( store.Cached( module ) ? "true" : "false" );
        break;
    case [ "prepare", _ ]:
        store.Upstream( module, true );
        break;
    case [ "bind", _, var sourceCommit, var sourceHash ]:
        store.Bind( module, sourceCommit, sourceHash );
        break;
    case [ "retest", _ ]:
        Console.WriteLine( store.Retest( module ) );
        break;
    case [ "candidate", _, var commit ]:
        Console.WriteLine( store.Candidate( module, commit ) );
        break;
    case [ "promote", _, var revision, var hash ]:
        store.Promote( module, revision, hash );
        break;
    default:
        throw new ArgumentException( "Unknown module build command." );
}
