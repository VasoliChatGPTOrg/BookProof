using System.Text.Json;
using Vipl.BookProof.ModuleBuild;

var root = Directory.GetCurrentDirectory();

var plan = JsonSerializer.Deserialize( Console.OpenStandardInput(), BuildJson.Default.ModulePlan ) ?? throw new InvalidDataException();

var store = new PackageStore( root, plan );

var composition = args switch
{
    [ "lock" ] => store.Materialize(),
    [ "verify" ] => store.Materialize( Path.Combine( root, ".bookproof", "incoming" ) ),
    _ => throw new ArgumentException( "Expected lock or verify." )
};

Console.WriteLine( $"Verified {composition.Modules.Length} packages." );
