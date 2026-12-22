using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Vipl.BookProof.ModuleBuild;

// #703. Normalize only the SDK's revision suffix and deterministic module ID, in memory, for isolated analysis.
// The package, AssemblyInfo source on disk, compiler model, runtime hashes and verification receipts retain their bytes.
internal static class InspectionMetadata
{
    private const string InformationalVersion = "AssemblyInformationalVersionAttribute";

    internal static string Reference( string path, string revision )
    {
        using var stream = File.OpenRead( path );
        using var pe = new PEReader( stream );
        var reader = pe.GetMetadataReader();
        var metadata = pe.GetMetadata().GetContent().ToArray();
        ClearUnique( metadata, reader.GetGuid( reader.GetModuleDefinition().Mvid ).ToByteArray() );
        foreach ( var handle in reader.GetAssemblyDefinition().GetCustomAttributes() )
        {
            var attribute = reader.GetCustomAttribute( handle );
            if ( attribute.Constructor.Kind != HandleKind.MemberReference )
                continue;

            var parent = reader.GetMemberReference( ( MemberReferenceHandle ) attribute.Constructor ).Parent;
            if ( parent.Kind != HandleKind.TypeReference )
                continue;

            var type = reader.GetTypeReference( ( TypeReferenceHandle ) parent );
            if ( reader.GetString( type.Namespace ) != "System.Reflection" || reader.GetString( type.Name ) != InformationalVersion )
                continue;

            var value = reader.GetBlobReader( attribute.Value );
            if ( value.ReadUInt16() == 1 && value.ReadSerializedString() is { } version && HasRevision( version, revision ) )
            {
                ClearUnique( metadata, Encoding.UTF8.GetBytes( revision ) );
            }
        }
        return Convert.ToHexStringLower( SHA256.HashData( metadata ) );
    }

    private static void ClearUnique( Span<byte> bytes, ReadOnlySpan<byte> value )
    {
        var index = bytes.IndexOf( value );
        if ( index >= 0 && index == bytes.LastIndexOf( value ) )
        {
            bytes.Slice( index, value.Length ).Clear();
        }
    }

    private static bool HasRevision( string value, string revision ) =>
        revision.Length == 40 && revision.All( char.IsAsciiHexDigitLower ) && value.EndsWith( "+" + revision, StringComparison.Ordinal );

    internal static string Source( SyntaxTree tree, string revision )
    {
        var root = tree.GetRoot();
        var attributes = root.DescendantNodes().OfType<AttributeSyntax>().Where( attribute =>
            attribute.Name.ToString() == "System.Reflection." + InformationalVersion );
        foreach ( var attribute in attributes )
        {
            if ( attribute.ArgumentList?.Arguments is [ { Expression: LiteralExpressionSyntax expression } ]
                && HasRevision( expression.Token.ValueText, revision ) )
            {
                var token = SyntaxFactory.Literal( expression.Token.ValueText[ .. ^ revision.Length ] ).WithTriviaFrom( expression.Token );
                return SymbolIndex.Hash( root.ReplaceToken( expression.Token, token ).ToFullString() );
            }
        }
        return SymbolIndex.Hash( tree.ToString() );
    }
}
