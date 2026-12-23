using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace Vipl.BookProof.ModuleBuild;

internal sealed class PackageVerifier( string root )
{
    internal const string RepositoryUrl = "https://github.com/VasoliChatGPTOrg/BookProof";
    internal const string Readme = "build/module-package/README.md";

    internal static IReadOnlyList<string> Documents { get; } = [ Readme, "LICENSE", "THIRD-PARTY-NOTICES.md" ];

    internal static string Hash( string path )
    {
        using var stream = File.OpenRead( path );
        return Convert.ToHexStringLower( SHA256.HashData( stream ) );
    }

    internal void Verify( string path, Module module, string commit )
    {
        if ( commit.Length is not ( 40 or 64 ) || !commit.All( char.IsAsciiHexDigitLower ) )
        {
            throw new InvalidDataException( $"Invalid source commit for {module.Id}" );
        }

        using var archive = ZipFile.OpenRead( path );
        foreach ( var asset in module.Assets )
        {
            if ( UniqueEntry( archive, asset ).Length == 0 )
            {
                throw new InvalidDataException( $"Empty package asset {asset}" );
            }
        }

        foreach ( var document in Documents )
        {
            var entry = UniqueEntry( archive, Path.GetFileName( document ) );
            var expected = File.ReadAllBytes( Path.Combine( root, document ) );
            using var stream = entry.Open();
            if ( expected.Length == 0 || entry.Length != expected.Length || !Matches( stream, expected ) )
            {
                throw new InvalidDataException( $"Incorrect package document {document}" );
            }
        }

        var manifests = archive.Entries.Where( item => item.FullName.EndsWith( ".nuspec", StringComparison.OrdinalIgnoreCase ) ).ToArray();
        if ( manifests.Length != 1 )
        {
            throw new InvalidDataException( $"Expected one manifest in {module.FileName}" );
        }
        using var manifest = manifests[ 0 ].Open();
        VerifyManifest( XElement.Load( manifest ), module, commit );
    }

    private static bool Matches( Stream stream, byte[] expected )
    {
        var actual = new byte[ expected.Length ];
        stream.ReadExactly( actual );
        return actual.AsSpan().SequenceEqual( expected ) && stream.ReadByte() == - 1;
    }

    private static ZipArchiveEntry UniqueEntry( ZipArchive archive, string name )
    {
        var entries = archive.Entries.Where( item => item.FullName.Equals( name, StringComparison.OrdinalIgnoreCase ) ).ToArray();
        if ( entries.Length != 1 || entries[ 0 ].FullName != name )
        {
            throw new InvalidDataException( $"Missing or ambiguous package entry {name}" );
        }
        return entries[ 0 ];
    }

    private void VerifyManifest( XElement manifest, Module module, string commit )
    {
        var ns = manifest.Name.Namespace;
        var metadata = manifest.Elements( ns + "metadata" ).Single();
        var repository = metadata.Elements( ns + "repository" ).Single();
        var license = metadata.Elements( ns + "license" ).Single();
        var expression = XElement.Load( Path.Combine( root, "Directory.Build.props" ) )
            .Elements( "PropertyGroup" ).Elements( "PackageLicenseExpression" ).Single().Value;
        if ( !metadata.Elements( ns + "id" ).Single().Value.Equals( module.Id, StringComparison.OrdinalIgnoreCase )
            || !metadata.Elements( ns + "version" ).Single().Value.Equals( module.Version, StringComparison.OrdinalIgnoreCase )
            || metadata.Elements( ns + "readme" ).Single().Value != Path.GetFileName( Readme )
            || ( string? ) license.Attribute( "type" ) != "expression" || string.IsNullOrWhiteSpace( expression ) || license.Value != expression
            || ( string? ) repository.Attribute( "type" ) != "git" || ( string? ) repository.Attribute( "url" ) != RepositoryUrl
            || ( string? ) repository.Attribute( "commit" ) != commit )
        {
            throw new InvalidDataException( $"Invalid manifest or source provenance for {module.Id}" );
        }

        var versions = new Dictionary<string, string>( module.ResolvedDependencies, StringComparer.OrdinalIgnoreCase );
        foreach ( var dependency in metadata.Elements( ns + "dependencies" ).Descendants( ns + "dependency" ) )
        {
            var id = ( string? ) dependency.Attribute( "id" ) ?? "";
            if ( id.StartsWith( "BookProof.Module.", StringComparison.OrdinalIgnoreCase ) &&
                ( !versions.TryGetValue( id, out var version ) ||
                    !string.Equals( ( string? ) dependency.Attribute( "version" ), $"[{version}]", StringComparison.OrdinalIgnoreCase ) ) )
            {
                throw new InvalidDataException( $"Unlocked dependency {id} in {module.Id}" );
            }
        }
    }
}
