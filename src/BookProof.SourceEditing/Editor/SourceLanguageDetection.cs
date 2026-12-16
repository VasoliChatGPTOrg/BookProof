using Vipl.BookProof.BlockEditing;
using System.Text.RegularExpressions;
using Vipl.BookProof.Typography;

namespace Vipl.BookProof.SourceEditing;

public enum LanguageEvidence
{
    Insufficient, MixedScripts, Ambiguous, Moderate, Strong
}

public sealed record DetectedLanguage( string? Tag, LanguageEvidence Evidence );

/// <summary>Suggests a language from local lexical evidence and abstains when profiles are too close.</summary>
public static partial class SourceLanguageDetection
{
    private const int MinimumWords = 6;
    private const int MinimumEvidence = 3;
    private const int MinimumLead = 2;
    private const int StrongEvidence = 5;

    private sealed record Profile( string Tag, CharacterScripts.Script Script, string Evidence );

    private static readonly Profile[] Profiles =
    [
        new( "en", CharacterScripts.Script.Latin, "the and that this with from are were have would which their there should for when your you" ),
        new( "de", CharacterScripts.Script.Latin, "der die das und ist sind nicht mit von für auch einer einem sich wird hier wir" ),
        new( "fr", CharacterScripts.Script.Latin, "les des une dans avec pour nous vous sont être cette entre mais qui dont leur aux" ),
        new( "es", CharacterScripts.Script.Latin, "los las una con para como pero donde quienes están nuestro esta del sobre ellos porque" ),
        new( "it", CharacterScripts.Script.Latin, "gli delle della sono questo questa nella come anche siamo loro perché ancora suoi degli" ),
        new( "sr-Latn", CharacterScripts.Script.Latin, "sam smo ćemo zato uvek gde ovde jeste tako veoma nešto zbog nije knjigu čitalac" ),
        new( "sr-Cyrl", CharacterScripts.Script.Cyrillic, "сам смо ћемо зато увек где овде јесте тако веома нешто због није књигу читалац" ),
        new( "ru", CharacterScripts.Script.Cyrillic, "это как этот чтобы для что быть было если уже ещё они тебе который этих когда" ),
        new( "uk", CharacterScripts.Script.Cyrillic, "який щоб якщо цього більше його вона вони такий також було тепер немає" )
    ];

    public static DetectedLanguage Inspect( string source, int anchor, int active, CancellationToken ct = default )
    {
        if ( anchor == active )
            return new( null, LanguageEvidence.Insufficient );
        var words = TypographyText.ReadSelection( source, anchor, active, ct )
            .SelectMany( group => Words().Matches( group.Text ).Select( match => match.Value.ToLowerInvariant() ) )
            .ToArray();
        var scripts = words.SelectMany( word => word ).Where( char.IsLetter ).Select( CharacterScripts.Of ).Distinct().ToArray();
        if ( scripts.Length > 1 )
            return new( null, LanguageEvidence.MixedScripts );
        if ( words.Length < MinimumWords || scripts.Length == 0 )
            return new( null, LanguageEvidence.Insufficient );

        var vocabulary = words.ToHashSet( StringComparer.Ordinal );
        var scores = Profiles
            .Where( profile => profile.Script == scripts[ 0 ] )
            .Select( profile => ( profile.Tag, Count: profile.Evidence.Split( ' ' ).Count( vocabulary.Contains ) ) )
            .OrderByDescending( candidate => candidate.Count )
            .Take( 2 )
            .ToArray();
        if ( scores.Length == 0 || scores[ 0 ].Count < MinimumEvidence ||
            scores.Length > 1 && scores[ 0 ].Count - scores[ 1 ].Count < MinimumLead )
            return new( null, LanguageEvidence.Ambiguous );
        return new( scores[ 0 ].Tag, scores[ 0 ].Count >= StrongEvidence ? LanguageEvidence.Strong : LanguageEvidence.Moderate );
    }

    extension( EditingSession session )
    {
        public Task<SourceStructureResult> ApplyDetectedLanguageAsync( SourceBuffer buffer, int anchor, int active, string tag, CancellationToken ct = default )
            => session.EditSelectedXhtmlAsync( buffer, ( source, profile, token ) => Apply( source, anchor, active, tag, profile, token ), ct );
    }

    private static SourceStructureResult Apply( string source, int anchor, int active, string tag, ValidationProfile profile, CancellationToken ct )
    {
        var range = SourceTags.Wrap( source, anchor, active, HtmlTags.Span );
        var target = SourceLanguage.Describe( range.Text, range.Anchor, range.Active, ct: ct );
        var preview = SourceLanguage.Preview( range.Text, target, new( LanguageMode.Tag, tag ), profile, ct );
        return new( preview.After, preview.MapOffset( range.Anchor ), preview.MapOffset( range.Active ) );
    }

    [ GeneratedRegex( @"\p{L}[\p{L}\p{M}]*", RegexOptions.CultureInvariant ) ]
    private static partial Regex Words();
}
