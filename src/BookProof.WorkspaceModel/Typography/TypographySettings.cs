using Vipl.BookProof.WorkspaceModel.Localization;
using System.Xml;

namespace Vipl.BookProof.WorkspaceModel;

public static class TypographySettings
{
    private const int MaximumRules = 128;
    private const int MaximumPatternLength = 128;
    private const int MaximumReplacementLength = 1024;
    private const int MaximumBindingWordLength = 64;

    internal static TypographyOptions Restore( TypographyOptions? saved )
    {
        if ( saved is null )
            return new();
        try
        {
            return Validate( saved );
        }
        catch ( InvalidDataException )
        {
            return new();
        }
    }

    public static TypographyOptions Validate( TypographyOptions options )
    {
        if ( !Enum.IsDefined( options.Scope ) || !Enum.IsDefined( options.Quotes ) ||
            options.Substitutions.IsDefault || options.NonbreakingWords.IsDefault || options.Substitutions.Length > MaximumRules || options.NonbreakingWords.Length > MaximumRules )
        {
            throw new InvalidDataException( WorkspaceModelErrors.InvalidTypographyOptions );
        }
        if ( options is { SmartQuotes: false, BindWords: false, RemoveSoftHyphens: false, NormalizeDiacritics: false, Substitutions.Length: 0 } )
        {
            throw new InvalidDataException( WorkspaceModelErrors.SelectTypographyCorrections );
        }
        var language = options.Language.Length == 0 ? "" : LanguageTag.Normalize( options.Language );
        if ( language.Length == 0 && ( options.SmartQuotes || options.BindWords || options.Substitutions.Length > 0 ) )
        {
            throw new InvalidDataException( WorkspaceModelErrors.TypographyLanguageRequired );
        }
        foreach ( var rule in options.Substitutions )
        {
            if ( rule is null || string.IsNullOrEmpty( rule.From ) || rule.From.Length > MaximumPatternLength || rule.To is null || rule.To.Length > MaximumReplacementLength )
            {
                throw new InvalidDataException( WorkspaceModelErrors.InvalidTypographySubstitution );
            }
            ValidateText( rule.From );
            ValidateText( rule.To );
        }
        foreach ( var word in options.NonbreakingWords )
        {
            if ( string.IsNullOrEmpty( word ) || word.Length > MaximumBindingWordLength || word.Any( char.IsWhiteSpace ) )
            {
                throw new InvalidDataException( WorkspaceModelErrors.InvalidNonbreakingWord );
            }
            ValidateText( word );
        }
        return options with
        {
            Language = language
        };
    }

    private static void ValidateText( string value )
    {
        try
        {
            XmlConvert.VerifyXmlChars( value );
        }
        catch ( XmlException error )
        {
            throw new InvalidDataException( WorkspaceModelErrors.InvalidTypographySubstitution, error );
        }
    }
}
