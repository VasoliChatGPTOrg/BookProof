using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Formatting;

internal static partial class BookThemeStore
{
    private const string CatalogFormat = "BookProof book themes v1";
    private const string Stem = "Styles/bookproof-themes";
    private const string HeaderText = "{\"Format\":\"" + CatalogFormat + "\",";

    internal sealed record Catalog( string Format, ImmutableArray<BookTheme> Themes );

    internal static ( string? Path, ImmutableArray<BookTheme> Themes ) Read( Book book )
    {
        foreach ( var ( path, bytes ) in BookAssets.JsonCatalogs( book, HeaderText ) )
        {
            try
            {
                var data = JsonSerializer.Deserialize( bytes.AsSpan(), SavedThemeJson.Default.Catalog );
                if ( data is null || data.Format != CatalogFormat || data.Themes.IsDefault || SavedEntries.HasNullEntry( data.Themes ) )
                {
                    throw new JsonException();
                }
                var themes = data.Themes.Select( BookThemes.Validate ).ToImmutableArray();
                if ( themes.Any( BookThemes.IsPreset ) || themes.Select( theme => theme.Id ).Distinct( StringComparer.Ordinal ).Count() != themes.Length )
                {
                    throw new JsonException();
                }
                return ( path, themes );
            }
            catch ( JsonException error )
            {
                throw new InvalidDataException( ErrorText.Format( FormattingText.DamagedBookThemes, path ), error );
            }
        }
        return ( null, [] );
    }

    internal static void Save( Book book, BookTheme theme )
    {
        if ( BookThemes.IsPreset( theme ) )
        {
            throw new BookOperationRefusedException( FormattingText.BuiltinBookThemesAreReadOnly );
        }
        var current = Read( book );
        BookThemes.RequireAvailableName( theme, current.Themes );
        Write( book, current.Path, [ .. current.Themes.Where( entry => entry.Id != theme.Id ), theme ] );
    }

    internal static void Delete( Book book, BookTheme theme )
    {
        var current = Read( book );
        if ( BookThemes.IsPreset( theme ) || !current.Themes.Any( entry => entry.Id == theme.Id ) )
        {
            throw new BookOperationRefusedException( FormattingText.BuiltinBookThemesAreReadOnly );
        }
        Write( book, current.Path, [ .. current.Themes.Where( entry => entry.Id != theme.Id ) ] );
    }

    private static void Write( Book book, string? path, ImmutableArray<BookTheme> themes )
    {
        path ??= BookAssets.AvailablePath( book, Stem, EpubFormat.JsonExtension );
        var data = new Catalog( CatalogFormat, [ .. themes.OrderBy( theme => theme.Id, StringComparer.Ordinal ) ] );
        book.Resources[ path ] = [ .. JsonSerializer.SerializeToUtf8Bytes( data, ThemeJson.Default.Catalog ) ];
        BookAssets.Register( book, path, EpubFormat.Json, "bookproof-themes" );
    }

    [ JsonSerializable( typeof( Catalog ) ) ]
    private sealed partial class ThemeJson : JsonSerializerContext;

    /// <summary>Reads saved data under the <see cref="SavedEntries"/> policy: annotations and required parameters hold.</summary>
    [ JsonSourceGenerationOptions( RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true ) ]
    [ JsonSerializable( typeof( Catalog ) ) ]
    private sealed partial class SavedThemeJson : JsonSerializerContext;
}
