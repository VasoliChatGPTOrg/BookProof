using System.Text.RegularExpressions;

namespace BookProof.Core;

public sealed record ScriptFinding( string Word, SourceTextRange Range, string Scripts, string? Suggestion );

/// <summary>Reports mixed-script words and suggests only unambiguous lookalike substitutions.</summary>
public static partial class ScriptDiagnostics
{
    private enum Script
    {
        Other, Latin, Cyrillic, Greek
    }

    private const string LatinLookalikes = "ABCEHKMOPTXYaceopxy";
    private const string CyrillicLookalikes = "АВСЕНКМОРТХУасеорху";

    public static ImmutableArray<ScriptFinding> Inspect( string source, int anchor, int active, CancellationToken ct = default )
    {
        var findings = ImmutableArray.CreateBuilder<ScriptFinding>();
        foreach ( var group in TypographyText.ReadSelection( source, anchor, active, ct ) )
        {
            foreach ( Match word in Words().Matches( group.Text ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( word.Value.Any( character => character == '_' || char.IsDigit( character ) ) )
                    continue;
                var scripts = word.Value.Where( char.IsLetter ).Select( Of ).Distinct().ToArray();
                if ( scripts.Length < 2 )
                    continue;
                var ranges = group.Ranges( word.Index, word.Length );
                var span = new SourceTextRange( ranges[ 0 ].Offset, ranges[ ^ 1 ].Offset + ranges[ ^ 1 ].Length - ranges[ 0 ].Offset );
                var evidence = string.Join( " / ", scripts.Select( Tag ) );
                findings.Add( new( word.Value, span, evidence, Suggest( word.Value, Preferred( group.Language, word.Value ) ) ) );
            }
        }
        return findings.ToImmutable();
    }

    private static Script Preferred( string language, string word )
    {
        var parts = language.Split( '-' );
        if ( parts.Contains( "Latn", StringComparer.OrdinalIgnoreCase ) )
            return Script.Latin;
        if ( parts.Contains( "Cyrl", StringComparer.OrdinalIgnoreCase ) )
            return Script.Cyrillic;
        return parts[ 0 ].ToLowerInvariant() switch
        {
            "de" or "en" or "fr" or "es" or "it" or "hr" => Script.Latin,
            "ru" or "uk" or "bg" or "mk" => Script.Cyrillic,
            "" or "sr" => Majority( word ),
            _ => Script.Other
        };
    }

    private static Script Majority( string word )
    {
        var latin = word.Count( character => Of( character ) == Script.Latin );
        var cyrillic = word.Count( character => Of( character ) == Script.Cyrillic );
        return latin == cyrillic ? Script.Other : latin > cyrillic ? Script.Latin : Script.Cyrillic;
    }

    private static string? Suggest( string word, Script preferred )
    {
        if ( preferred is not ( Script.Latin or Script.Cyrillic ) )
            return null;
        var ( from, to ) = preferred == Script.Latin ? ( CyrillicLookalikes, LatinLookalikes ) : ( LatinLookalikes, CyrillicLookalikes );
        var result = word.ToCharArray();
        for ( var i = 0; i < result.Length; i ++ )
        {
            if ( !char.IsLetter( result[ i ] ) || Of( result[ i ] ) == preferred )
                continue;
            var position = from.IndexOf( result[ i ], StringComparison.Ordinal );
            if ( position < 0 )
                return null;
            result[ i ] = to[ position ];
        }
        return new( result );
    }

    private static Script Of( char value ) => value switch
    {
        >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '\u00c0' and <= '\u024f' or >= '\u1e00' and <= '\u1eff' => Script.Latin,
        >= '\u0400' and <= '\u052f' or >= '\ua640' and <= '\ua69f' => Script.Cyrillic,
        >= '\u0370' and <= '\u03ff' or >= '\u1f00' and <= '\u1fff' => Script.Greek,
        _ => Script.Other
    };

    private static string Tag( Script script ) => script switch
    {
        Script.Latin => "Latn",
        Script.Cyrillic => "Cyrl",
        Script.Greek => "Grek",
        _ => "Zyyy"
    };

    [ GeneratedRegex( @"[\p{L}\p{M}\p{N}_]+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Words();
}
