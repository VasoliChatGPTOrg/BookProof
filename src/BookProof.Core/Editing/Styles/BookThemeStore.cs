using System.Text;
using System.Text.Json;

namespace BookProof.Core;

internal static class BookThemeStore
{
    private const string Format = "BookProof book themes v1";
    private const string Stem = "Styles/bookproof-themes";
    private static readonly byte[] Header = Encoding.UTF8.GetBytes( "{\"Format\":\"" + Format + "\"," );

    internal sealed record Catalog( string Format, ImmutableArray<BookTheme> Themes );

    internal static ( string? Path, ImmutableArray<BookTheme> Themes ) Read( Book book )
    {
        foreach ( var ( path, bytes ) in book.Resources.Where( pair => pair.Key.EndsWith( EpubFormat.JsonExtension, StringComparison.Ordinal ) )
            .OrderBy( pair => pair.Key, StringComparer.Ordinal ) )
        {
            if ( !bytes.AsSpan().StartsWith( Header ) )
                continue;
            try
            {
                var data = JsonSerializer.Deserialize<Catalog>( bytes.AsSpan() );
                if ( data is null || data.Format != Format || data.Themes.IsDefault )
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
                throw new InvalidDataException( ErrorText.Format( ErrorText.DamagedBookThemes, path ), error );
            }
        }
        return ( null, [] );
    }

    internal static void Save( Book book, BookTheme theme )
    {
        if ( BookThemes.IsPreset( theme ) )
        {
            throw new BookOperationRefusedException( ErrorText.BuiltinBookThemesAreReadOnly );
        }
        var current = Read( book );
        if ( current.Themes.Any( entry => entry.Id != theme.Id && string.Equals( entry.Name, theme.Name, StringComparison.OrdinalIgnoreCase ) ) )
        {
            throw new BookOperationRefusedException( ErrorText.BookThemeNameAlreadyExists );
        }
        Write( book, current.Path, [ .. current.Themes.Where( entry => entry.Id != theme.Id ), theme ] );
    }

    internal static void Delete( Book book, BookTheme theme )
    {
        var current = Read( book );
        if ( BookThemes.IsPreset( theme ) || !current.Themes.Any( entry => entry.Id == theme.Id ) )
        {
            throw new BookOperationRefusedException( ErrorText.BuiltinBookThemesAreReadOnly );
        }
        Write( book, current.Path, [ .. current.Themes.Where( entry => entry.Id != theme.Id ) ] );
    }

    private static void Write( Book book, string? path, ImmutableArray<BookTheme> themes )
    {
        path ??= BookAssets.AvailablePath( book, Stem, EpubFormat.JsonExtension );
        var data = new Catalog( Format, [ .. themes.OrderBy( theme => theme.Id, StringComparer.Ordinal ) ] );
        book.Resources[ path ] = [ .. JsonSerializer.SerializeToUtf8Bytes( data ) ];
        BookAssets.Register( book, path, EpubFormat.Json, "bookproof-themes" );
    }
}
