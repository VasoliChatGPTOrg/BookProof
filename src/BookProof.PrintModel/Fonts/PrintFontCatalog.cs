using System.Collections.Concurrent;
using System.Collections.Frozen;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The font families a print can set text in on this system (#592): the CSS generic families, which every print can use,
/// and the families the print engine finds installed, with the embedding rights each family's regular face states. The
/// settings inspector offers these families and reports, before printing, what the print would report about a stated one.
/// The rights of a family are read once, when first asked for.
/// </summary>
public sealed class PrintFontCatalog
{
    private readonly FrozenDictionary<string, string> _installed;
    private readonly Func<string, FontEmbeddingRights?> _readRights;
    private readonly ConcurrentDictionary<string, FontEmbeddingRights?> _rights = new( StringComparer.OrdinalIgnoreCase );

    /// <param name="installedFamilies">The families installed on this system, as the print engine names them.</param>
    /// <param name="readRights">Reads the rights of an installed family's regular face; null where they cannot be read.</param>
    public PrintFontCatalog( IEnumerable<string> installedFamilies, Func<string, FontEmbeddingRights?> readRights )
    {
        ArgumentNullException.ThrowIfNull( installedFamilies );
        ArgumentNullException.ThrowIfNull( readRights );
        Families =
        [
            .. installedFamilies
                .Where( family => family.Trim().Length > 0 )
                .Distinct( StringComparer.OrdinalIgnoreCase )
                .Order( StringComparer.OrdinalIgnoreCase )
        ];
        _installed = Families.ToFrozenDictionary( family => family, family => family, StringComparer.OrdinalIgnoreCase );
        _readRights = readRights;
    }

    /// <summary>A catalog without installed families, for a system where the engine cannot discover any.</summary>
    public static PrintFontCatalog Empty { get; } = new( [], _ => null );

    /// <summary>The installed families in alphabetical order, each once.</summary>
    public ImmutableArray<string> Families { get; }

    /// <summary>The CSS generic families a profile can name, each of which the engine resolves to an installed family.</summary>
    private static ImmutableArray<string> GenericFamilies { get; } = [ "serif", "sans-serif", "monospace" ];

    /// <summary>Whether a print can set text in the family without a fallback: a generic family or an installed one.</summary>
    public bool IsAvailable( string family )
    {
        ArgumentNullException.ThrowIfNull( family );
        var name = family.Trim();
        return GenericFamilies.Contains( name, StringComparer.OrdinalIgnoreCase ) || _installed.ContainsKey( name );
    }

    /// <summary>The embedding rights of an installed family's regular face; null for a generic or unknown family, or rights that cannot be read.</summary>
    public FontEmbeddingRights? Rights( string family )
    {
        ArgumentNullException.ThrowIfNull( family );
        var name = family.Trim();
        return _installed.TryGetValue( name, out var installed ) ? _rights.GetOrAdd( installed, _readRights ) : null;
    }

    /// <summary>
    /// What the print would report about a family a profile states, before it prints: that it is not installed, or that its
    /// license does not permit the subset embedding of a PDF. Empty for a family the print can use and embed.
    /// </summary>
    public ImmutableArray<string> Problems( string family )
    {
        ArgumentNullException.ThrowIfNull( family );
        var name = family.Trim();
        if ( name.Length == 0 )
            return [];
        if ( !IsAvailable( name ) )
            return [ ErrorText.Format( PrintModelText.PrintFontFamilyNotAvailable, name ) ];
        return Rights( name ) is { PermitsPdfSubsetEmbedding: false } rights ? [ RightsMessage( name, rights ) ] : [];
    }

    /// <summary>Why a font whose license states <paramref name="rights"/> may not be embedded in a PDF as this engine embeds fonts.</summary>
    public static string RightsMessage( string font, FontEmbeddingRights rights )
    {
        ArgumentNullException.ThrowIfNull( font );
        var reason = !rights.PermitsEmbedding ? PrintModelText.PrintFontLicenseForbidsEmbedding
            : !rights.PermitsSubsetting ? PrintModelText.PrintFontLicenseForbidsSubsetting
            : PrintModelText.PrintFontLicensePermitsBitmapsOnly;
        return ErrorText.Format( reason, font, rights );
    }
}
