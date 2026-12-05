using System.Collections.Concurrent;
using System.Text;
using PeachBrackets;
using PeachDrawing.Core;
using PeachDrawing.PDF;
using PeachDrawing.Text.Unicode;

namespace Vipl.BookProof.Print;

/// <summary>
/// The PDF render context one print layout draws with. It serves the book's own resources from the snapshot and nothing
/// from a network or a file system, gives the CSS generic families the installed fonts the engine itself would choose,
/// and remembers every resource it could not serve and every character no font has a glyph for, so the layout can
/// report them instead of printing an empty box or a missing image without a word.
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
    private readonly ConcurrentDictionary<int, byte> _missingCodePoints = new();
    private readonly ConcurrentDictionary<string, byte> _unavailableResources = new( StringComparer.Ordinal );

    internal BookRenderContext( BookSnapshot book, Uri documentBase, PrintStyles styles, ImmutableArray<PrintGenericFont> genericFonts )
    {
        _book = book;
        _styles = styles;
        BaseUri = documentBase;
        foreach ( var ( keyword, generic ) in FontDefaults.GenericFamilies )
        {
            AddFontFamilyMapping( keyword, FontSet.ResolveGeneric( generic, IsFontExists ) ?? FontDefaults.DefaultFamily );
        }

        // The profile's family for a generic keyword replaces the engine's choice only where that family is installed (#447).
        foreach ( var font in genericFonts.Where( font => IsFontExists( font.Family ) ) )
        {
            AddFontFamilyMapping( font.Keyword, font.Family );
        }
    }

    public override Uri? BaseUri { get; }

    /// <summary>The characters, by code point, that no font had a glyph for, in code point order.</summary>
    internal IEnumerable<int> MissingCodePoints => _missingCodePoints.Keys.Order();

    /// <summary>The resources the layout asked for that the book does not hold, by book path or remote address, in ordinal order.</summary>
    internal IEnumerable<string> UnavailableResources => _unavailableResources.Keys.Order( StringComparer.Ordinal );

    /// <summary>The address a book path is served at.</summary>
    internal static Uri ResourceUri( string path ) => new( BookBase, string.Join( '/', path.Split( '/' ).Select( Uri.EscapeDataString ) ) );

    /// <summary>The book path a resource address names, or null for an address outside the book.</summary>
    internal static string? BookPath( Uri uri ) => uri.IsAbsoluteUri && BookBase.IsBaseOf( uri ) ? Uri.UnescapeDataString( uri.AbsolutePath.TrimStart( '/' ) ) : null;

    /// <summary>An address as a person reads it: the book path of a resource of the book, otherwise the address itself.</summary>
    internal static string Describe( string address ) => Uri.TryCreate( address, UriKind.Absolute, out var uri ) && BookPath( uri ) is { } path ? path : address;

    public override ValueTask<RNetworkResponse?> GetResourceStream( Uri uri )
    {
        if ( uri.IsAbsoluteUri && uri.Scheme == DataScheme )
            return HostResourceLoader.LoadAsync( uri, allowNetwork: false, allowLocalFiles: false );
        if ( BookPath( uri ) is not { } path || !_book.TryGetResource( path, out var bytes ) )
        {
            _unavailableResources.TryAdd( Describe( uri.ToString() ), 0 );
            return default;
        }

        var mediaType = EpubFormat.MediaTypeFor( Path.GetExtension( path ).ToLowerInvariant() );
        if ( mediaType == StylesheetMediaType )
        {
            // The engine reads a linked stylesheet here, so the profile's style filters apply to what it is served.
            bytes = _styles.Stylesheet( bytes, path );
        }

        var headers = new Dictionary<string, string[]>( StringComparer.OrdinalIgnoreCase )
        {
            [ ContentTypeHeader ] = [ mediaType ]
        };
        return ValueTask.FromResult<RNetworkResponse?>( new( new MemoryStream( bytes.ToArray(), false ), headers ) );
    }

    protected override Font? CreateSystemFallbackFontForCodepointInt( double size, PaintFontStyle style, double weight, double stretch, double? obliqueSkewSinus, Rune codepoint,
        EmojiPresentation presentation, string? variations )
    {
        var font = base.CreateSystemFallbackFontForCodepointInt( size, style, weight, stretch, obliqueSkewSinus, codepoint, presentation, variations );
        if ( NeedsGlyph( codepoint ) && ( font is null || font.Typeface?.FamilyName == LastResortFamily ) )
        {
            _missingCodePoints.TryAdd( codepoint.Value, 0 );
        }
        return font;
    }

    /// <summary>Whether the character is drawn as a glyph; spaces, controls and format characters are laid out without one.</summary>
    private static bool NeedsGlyph( Rune codepoint ) => Rune.GetUnicodeCategory( codepoint ) is not ( System.Globalization.UnicodeCategory.Control
        or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.SpaceSeparator
        or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator );
}
