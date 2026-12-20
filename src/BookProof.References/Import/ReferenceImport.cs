using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

public sealed record ReferenceImport( ImmutableArray<BibliographicItem> Items, int Invalid )
{
    private const string BibTexExtension = ".bib";
    private const string RisExtension = ".ris";
    private const string CslJsonExtension = ".json";

    internal static ImmutableArray<string> FilePatterns { get; } = [ "*" + BibTexExtension, "*" + RisExtension, "*" + CslJsonExtension ];

    private static readonly UTF8Encoding Utf8 = new( false, true );
    private static readonly byte[] Utf8Bom = [ 0xef, 0xbb, 0xbf ];

    public static ReferenceImport Parse( string filename, string library, ReadOnlyMemory<byte> bytes, CancellationToken ct = default )
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            if ( bytes.Span.StartsWith( Utf8Bom ) )
            {
                bytes = bytes[ Utf8Bom.Length .. ];
            }
            return Path.GetExtension( filename ).ToLowerInvariant() switch
            {
                BibTexExtension => BibTeXImport.Parse( Utf8.GetString( bytes.Span ), library, ct ),
                RisExtension => RisImport.Parse( Utf8.GetString( bytes.Span ), library, ct ),
                CslJsonExtension => ParseJson( bytes, library, ct ),
                _ => throw new InvalidDataException( ReferencesErrors.ReferenceImportFormat )
            };
        }
        catch ( Exception error ) when ( error is DecoderFallbackException or JsonException )
        {
            throw new InvalidDataException( ReferencesErrors.ReferenceImportMalformed, error );
        }
    }

    private static ReferenceImport ParseJson( ReadOnlyMemory<byte> bytes, string library, CancellationToken ct )
    {
        _ = Utf8.GetCharCount( bytes.Span );
        return CslJsonImport.Parse( bytes, library, ct );
    }

    public static string FileIdentity( string path ) => Fingerprint( Path.GetFullPath( path ) );

    public ReferenceImportPreview Preview( CitationLibrary target, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var existing = target.Items.ToDictionary( record => record.Key );
        var duplicates = 0;
        var conflicts = 0;
        var added = ImmutableArray.CreateBuilder<BibliographicItem>();
        foreach ( var group in Items.GroupBy( record => record.Key ) )
        {
            ct.ThrowIfCancellationRequested();
            var first = group.First();
            var combined = existing.TryGetValue( group.Key, out var previous ) ? group.Prepend( previous ) : group;
            if ( combined.Any( item => item != first ) )
            {
                conflicts += group.Count();
                continue;
            }

            if ( previous is null )
            {
                added.Add( first );
            }
            duplicates += group.Count() - ( previous is null ? 1 : 0 );
        }
        return new( added.ToImmutable(), duplicates, conflicts, Invalid );
    }

    internal static string Fingerprint( string value ) => Convert.ToHexString( SHA256.HashData( Encoding.UTF8.GetBytes( value ) ) );

    internal static BibliographicCreator Creator( string role, string value )
    {
        var separator = value.IndexOf( ',' );
        return separator < 0 ? new( role, Literal: value.Trim() ) :
            new( role, value[ .. separator ].Trim(), value[ ( separator + 1 ) .. ].Trim() );
    }
}

public sealed record ReferenceImportPreview( ImmutableArray<BibliographicItem> Added, int Duplicates, int Conflicts, int Invalid )
{
    private const int ShownTitles = 8;

    public bool CanImport => !Added.IsEmpty;

    public string Summary => ReferenceUiText.Format( ReferenceUiText.ReferenceImportSummary,
        Added.Length + Duplicates + Conflicts + Invalid, Added.Length, Duplicates, Conflicts, Invalid );

    public string Titles => string.Join( Environment.NewLine, Added.Take( ShownTitles ).Select( item => PreviewTitle( item.Metadata.Title ?? item.Key.Item ) ) );

    public CitationLibrary Apply( CitationLibrary target ) => target with
    {
        Items = target.Items.AddRange( Added )
    };

    private static string PreviewTitle( string title )
    {
        const int limit = 160;
        if ( title.Length <= limit )
            return title;
        var length = char.IsHighSurrogate( title[ limit - 2 ] ) ? limit - 2 : limit - 1;
        return title[ .. length ] + "…";
    }
}
