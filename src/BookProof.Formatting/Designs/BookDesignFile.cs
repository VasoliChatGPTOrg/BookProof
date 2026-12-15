using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Formatting;

/// <summary>A named color palette carried beside a design: paper, text, heading, accent and link colors.</summary>
public sealed record BookDesignPalette( string Name, ImmutableArray<string> Colors );

/// <summary>A portable book design: the definition's name and styles, and an independent optional palette.</summary>
/// <summary>What importing a design file adds: the definition under a name that collides with nothing, and the name it replaced if any.</summary>
public sealed record BookDesignImport( BookTheme Design, BookDesignPalette? Palette, string? CollidedName );

public sealed record BookDesignDocument( string Format, int Version, string Name, ImmutableArray<NamedStyleSnapshot> Styles, BookDesignPalette? Palette = null );

/// <summary>
/// Writes and reads portable book design files. The file keeps the definition's CSS declarations as they are and names its format and
/// version, so a reader refuses a file it does not understand instead of guessing.
/// </summary>
public static partial class BookDesignFile
{
    private const string FormatName = "bookproof-book-design";
    private const int CurrentVersion = 1;
    public const string FileExtension = ".bpdesign";
    private const int PaletteColors = 5;

    private static string Serialize( BookTheme design, BookDesignPalette? palette )
    {
        var valid = BookThemes.Validate( design );
        return JsonSerializer.Serialize( new BookDesignDocument( FormatName, CurrentVersion, BookThemes.DisplayName( valid ), valid.Styles, Validated( palette ) ), DesignJson.Default.BookDesignDocument );
    }

    /// <summary>Reads a design file into a new saved definition with a fresh identity, refusing another format, version or invalid styles.</summary>
    public static ( BookTheme Design, BookDesignPalette? Palette ) Parse( string json )
    {
        BookDesignDocument? document;
        try
        {
            document = JsonSerializer.Deserialize( json, DesignJson.Default.BookDesignDocument );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( FormattingText.TheBookDesignFileCannotBeRead, error );
        }

        if ( document is null || document.Format != FormatName || document.Styles.IsDefault )
        {
            throw new InvalidDataException( FormattingText.TheBookDesignFileCannotBeRead );
        }

        if ( document.Version != CurrentVersion )
        {
            throw new InvalidDataException( ErrorText.Format( FormattingText.UnsupportedBookDesignVersion, document.Version ) );
        }

        var design = BookThemes.Validate( new BookTheme( BookThemes.NewId(), document.Name, document.Styles ) );
        return ( design, Validated( document.Palette ) );
    }

    /// <summary>Previews importing a parsed design into the book: a colliding name gets the first free numbered variant.</summary>
    public static BookDesignImport PreviewImport( Book book, BookTheme design, BookDesignPalette? palette )
    {
        var saved = BookThemes.Catalog( book ).Where( theme => !BookThemes.IsPreset( theme ) ).ToArray();
        var name = design.Name;
        for ( var suffix = 2; !BookThemes.IsAvailableName( design with
        {
            Name = name
        }, saved ); suffix ++ )
        {
            name = ErrorText.Format( FormattingText.NumberedBookDesignName, design.Name, suffix );
        }

        return new( design with
        {
            Name = name
        }, palette, name == design.Name ? null : design.Name );
    }

    public static Task WriteAsync( BookTheme design, BookDesignPalette? palette, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, Serialize( design, palette ), protectedPaths,
            FormattingText.ChooseBookDesignDestination, FormattingText.TheBookDesignFileMustUseADifferentPath, ct );

    private static bool IsHexColor( string color ) => color is [ '#', .. var digits ] && digits.Length is 3 or 6 && digits.All( Uri.IsHexDigit );

    internal static BookDesignPalette? ValidatePalette( BookDesignPalette? palette ) => Validated( palette );

    private static BookDesignPalette? Validated( BookDesignPalette? palette )
    {
        if ( palette is null )
            return null;
        if ( string.IsNullOrWhiteSpace( palette.Name ) || palette.Colors.IsDefault || palette.Colors.Length != PaletteColors
            || SavedEntries.HasNullEntry( palette.Colors ) || !palette.Colors.All( IsHexColor ) )
        {
            throw new InvalidDataException( FormattingText.TheBookDesignPaletteIsInvalid );
        }

        return palette with
        {
            Name = palette.Name.Trim()
        };
    }

    [ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true ) ]
    [ JsonSerializable( typeof( BookDesignDocument ) ) ]
    private sealed partial class DesignJson : JsonSerializerContext;
}
