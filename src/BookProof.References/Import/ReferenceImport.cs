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

    public ReferenceImportPreview Preview( CitationLibrary target, CancellationToken ct = default ) => Preview( target, false, ct );

    /// <summary>
    /// Compares the records with the target. With <paramref name="complete"/> a record that the target has without any publication detail, and
    /// otherwise equal, receives the details of the file: it was imported before records kept them (#428). Any other difference is a conflict.
    /// </summary>
    public ReferenceImportPreview Preview( CitationLibrary target, bool complete, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var existing = target.Items.ToDictionary( record => record.Key );
        var duplicates = 0;
        var conflicts = 0;
        var added = ImmutableArray.CreateBuilder<BibliographicItem>();
        var completed = ImmutableArray.CreateBuilder<BibliographicItem>();
        foreach ( var group in Items.GroupBy( record => record.Key ) )
        {
            ct.ThrowIfCancellationRequested();
            var first = group.First();
            if ( complete && existing.TryGetValue( group.Key, out var older ) && Completes( older, first ) && group.All( item => item == first ) )
            {
                completed.Add( first );
                duplicates += group.Count() - 1;
                continue;
            }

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
        return new( added.ToImmutable(), duplicates, conflicts, Invalid )
        {
            Completed = completed.ToImmutable()
        };
    }

    private static bool Completes( BibliographicItem older, BibliographicItem read ) => !older.Metadata.StatesPublication && read.Metadata.StatesPublication &&
        older == read with
        {
            Metadata = read.Metadata.WithoutPublication()
        };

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

    /// <summary>The records that replace older copies of themselves without publication details.</summary>
    public ImmutableArray<BibliographicItem> Completed { get; init; } = [];

    /// <summary>The records that an import writes.</summary>
    public int Written => Added.Length + Completed.Length;

    public bool CanImport => Written > 0;

    public string Summary
    {
        get
        {
            var counts = ReferenceUiText.Format( ReferenceUiText.ReferenceImportSummary, Written + Duplicates + Conflicts + Invalid, Added.Length, Duplicates, Conflicts, Invalid );
            return Completed.IsEmpty ? counts : counts + " " + ReferenceUiText.Format( ReferenceUiText.ReferenceImportCompletes, Completed.Length );
        }
    }

    public string Titles => string.Join( Environment.NewLine, Added.Concat( Completed ).Take( ShownTitles ).Select( item => PreviewTitle( item.Metadata.Title ?? item.Key.Item ) ) );

    public CitationLibrary Apply( CitationLibrary target ) => target with
    {
        Items = [ .. target.Items.Select( item => Completed.FirstOrDefault( record => record.Key == item.Key ) ?? item ), .. Added ]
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
