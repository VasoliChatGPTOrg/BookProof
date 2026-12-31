using System.Collections.Concurrent;
using System.Globalization;
using PeachBrackets;
using PeachDrawing.Core;
using PeachDrawing.PDF;
using PeachDrawing.Text;
using PeachDrawing.Text.Unicode;

namespace Vipl.BookProof.Print;

/// <summary>
/// The PDF render context one print layout draws with. It serves the book's own resources from the snapshot and nothing
/// from a network or a file system, gives the CSS generic families the installed fonts the engine itself would choose,
/// and remembers every resource it could not serve and every character no font has a glyph for, so the layout can
/// report them instead of printing an empty box or a missing image without a word.
/// Issue #592 (license-aware embedding): it serves no font file of the book whose license forbids the PDF's subset
/// embedding, and remembers every face the layout set text in, so the print can report an installed font whose license
/// forbids it instead of claiming an embedding the license does not grant. A generic family the profile maps to a family
/// the book itself brings is mapped once the book's font is added. Issue #567: a host without installed fonts hands it
/// bundled fonts, which the generic families and the default family fall back to. Issue #688: it serves an obfuscated font
/// of the book in the form the engine can load, and remembers the font files that gave no face.
/// </summary>
internal sealed class BookRenderContext : PdfRenderContext
{
    private const string ContentTypeHeader = "Content-Type";
    private const string DataScheme = "data";
    private const string StylesheetMediaType = "text/css";

    /// <summary>
    /// Apple's last-resort font: it covers every code point with a glyph that only shows the block the character belongs
    /// to, so a character only it covers has no real glyph.
    /// </summary>
    private const string LastResortFamily = "LastResort";

    private static readonly Uri BookBase = new( EpubFormat.DocumentBase );

    private readonly BookSnapshot _book;
    private readonly PrintStyles _styles;
    private readonly PrintStyleUses _uses;
    private readonly ObfuscatedFonts _obfuscatedFonts;
    private readonly ConcurrentDictionary<int, byte> _missingCodePoints = new();
    private readonly ConcurrentDictionary<string, byte> _unavailableResources = new( StringComparer.Ordinal );
    private readonly ConcurrentDictionary<string, FontEmbeddingRights?> _bookFonts = new( StringComparer.Ordinal );
    private readonly ConcurrentDictionary<string, DeclaredFace> _fontsNotLoaded = new( StringComparer.Ordinal );
    private readonly ConcurrentDictionary<DeclaredFace, byte> _loadedFaces = new();
    private readonly ConcurrentDictionary<Typeface, byte> _usedTypefaces = new();
    private readonly Dictionary<string, FontEmbeddingRights?> _bundledFonts = new( StringComparer.OrdinalIgnoreCase );
    private ImmutableArray<PrintGenericFont> _pendingGenericFonts = [];

    private BookRenderContext( BookSnapshot book, PrintFlow flow, PrintStyles styles )
    {
        _book = book;
        _styles = styles;
        _uses = flow.StyleUses;
        _obfuscatedFonts = ObfuscatedFonts.Of( book.Resources, book.Metadata );
        BaseUri = flow.BaseUri;
    }

    /// <summary>
    /// The context of one print layout. The host's bundled fonts are added first (#567), so that a generic family the
    /// platform cannot resolve, and the engine's default family where it is not installed, fall back to the first of them.
    /// </summary>
    internal static async Task<BookRenderContext> CreateAsync( BookSnapshot book, PrintFlow flow, PrintStyles styles, ImmutableArray<PrintGenericFont> genericFonts,
        ImmutableArray<PrintBundledFont> bundledFonts )
    {
        var context = new BookRenderContext( book, flow, styles );
        foreach ( var font in bundledFonts )
        {
            context._bundledFonts.TryAdd( font.Family, FontEmbeddingRights.Read( font.Data.AsSpan() ) );
            await context.AddFont( new MemoryStream( [ .. font.Data ], false ), font.Family );
        }

        context.MapGenericFamilies( genericFonts, bundledFonts.IsEmpty ? null : bundledFonts[ 0 ].Family );
        return context;
    }

    private void MapGenericFamilies( ImmutableArray<PrintGenericFont> genericFonts, string? bundledFallback )
    {
        var fallback = bundledFallback ?? FontDefaults.DefaultFamily;
        foreach ( var ( keyword, generic ) in FontDefaults.GenericFamilies )
        {
            AddFontFamilyMapping( keyword, FontSet.ResolveGeneric( generic, IsFontExists ) ?? fallback );
        }

        if ( bundledFallback is not null && !IsFontExists( FontDefaults.DefaultFamily ) )
        {
            AddFontFamilyMapping( FontDefaults.DefaultFamily, bundledFallback );
        }

        // The profile's family for a generic keyword replaces the engine's choice only where that family is installed (#447)
        // or bundled (#567) or, once the book's font of that family is added, where the book brings it (#592).
        foreach ( var font in genericFonts.Where( font => IsRegisteredFontFamily( font.Family ) ) )
        {
            AddFontFamilyMapping( font.Keyword, font.Family );
        }

        _pendingGenericFonts = [ .. genericFonts.Where( font => !IsRegisteredFontFamily( font.Family ) ) ];

        // A book that names Times New Roman or Courier New is set in the installed or bundled family of the same widths where the named one is missing
        // (#447). This comes last, because the engine follows one mapping only: a generic family must not lead to a name that is itself replaced.
        FontDefaults.ReplaceMissingFamilies( this );
    }

    public override Uri? BaseUri { get; }

    /// <summary>The characters, by code point, that no font had a glyph for, in code point order.</summary>
    internal IEnumerable<int> MissingCodePoints => _missingCodePoints.Keys.Order();

    /// <summary>The resources the layout asked for that the book does not hold, by book path or remote address, in ordinal order.</summary>
    internal IEnumerable<string> UnavailableResources => _unavailableResources.Keys.Order( StringComparer.Ordinal );

    /// <summary>
    /// The font files of the book the layout asked for, by book path, with the rights their licenses state; null rights are unreadable. A
    /// file the engine could not load is not among them, because the print does not use it.
    /// </summary>
    internal IEnumerable<( string Path, FontEmbeddingRights? Rights )> BookFonts => _bookFonts
        .Where( font => !_fontsNotLoaded.ContainsKey( font.Key ) )
        .OrderBy( font => font.Key, StringComparer.Ordinal )
        .Select( font => ( font.Key, font.Value ) );

    /// <summary>
    /// The font files of the book the engine could not load, in ordinal order of their book paths, whose face no other file gave either. The
    /// text of such a face is set in a fallback font.
    /// </summary>
    internal IEnumerable<string> FontsNotLoaded => _fontsNotLoaded.Where( font => !_loadedFaces.ContainsKey( font.Value ) )
        .Select( font => font.Key )
        .Order( StringComparer.Ordinal );

    /// <summary>
    /// The faces the layout set text in, each with the rights its license states, in the order of their names. A face whose
    /// data the engine does not hand out has null rights.
    /// </summary>
    internal ImmutableArray<PrintFontUse> UsedFonts() =>
    [
        .. _usedTypefaces.Keys
            .Select( typeface => new PrintFontUse( typeface.FamilyName, typeface.FullName, FontSet.TryGetFontData( typeface.FullName, out var data ) ? FontEmbeddingRights.Read( data.Span ) : BundledRights( typeface ) ) )
            .Distinct()
            .OrderBy( font => font.Face, StringComparer.Ordinal )
            .ThenBy( font => font.Family, StringComparer.Ordinal )
    ];

    /// <summary>The rights of a bundled face (#567), whose data the engine's installed font set does not hold; null for any other face.</summary>
    private FontEmbeddingRights? BundledRights( Typeface typeface ) => _bundledFonts.GetValueOrDefault( typeface.FamilyName );

    /// <summary>The address a book path is served at.</summary>
    internal static Uri ResourceUri( string path ) => new( BookBase, string.Join( '/', path.Split( '/' ).Select( Uri.EscapeDataString ) ) );

    /// <summary>The book path a resource address names, or null for an address outside the book.</summary>
    private static string? BookPath( Uri uri ) => uri.IsAbsoluteUri && BookBase.IsBaseOf( uri ) ? Uri.UnescapeDataString( uri.AbsolutePath.TrimStart( '/' ) ) : null;

    /// <summary>An address as a person reads it: the book path of a resource of the book, otherwise the address itself.</summary>
    internal static string Describe( string address ) => Uri.TryCreate( address, UriKind.Absolute, out var uri ) && BookPath( uri ) is { } path ? path : address;

    public override ValueTask<RNetworkResponse?> GetResourceStream( Uri uri )
    {
        if ( uri is { IsAbsoluteUri: true, Scheme: DataScheme } )
            return HostResourceLoader.LoadAsync( uri, allowNetwork: false, allowLocalFiles: false );
        if ( BookPath( uri ) is not { } path || !_book.TryGetResource( path, out var bytes ) )
        {
            _unavailableResources.TryAdd( Describe( uri.ToString() ), 0 );
            return default;
        }

        bytes = _obfuscatedFonts.Readable( path, bytes );
        if ( FontEmbeddingRights.IsFontData( bytes.AsSpan() ) )
        {
            var rights = _bookFonts.GetOrAdd( path, static ( _, contents ) => FontEmbeddingRights.Read( contents.AsSpan() ), bytes );
            if ( rights is { PermitsPdfSubsetEmbedding: false } )
                return default;
        }

        var mediaType = EpubFormat.MediaTypeFor( Path.GetExtension( path ).ToLowerInvariant() );
        if ( mediaType == StylesheetMediaType )
        {
            // The engine reads a linked stylesheet here, so the profile's style filters apply to what it is served, for the documents its address names.
            bytes = _styles.Stylesheet( bytes, path, css => _uses.Stylesheet( css, PrintStyleUses.UseOf( uri ) ) );
        }

        var headers = new Dictionary<string, string[]>( StringComparer.OrdinalIgnoreCase )
        {
            [ ContentTypeHeader ] = [ mediaType ]
        };
        return ValueTask.FromResult<RNetworkResponse?>( new( new BookResourceStream( path, bytes ), headers ) );
    }

    /// <summary>
    /// Remembers which file of the book gave no face and which face was loaded. The engine tries the files a rule names one after another:
    /// it refuses a format it does not know, and throws for a file it cannot read.
    /// </summary>
    protected override async ValueTask<bool> AddFontFromStream( string fontFamilyName, Stream stream, string? format, FontFaceDescriptors descriptors = default,
        IReadOnlyList<RuneInterval>? unicodeRanges = null )
    {
        var face = new DeclaredFace( fontFamilyName, descriptors, unicodeRanges );
        var loaded = false;
        try
        {
            loaded = await base.AddFontFromStream( fontFamilyName, stream, format, descriptors, unicodeRanges );
            return loaded;
        }
        finally
        {
            if ( loaded )
            {
                _loadedFaces.TryAdd( face, 0 );
            }
            else if ( stream is BookResourceStream { Path: var path } )
            {
                _fontsNotLoaded.TryAdd( path, face );
            }
        }
    }

    protected override Font CreateFontInt( string family, double size, PaintFontStyle style, double weight = 400, double stretch = 100, double? obliqueSkewSinus = null,
        string? variations = null ) => Used( base.CreateFontInt( family, size, style, weight, stretch, obliqueSkewSinus, variations ) );

    /// <summary>A registered family is matched by its name, as the engine's own context does, so that the face it gives is remembered.</summary>
    protected override Font CreateFontInt( FontFamily family, double size, PaintFontStyle style, double weight = 400, double stretch = 100, double? obliqueSkewSinus = null,
        string? variations = null ) => CreateFontInt( family.Name, size, style, weight, stretch, obliqueSkewSinus, variations );

    protected override Font? CreateFontForCodepointInt( string family, double size, PaintFontStyle style, double weight, double stretch, double? obliqueSkewSinus, Rune codepoint,
        string? variations ) => Used( base.CreateFontForCodepointInt( family, size, style, weight, stretch, obliqueSkewSinus, codepoint, variations ) );

    /// <summary>Maps a generic family the profile names to a family the book brings, once the book's font of that family is added (#592).</summary>
    protected override void OnFontFamilyAdded( string familyName )
    {
        foreach ( var font in _pendingGenericFonts.Where( font => string.Equals( font.Family, familyName, StringComparison.OrdinalIgnoreCase ) ) )
        {
            AddFontFamilyMapping( font.Keyword, familyName );
        }
    }

    /// <summary>Remembers the face of a font the layout sets text in.</summary>
    private TFont Used<TFont>( TFont font ) where TFont : Font?
    {
        if ( font?.Typeface is { } typeface )
        {
            _usedTypefaces.TryAdd( typeface, 0 );
        }

        return font;
    }

    protected override Font? CreateSystemFallbackFontForCodepointInt( double size, PaintFontStyle style, double weight, double stretch, double? obliqueSkewSinus, Rune codepoint,
        EmojiPresentation presentation, string? variations )
    {
        var font = base.CreateSystemFallbackFontForCodepointInt( size, style, weight, stretch, obliqueSkewSinus, codepoint, presentation, variations );
        if ( NeedsGlyph( codepoint ) && ( font is null || font.Typeface?.FamilyName == LastResortFamily ) )
        {
            _missingCodePoints.TryAdd( codepoint.Value, 0 );
        }
        return Used( font );
    }

    /// <summary>Whether the character is drawn as a glyph; spaces, controls and format characters are laid out without one.</summary>
    private static bool NeedsGlyph( Rune codepoint ) => Rune.GetUnicodeCategory( codepoint ) is not ( UnicodeCategory.Control
        or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator );

    /// <summary>The face a <c>@font-face</c> rule declares. The engine reads the character ranges once for each rule, so the list tells two rules apart.</summary>
    private sealed record DeclaredFace( string Family, FontFaceDescriptors Descriptors, IReadOnlyList<RuneInterval>? Ranges );

    /// <summary>The bytes of a resource of the book, with the path they come from.</summary>
    private sealed class BookResourceStream( string path, ImmutableArray<byte> bytes ) : MemoryStream( [ .. bytes ], false )
    {
        internal string Path { get; } = path;
    }
}
