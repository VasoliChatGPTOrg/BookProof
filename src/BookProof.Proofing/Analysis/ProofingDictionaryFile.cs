using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Proofing;

public sealed record ProofingDictionaryImport( string Language, string Encoding, int InputCount, int Duplicates, ImmutableArray<ProofingTerm> Terms );

/// <summary>Reads and validates the portable versioned dictionary before proposing any changes.</summary>
public static partial class ProofingDictionaryFile
{
    public const string FileExtension = ".bookproofdict";
    private const int CurrentVersion = 1;
    public const int MaximumBytes = 4 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new( false, true );
    private static readonly UnicodeEncoding Utf16Le = new( false, true, true );
    private static readonly UnicodeEncoding Utf16Be = new( true, true, true );

    private sealed record Document( int Version, string? Language, string?[]? Terms );

    public static Task WriteAsync( string destination, string language, IEnumerable<ProofingTerm> dictionary,
        IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        var tag = LanguageTag.Normalize( language );
        var terms = dictionary
            .Where( entry => entry.Language.Equals( tag, StringComparison.OrdinalIgnoreCase ) )
            .Select( entry => ProofingTerm.Create( tag, entry.Text ).Text )
            .Distinct( StringComparer.OrdinalIgnoreCase )
            .Order( StringComparer.Ordinal )
            .ToArray();
        var text = JsonSerializer.Serialize( new Document( CurrentVersion, tag, terms ), DictionaryJson.Default.Document );
        if ( Utf8.GetByteCount( text ) > MaximumBytes )
        {
            throw new InvalidDataException( ProofingText.ProofingDictionaryFileSize );
        }
        return OutputFile.WriteTextAsync( destination, FileExtension, text, protectedPaths,
            ProofingText.ChooseProofingDictionaryFile, ProofingText.ProofingDictionaryCannotReplaceInput, ct );
    }

    public static ProofingDictionaryImport Parse( ReadOnlySpan<byte> bytes )
    {
        if ( bytes.Length is 0 or > MaximumBytes )
        {
            throw new InvalidDataException( ProofingText.ProofingDictionaryFileSize );
        }
        try
        {
            Encoding encoding = bytes.StartsWith( Utf16Le.Preamble ) ? Utf16Le : bytes.StartsWith( Utf16Be.Preamble ) ? Utf16Be : Utf8;
            var signature = encoding is UTF8Encoding ? Encoding.UTF8.Preamble : encoding.Preamble;
            var data = bytes.StartsWith( signature ) ? bytes[ signature.Length .. ] : bytes;
            var dictionary = JsonSerializer.Deserialize( encoding.GetString( data ), DictionaryJson.Default.Document );
            if ( dictionary is not { Version: CurrentVersion, Language: { } language, Terms: { } entries } )
            {
                throw new InvalidDataException( ProofingText.InvalidProofingDictionaryFile );
            }
            var normalizedLanguage = LanguageTag.Normalize( language );
            var unique = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            var terms = ImmutableArray.CreateBuilder<ProofingTerm>();
            foreach ( var entry in entries )
            {
                var term = ProofingTerm.Create( normalizedLanguage, entry ?? "" );
                if ( unique.Add( term.Text ) )
                {
                    terms.Add( term );
                }
            }
            return new( normalizedLanguage, encoding.WebName.ToUpperInvariant(), entries.Length, entries.Length - terms.Count, terms.ToImmutable() );
        }
        catch ( Exception error ) when ( error is JsonException or DecoderFallbackException )
        {
            throw new InvalidDataException( ProofingText.InvalidProofingDictionaryFile, error );
        }
    }

    [ JsonSourceGenerationOptions( JsonSerializerDefaults.Web ) ]
    [ JsonSerializable( typeof( Document ) ) ]
    private sealed partial class DictionaryJson : JsonSerializerContext;
}
