using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Catalog.TestFixtures;

/// <summary>Runtime satellite checks shared only by the package hosts that own translated feature catalogs.</summary>
public static partial class SerbianCatalogChecks
{
    // #521, #653 and #659. Keep the nonempty catalogs, exact placeholder indices and parse checks from
    // GuiSuite.InterfaceLanguage, plus both scripts, nonblank templates and argument counts from 75f62155.
    public static Task Verify( ResourceManager catalog )
    {
        var neutral = RequiredSet( catalog, CultureInfo.InvariantCulture );
        foreach ( var language in new[] { "sr-Cyrl", "sr-Latn" } )
        {
            var translated = RequiredSet( catalog, CultureInfo.GetCultureInfo( language ) );
            var entries = 0;
            foreach ( DictionaryEntry entry in neutral )
            {
                var key = ( string ) entry.Key;
                var original = ( string ) entry.Value!;
                var template = translated.GetString( key );
                var expected = CompositeFormat.Parse( original );
                if ( string.IsNullOrWhiteSpace( template ) || CompositeFormat.Parse( template ).MinimumArgumentCount != expected.MinimumArgumentCount ||
                    !FormatItems( template ).SequenceEqual( FormatItems( original ) ) )
                {
                    throw new InvalidDataException( $"Missing or incompatible translation of {catalog.BaseName}.{key} in {language}" );
                }

                entries ++;
            }

            if ( entries == 0 )
            {
                throw new InvalidDataException( $"The English catalog {catalog.BaseName} is empty" );
            }
        }

        return Task.CompletedTask;
    }

    private static ResourceSet RequiredSet( ResourceManager catalog, CultureInfo culture ) =>
        catalog.GetResourceSet( culture, true, false ) ?? throw new InvalidDataException( $"Missing catalog {catalog.BaseName} for {culture.EnglishName}" );

    private static IEnumerable<string> FormatItems( string template ) =>
        Placeholder().Matches( template ).Select( match => match.Groups[ 1 ].Value ).Order( StringComparer.Ordinal );

    [ GeneratedRegex( @"(?<!\{)\{(\d+)(?:[,:][^{}]*)?\}" ) ]
    private static partial Regex Placeholder();
}
