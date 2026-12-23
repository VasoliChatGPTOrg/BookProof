using System.Globalization;
using System.Net;
using System.Text;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.Lexicon;

/// <summary>The wording of look-up results, shared by the dialog and its checks.</summary>
public static class DictionaryLookupText
{
    public static string Status( LexicalLookupResult result )
    {
        var status = result.Status switch
        {
            LexicalLookupStatus.Found => string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupFound, result.Matches.Length, result.Word ),
            LexicalLookupStatus.NotFound => string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupNotFound, result.Word ),
            LexicalLookupStatus.NoDictionary => string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupNoDictionary, result.Language ?? DictionaryUiText.DictionaryLookupNoLanguage ),
            LexicalLookupStatus.Incomplete => DictionaryUiText.DictionaryLookupIncomplete,
            _ => DictionaryUiText.DictionaryLookupNoWord
        };
        return string.Join( Environment.NewLine, result.Failures.Select( failure => Row( failure.Dictionary.Source, failure.Reason ) ).Prepend( status ) );
    }

    /// <summary>The dictionaries that could have answered in a language and could not be read, each with its reason.</summary>
    public static IEnumerable<string> Unreadable( LexicalDictionaries dictionaries, string? language ) => dictionaries.Unavailable
        .Where( dictionary => LexicalLookup.Primary( dictionary.Source.Language ) is not { } spoken || LexicalLookup.Primary( language ) is not { } asked || spoken == asked )
        .Select( dictionary => Row( dictionary.Source.Path, dictionary.Reason ) );

    /// <summary>An article with the dictionary it comes from, so every answer carries its attribution.</summary>
    public static string Row( LexicalMatch match ) => string.Format( CultureInfo.CurrentCulture,
        DictionaryUiText.DictionaryLookupMatchRow,
        match.Entry.Headword,
        match.Dictionary.Name,
        Kind( match ),
        Article( match.Entry ) );

    /// <summary>Where an article shown under its own headword comes from and how the word led to it.</summary>
    public static string Origin( LexicalMatch match ) => string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryPopupOrigin, match.Dictionary.Name, Kind( match ) );

    private static string Kind( LexicalMatch match ) => match.Kind switch
    {
        LexicalMatchKind.Exact => DictionaryUiText.DictionaryLookupMatchExact,
        LexicalMatchKind.CaseFolded => DictionaryUiText.DictionaryLookupMatchCase,
        LexicalMatchKind.Inflected => DictionaryUiText.DictionaryLookupMatchForm,
        _ => DictionaryUiText.DictionaryLookupMatchScript
    };

    /// <summary>The article as plain text: markup is shown as its text and never interpreted.</summary>
    public static string Article( LexicalEntry entry ) => string.Join( "\n",
        entry.Parts
            .Select( part => part.Kind switch
            {
                LexicalTextKind.Plain => part.Text.Trim(),
                LexicalTextKind.Phonetic => "/" + part.Text.Trim() + "/",
                _ => ArticleMarkup( part.Text )
            } )
            .Where( text => text.Length > 0 ) );

    /// <summary>Display readable dictionaries first. A missing file keeps its saved path for removal.</summary>
    public static IEnumerable<( string Path, string Caption )> Sources( LexicalDictionaries dictionaries )
    {
        foreach ( var dictionary in dictionaries.Available )
        {
            yield return ( dictionary.Info.Source, Row( dictionary.Info ) );
        }
        foreach ( var ( source, reason ) in dictionaries.Unavailable )
        {
            yield return ( source.Path, Row( source.Path, reason ) );
        }
    }

    public static string Row( LexicalDictionaryInfo info ) => string.Join( "\n",
        new[]
        {
            string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupDictionaryRow, info.Name, info.Language ?? DictionaryUiText.DictionaryLookupNoLanguage, info.WordCount ), info.Author, info.Description, info.Source
        }
            .Where( line => !string.IsNullOrWhiteSpace( line ) ) );

    public static string Row( string path, string reason ) => string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupUnavailableRow, path, reason );

    /// <summary>Decode entities only in visible text runs. Keep CDATA literal and adjacent inline fragments joined.</summary>
    private static string ArticleMarkup( string source )
    {
        if ( !source.Contains( '<' ) )
            return WebUtility.HtmlDecode( source ).Trim();

        var article = new StringBuilder();
        var copied = 0;
        foreach ( var node in LexicalMarkup.Nodes( source, allowComparisons: true ) )
        {
            AppendText( node.Start );
            if ( node.Literal is { } literal )
            {
                article.Append( source.AsSpan( literal ) );
            }
            else if ( !node.Inline )
            {
                article.Append( ' ' );
            }
            copied = node.End;
        }
        AppendText( source.Length );
        return article.ToString().Trim();

        void AppendText( int end )
        {
            var text = source.AsSpan( copied, end - copied );
            if ( text.Contains( '&' ) )
            {
                article.Append( WebUtility.HtmlDecode( text.ToString() ) );
            }
            else
            {
                article.Append( text );
            }
        }
    }
}
