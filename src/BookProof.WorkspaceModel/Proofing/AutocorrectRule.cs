using Vipl.BookProof.WorkspaceModel.Localization;
using System.Text;
using System.Xml;

namespace Vipl.BookProof.WorkspaceModel;

public sealed record AutocorrectRule( string Language, string Source, string Replacement )
{
    private const int MaximumTokenLength = 128;
    private const int MaximumReplacementLength = 512;

    public static List<AutocorrectRule> Parse( string text ) => Validate( text.Split( '\n', StringSplitOptions.RemoveEmptyEntries )
        .Where( line => !string.IsNullOrWhiteSpace( line ) )
        .Select( line =>
        {
            var fields = line.TrimEnd( '\r' ).Split( '\t' );
            return fields.Length != 3
                ? throw new InvalidDataException( WorkspaceModelErrors.AutocorrectListNeedsThreeColumns )
                : new AutocorrectRule( fields[ 0 ], fields[ 1 ], fields[ 2 ] );
        } ) );

    public static List<AutocorrectRule> Validate( IEnumerable<AutocorrectRule> rules )
    {
        var unique = new Dictionary<string, AutocorrectRule>( StringComparer.OrdinalIgnoreCase );
        foreach ( var input in rules )
        {
            if ( input is not { Language: { } tag, Source: { } source, Replacement: { } replacement } ||
                source.Length is 0 or > MaximumTokenLength || source.Any( char.IsWhiteSpace ) ||
                !source.Any( char.IsLetter ) || replacement.Length > MaximumReplacementLength ||
                source.Any( char.IsControl ) || replacement.Any( char.IsControl ) )
            {
                throw new InvalidDataException( WorkspaceModelErrors.InvalidAutocorrectRule );
            }
            AutocorrectRule rule;
            try
            {
                rule = new( LanguageTag.Normalize( tag.Trim() ), XmlConvert.VerifyXmlChars( source ).Normalize( NormalizationForm.FormC ),
                    XmlConvert.VerifyXmlChars( replacement ).Normalize( NormalizationForm.FormC ) );
            }
            catch ( Exception error ) when ( error is ArgumentException or XmlException )
            {
                throw new InvalidDataException( WorkspaceModelErrors.InvalidAutocorrectRule, error );
            }
            var key = rule.Language + "\t" + rule.Source;
            if ( unique.TryGetValue( key, out var previous ) && previous.Replacement != rule.Replacement )
            {
                throw new InvalidDataException( ErrorText.Format( WorkspaceModelErrors.ConflictingAutocorrectRule, rule.Source, rule.Language ) );
            }
            unique.TryAdd( key, rule );
        }
        return [ .. unique.Values.OrderBy( rule => rule.Language, StringComparer.Ordinal ).ThenBy( rule => rule.Source, StringComparer.OrdinalIgnoreCase ) ];
    }

    public static string Text( IEnumerable<AutocorrectRule> rules ) =>
        string.Join( "\n", rules.Select( rule => string.Join( '\t', rule.Language, rule.Source, rule.Replacement ) ) );

    internal static List<AutocorrectRule> Restore( IEnumerable<AutocorrectRule>? rules )
    {
        try
        {
            return Validate( rules ?? [] );
        }
        catch ( InvalidDataException )
        {
            return [];
        }
    }
}
