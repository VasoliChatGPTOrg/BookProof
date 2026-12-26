using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Catalogs;

/// <summary>What a language still lacks and what is wrong with the text it has (#521, docs/design/localization.md).</summary>
public static partial class CatalogRules
{
    /// <summary>The largest part of a language that may equal English: names, abbreviations and international words.</summary>
    private const double CopiedLimit = 0.12;

    /// <summary>The same for one catalog. A catalog of short technical words, such as units and file types, has more of them than the whole.</summary>
    private const double CopiedCatalogLimit = 0.4;

    /// <summary>
    /// Languages with a limit of their own. Nigerian Pidgin is an English-based creole that keeps the English technical terms, so many
    /// of its correct translations equal the English text.
    /// </summary>
    private static readonly Dictionary<string, double> CopiedLimits = new()
    {
        [ "pcm" ] = 0.25
    };

    /// <summary>Below this many entries one international word exceeds the limit, so a small catalog is judged with the others.</summary>
    private const int SmallCatalog = 25;

    private const char Isolate = '\u2068', EndIsolate = '\u2069';

    [ GeneratedRegex( @"\b(?:Ctrl|Cmd|Alt)\+\w|Ctrl/Cmd" ) ]
    private static partial Regex HardcodedShortcut();

    /// <summary>An argument of a composite format, with the isolates around it when it has them; escaped braces are matched first.</summary>
    [ GeneratedRegex( @"\{\{|\}\}|\u2068?\{(\d+)[^{}]*\}\u2069?" ) ]
    private static partial Regex Argument();

    /// <summary>The English entries of a catalog that a language does not translate.</summary>
    public static ImmutableArray<KeyValuePair<string, string>> Missing( InterfaceCatalog catalog, InterfaceLocale locale )
    {
        var translated = catalog.Entries( locale ).Where( entry => entry.Value.Length > 0 ).Select( entry => entry.Key ).ToHashSet( StringComparer.Ordinal );
        return [ .. catalog.English().Where( entry => entry.Value.Length > 0 && !translated.Contains( entry.Key ) ) ];
    }

    /// <summary>The problems of the text a language has: unknown and repeated keys, changed arguments, spelled-out shortcuts and copied English.</summary>
    public static IEnumerable<string> Problems( InterfaceCatalog catalog, InterfaceLocale locale )
    {
        var english = catalog.English().ToDictionary( StringComparer.Ordinal );
        var entries = catalog.Entries( locale );
        foreach ( var repeated in entries.CountBy( entry => entry.Key ).Where( count => count.Value > 1 ) )
        {
            yield return $"{catalog.Name}.{repeated.Key} is repeated";
        }
        foreach ( var ( key, text ) in entries )
        {
            if ( Problem( english.GetValueOrDefault( key ), text, locale ) is { } problem )
            {
                yield return $"{catalog.Name}.{key} {problem}";
            }
        }
        var copied = Copied( catalog, locale );
        if ( locale != InterfaceLocales.English && entries.Length >= SmallCatalog && copied > entries.Length * CopiedCatalogLimit )
        {
            yield return $"{catalog.Name} repeats English in {copied} of {entries.Length} entries";
        }
    }

    /// <summary>The problems of a whole language: those of each catalog, and too much copied English in all of them together.</summary>
    public static IEnumerable<string> Problems( ImmutableArray<InterfaceCatalog> catalogs, InterfaceLocale locale )
    {
        foreach ( var problem in catalogs.SelectMany( catalog => Problems( catalog, locale ) ) )
        {
            yield return problem;
        }
        var ( copied, all ) = ( catalogs.Sum( catalog => Copied( catalog, locale ) ), catalogs.Sum( catalog => catalog.Entries( locale ).Length ) );
        if ( locale != InterfaceLocales.English && all >= SmallCatalog && copied > all * CopiedLimits.GetValueOrDefault( locale.Tag, CopiedLimit ) )
        {
            yield return $"{locale.Tag} repeats English in {copied} of {all} entries";
        }
    }

    private static int Copied( InterfaceCatalog catalog, InterfaceLocale locale )
    {
        var english = catalog.English().ToDictionary( StringComparer.Ordinal );
        return catalog.Entries( locale ).Count( entry => english.GetValueOrDefault( entry.Key ) == entry.Value );
    }

    /// <summary>
    /// Drops the translations that no longer fit: the English entry is gone or takes other arguments now. The interface shows such an
    /// entry in English until the language is brought up to date. Returns the entries it dropped.
    /// </summary>
    public static ImmutableArray<string> Prune( ImmutableArray<InterfaceCatalog> catalogs, InterfaceLocale locale )
    {
        var dropped = ImmutableArray.CreateBuilder<string>();
        var known = catalogs.ToDictionary( catalog => catalog.Name, catalog => catalog.English().ToDictionary( StringComparer.Ordinal ), StringComparer.Ordinal );
        foreach ( var name in catalogs[ 0 ].Languages.Catalogs( locale ).ToArray() )
        {
            var english = known.GetValueOrDefault( name, [] );
            var entries = catalogs[ 0 ].Languages.Entries( locale, name );
            var unfit = entries.Where( entry => Problem( english.GetValueOrDefault( entry.Key ), entry.Value, locale ) is not null ).ToArray();
            if ( unfit.Length == 0 )
                continue;
            dropped.AddRange( unfit.Select( entry => $"{locale.Tag} {name}.{entry.Key}" ) );
            catalogs[ 0 ].Languages.Write( locale, name, [ .. entries.ExceptBy( unfit.Select( entry => entry.Key ), entry => entry.Key ) ] );
        }
        return dropped.ToImmutable();
    }

    /// <summary>What is wrong with one translation, or null.</summary>
    public static string? Problem( string? english, string text, InterfaceLocale locale )
    {
        if ( english is null )
            return "is no key of the English catalog";
        if ( Arguments( text ) is not { } arguments )
            return "is no composite format";
        if ( !arguments.SequenceEqual( Arguments( english )! ) )
            return "changes the arguments of the English text";
        if ( HardcodedShortcut().IsMatch( text ) )
            return "spells out a shortcut, which differs between systems";
        return locale.RightToLeft && Isolated( text ) != text ? "has an argument without isolates" : null;
    }

    /// <summary>
    /// The text with every argument between directional isolates. In a right-to-left sentence a file name, a path or a number
    /// would otherwise take the punctuation beside it to its other end.
    /// </summary>
    public static string Isolated( string text ) => Argument().Replace( text,
        item => item.Groups[ 1 ].Success ? Isolate + item.Value.Trim( Isolate, EndIsolate ) + EndIsolate : item.Value );

    /// <summary>The argument numbers in ascending order with their repetitions, or null when .NET cannot parse the text.</summary>
    private static ImmutableArray<int>? Arguments( string text )
    {
        try
        {
            _ = CompositeFormat.Parse( text );
        }
        catch ( FormatException )
        {
            return null;
        }
        return [ .. Argument().Matches( text ).Where( item => item.Groups[ 1 ].Success ).Select( item => int.Parse( item.Groups[ 1 ].Value, CultureInfo.InvariantCulture ) ).Order() ];
    }
}
