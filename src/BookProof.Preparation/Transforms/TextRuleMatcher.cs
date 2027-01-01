using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Vipl.BookProof.Preparation;

/// <summary>The counts one rule accumulates while a preview runs it over its scope.</summary>
internal sealed class TransformRuleTally
{
    internal int Matches { get; set; }
    internal int Changes { get; set; }
    internal int EmptyMatches { get; set; }
}

/// <summary>
/// A text rule ready to run. A pattern the linear-time engine supports runs without backtracking and cannot stall; any
/// other pattern, such as one with a back-reference or a lookaround, runs with the pipeline's match timeout. Empty
/// matches are skipped and counted, never written: a rule replaces text it found, it does not insert at a position.
/// </summary>
internal sealed class TextRuleMatcher
{
    /// <summary>A piece of a replacement: literal text, or the number of the group whose matched text it writes.</summary>
    private readonly record struct ReplacementPart( string? Text, int Group );

    /// <summary>A substitution read from a replacement: the group it writes, or <see cref="LiteralDollar"/>, and its length.</summary>
    private readonly record struct Substitution( int Group, int Length, bool Supported );

    private const int LiteralDollar = - 1;

    private readonly Regex _pattern;

    /// <summary>The replacement of a regular expression as pieces; default for a literal rule, which writes its replacement as given.</summary>
    private readonly ImmutableArray<ReplacementPart> _parts;

    internal TextTransformRule Rule { get; }

    private TextRuleMatcher( TextTransformRule rule, Regex pattern, ImmutableArray<ReplacementPart> parts )
    {
        Rule = rule;
        _pattern = pattern;
        _parts = parts;
    }

    /// <summary>Why the rule cannot run, naming it, or null when it can.</summary>
    internal static string? Problem( TextTransformRule rule ) => Build( rule ).Problem;

    /// <exception cref="BookOperationRefusedException">The rule cannot run; the message names it and says why.</exception>
    internal static TextRuleMatcher Compile( TextTransformRule rule )
    {
        var ( matcher, problem ) = Build( rule );
        return matcher ?? throw new BookOperationRefusedException( problem! );
    }

    /// <summary>
    /// The rule's non-empty matches in one text, in order. Empty matches are counted in <paramref name="tally"/> and
    /// skipped; with whole words, a match that starts or ends inside a word of the text is skipped, as Find skips it.
    /// </summary>
    /// <exception cref="RegexMatchTimeoutException">A backtracking pattern ran past the match timeout.</exception>
    /// <exception cref="BookOperationRefusedException">The rule matches more often than a preview lists.</exception>
    internal IEnumerable<Match> Matches( string text, TransformRuleTally tally, CancellationToken ct )
    {
        for ( var match = _pattern.Match( text ); match.Success; match = match.NextMatch() )
        {
            ct.ThrowIfCancellationRequested();
            if ( match.Length == 0 )
            {
                tally.EmptyMatches ++;
                continue;
            }

            if ( Rule.WholeWord && !SourceText.WholeWord( text, match.Index, match.Length ) )
                continue;
            tally.Matches ++;
            if ( tally.Matches > TransformPipeline.MaximumMatchesPerRule )
            {
                throw new BookOperationRefusedException( ErrorText.Format( PreparationText.TransformRuleTooManyMatches, Rule.Name, TransformPipeline.MaximumMatchesPerRule ) );
            }

            yield return match;
        }
    }

    /// <summary>The text a match is replaced with, before XML escaping.</summary>
    internal string Replacement( Match match )
    {
        if ( _parts.IsDefault )
            return Rule.Replacement;
        var builder = new StringBuilder();
        foreach ( var part in _parts )
        {
            builder.Append( part.Text ?? match.Groups[ part.Group ].Value );
        }

        return builder.ToString();
    }

    /// <summary>Whether XML text can hold <paramref name="text"/>: only XML characters, and every surrogate paired.</summary>
    internal static bool IsXmlText( string text )
    {
        for ( var index = 0; index < text.Length; index ++ )
        {
            if ( XmlConvert.IsXmlChar( text[ index ] ) )
                continue;
            if ( index + 1 >= text.Length || !XmlConvert.IsXmlSurrogatePair( text[ index + 1 ], text[ index ] ) )
                return false;
            index ++;
        }

        return true;
    }

    private static ( TextRuleMatcher? Matcher, string? Problem ) Build( TextTransformRule rule )
    {
        if ( rule.Pattern.Length == 0 )
            return ( null, ErrorText.Format( PreparationText.TransformRuleNeedsPattern, rule.Name ) );
        if ( rule.Scope is { Kind: TransformScopeKind.ListedResources, Paths.IsEmpty: true } )
            return ( null, ErrorText.Format( PreparationText.TransformRuleListsNoResources, rule.Name ) );
        if ( !IsXmlText( rule.Replacement ) )
            return ( null, ErrorText.Format( PreparationText.TransformRuleReplacementNotText, rule.Name ) );

        Regex pattern;
        try
        {
            pattern = Pattern( rule );
        }
        catch ( RegexParseException error )
        {
            return ( null, ErrorText.Format( PreparationText.TransformRuleInvalidRegex, rule.Name, error.Offset ) );
        }

        if ( rule.Kind == TextMatchKind.Literal )
            return ( new TextRuleMatcher( rule, pattern, default ), null );
        var parts = ImmutableArray.CreateBuilder<ReplacementPart>();
        var literal = new StringBuilder();
        for ( var index = 0; index < rule.Replacement.Length; index ++ )
        {
            if ( rule.Replacement[ index ] != '$' )
            {
                literal.Append( rule.Replacement[ index ] );
                continue;
            }

            var substitution = Read( rule.Replacement, index, pattern );
            if ( !substitution.Supported )
            {
                return ( null, ErrorText.Format( PreparationText.TransformRuleUnsupportedSubstitution, rule.Name, rule.Replacement.Substring( index, substitution.Length ) ) );
            }

            if ( substitution.Group == LiteralDollar )
            {
                literal.Append( '$' );
            }
            else
            {
                AddLiteral( parts, literal );
                parts.Add( new( null, substitution.Group ) );
            }

            index += substitution.Length - 1;
        }

        AddLiteral( parts, literal );
        return ( new TextRuleMatcher( rule, pattern, parts.ToImmutable() ), null );
    }

    /// <summary>Only a user expression needs a match deadline. Escaped text cannot introduce operators.</summary>
    internal static Regex Pattern( TextTransformRule rule )
    {
        var options = RegexOptions.CultureInvariant | ( rule.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase );
        if ( rule.Kind == TextMatchKind.Literal )
            return new( Regex.Escape( rule.Pattern ), options, Regex.InfiniteMatchTimeout );

        var timeout = TimeSpan.FromMilliseconds( TransformPipeline.MatchTimeoutMilliseconds );
        try
        {
            return new( rule.Pattern, options | RegexOptions.NonBacktracking, timeout );
        }
        catch ( NotSupportedException )
        {
            // Back-references, lookarounds, atomic groups, conditionals and very large repetitions need backtracking.
            return new( rule.Pattern, options, timeout );
        }
    }

    /// <summary>The substitution starting with the dollar sign at <paramref name="index"/>: $$, $&amp;, $n or ${name}.</summary>
    private static Substitution Read( string replacement, int index, Regex pattern )
    {
        var next = index + 1 < replacement.Length ? replacement[ index + 1 ] : '\0';
        switch ( next )
        {
            case '$':
                return new( LiteralDollar, 2, true );

            case '&':
                return new( 0, 2, true );

            case >= '0' and <= '9':
                var end = index + 1;
                while ( end < replacement.Length && char.IsAsciiDigit( replacement[ end ] ) )
                {
                    end ++;
                }

                return Group( replacement[ ( index + 1 ) .. end ], end - index );
        }

        if ( next == '{' && replacement.IndexOf( '}', index + 2 ) is var close and > 0 )
            return Group( replacement[ ( index + 2 ) .. close ], close + 1 - index );
        return new( 0, next == '\0' ? 1 : char.IsHighSurrogate( next ) ? 3 : 2, false );

        Substitution Group( string name, int length ) => GroupNumber( pattern, name ) is var number and >= 0
            ? new( number, length, true )
            : new( 0, length, false );
    }

    /// <summary>The group a substitution names by number or by name, or -1 when the pattern has no such group.</summary>
    private static int GroupNumber( Regex pattern, string name )
    {
        // Named groups are numbered after the unnamed ones, so a number is looked up as a number, never as a name.
        if ( name.Length == 0 || !name.All( char.IsAsciiDigit ) )
            return pattern.GroupNumberFromName( name );
        return int.TryParse( name, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) && pattern.GroupNameFromNumber( number ).Length > 0 ? number : - 1;
    }

    private static void AddLiteral( ImmutableArray<ReplacementPart>.Builder parts, StringBuilder literal )
    {
        if ( literal.Length == 0 )
            return;
        parts.Add( new( literal.ToString(), 0 ) );
        literal.Clear();
    }
}
