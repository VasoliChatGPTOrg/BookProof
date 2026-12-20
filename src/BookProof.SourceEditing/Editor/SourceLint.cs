using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Dom.Events;
using AngleSharp.Css.Parser;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.SourceEditing;

/// <summary>One exact draft to analyze, captured with the buffer's authoritative syntax diagnostic.</summary>
public sealed class SourceLintRequest
{
    internal SourceLintRequest( string path, string draft, SourceDiagnostic? diagnostic, ResourceSyntax? syntax, bool requiresXhtml )
    {
        ( Path, Draft, Diagnostic, Syntax, RequiresXhtml ) = ( path, draft, diagnostic, syntax, requiresXhtml );
    }

    public string Path { get; }
    public string Draft { get; }
    internal SourceDiagnostic? Diagnostic { get; }
    internal ResourceSyntax? Syntax { get; }
    internal bool RequiresXhtml { get; }
}

/// <summary>The findings of one exact draft, in source order, and whether the bound cut further findings off.</summary>
public sealed record SourceFindings( string Draft, ImmutableArray<SourceDiagnostic> Items, bool Truncated );

/// <summary>
/// Diagnoses a text resource's exact draft for display. The buffer's fail-fast syntax diagnostic stays the authoritative gate for
/// Apply and export and comes first; CSS, whose recovery is specified, adds each further syntax error, and well-formed XHTML adds
/// lint: duplicate IDs, local links to missing targets and its embedded stylesheets. Lint never blocks valid source, and nothing is
/// changed.
/// </summary>
public static class SourceLint
{
    /// <summary>Only findings for the exact draft supersede the buffer's authoritative syntax error.</summary>
    public static ImmutableArray<SourceDiagnostic> Current( SourceBuffer buffer, SourceFindings? findings )
    {
        if ( findings?.Draft == buffer.Draft )
            return findings.Items;
        return buffer.Diagnostic is { } diagnostic ? [ diagnostic ] : [];
    }

    /// <summary>Findings shown for one draft before the rest are reported as cut off.</summary>
    public const int MaximumFindings = 200;

    /// <summary>Analyzes a buffer's current draft on the calling thread.</summary>
    public static SourceFindings Analyze( SourceBuffer buffer, Book? book, CancellationToken ct = default ) => Analyze( Capture( buffer ), book, ct );

    /// <summary>The exact draft and its authoritative diagnostic, read where the buffer is owned, for analysis elsewhere.</summary>
    public static SourceLintRequest Capture( SourceBuffer buffer ) => new( buffer.Path, buffer.Draft, buffer.Diagnostic, buffer.ResourceSyntax, buffer.RequiresXhtml );

    public static SourceFindings Analyze( SourceLintRequest request, Book? book, CancellationToken ct = default )
    {
        var draft = request.Draft;
        List<SourceDiagnostic> findings = [];
        if ( request.Syntax == ResourceSyntax.Css )
        {
            Css( findings, draft, draft, 0, ct );
        }
        else if ( request.Diagnostic is { } syntax )
        {
            findings.Add( syntax );
        }
        else if ( request is { RequiresXhtml: true, Syntax: null } )
        {
            Xhtml( findings, request.Path, draft, book, ct );
        }

        var ordered = findings
            .DistinctBy( finding => ( finding.Offset, finding.Rule, finding.Message ) )
            .OrderBy( finding => finding.Offset )
            .ToArray();
        return new( draft, [ .. ordered.Take( MaximumFindings ) ], ordered.Length > MaximumFindings );
    }

    private static void Xhtml( List<SourceDiagnostic> findings, string path, string draft, Book? book, CancellationToken ct )
    {
        var elements = SourceXml.Read( draft, ct ).ToArray();
        var ids = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var element in elements )
        {
            ct.ThrowIfCancellationRequested();
            if ( element.Attributes.FirstOrDefault( attribute => attribute is { Local: MarkupAttributes.Id, Namespace: "" } ) is { } id && !ids.Add( id.Value ) )
            {
                findings.Add( At( draft, id.ValueStart, id.ValueLength, SourceEditingErrors.DuplicateIdRule, ErrorText.Format( SourceEditingErrors.DuplicateIdMessage, id.Value ), SourceDiagnosticSeverity.Error ) );
            }
        }

        foreach ( var element in elements )
        {
            if ( element.Attributes.FirstOrDefault( attribute => attribute is { Local: MarkupAttributes.Href, Namespace: "" } ) is { } href &&
                MissingTarget( path, href.Value, ids, book ) )
            {
                findings.Add( At( draft, href.ValueStart, href.ValueLength, SourceEditingErrors.BrokenLinkRule, ErrorText.Format( SourceEditingErrors.BrokenLinkMessage, href.Value ),
                    SourceDiagnosticSeverity.Warning ) );
            }

            if ( element is { Local: HtmlTags.Style, Empty: false } )
            {
                Css( findings, draft, draft[ element.OpenEnd .. element.CloseStart ], element.OpenEnd, ct );
            }
        }
    }

    /// <summary>
    /// Whether a local link names a resource or fragment that is not there. Remote, data and query links are not judged; another
    /// document's fragments are judged only when the book is known.
    /// </summary>
    private static bool MissingTarget( string path, string href, IReadOnlySet<string> ids, Book? book )
    {
        if ( href.Length == 0 || Book.IsRemote( href ) || href.StartsWith( "data:", StringComparison.OrdinalIgnoreCase ) || href.Contains( '?' ) )
            return false;
        var hash = href.IndexOf( '#' );
        var fragment = hash < 0 ? null : Uri.UnescapeDataString( href[ ( hash + 1 ) .. ] );
        if ( hash == 0 )
            return fragment!.Length > 0 && !ids.Contains( fragment );
        if ( book is null )
            return false;

        string target;
        try
        {
            target = Book.ResolvePath( path, href );
        }
        catch ( InvalidDataException )
        {
            return true;
        }

        if ( target == path )
            return !string.IsNullOrEmpty( fragment ) && !ids.Contains( fragment );
        if ( !book.Resources.ContainsKey( target ) )
            return true;
        return !string.IsNullOrEmpty( fragment ) && book.FindDocument( target ) is { } document && document.Dom.GetElementById( fragment ) is null;
    }

    /// <summary>
    /// Every CSS syntax error, as the specified recovery continues after each, plus a warning at each use of a property the parser does
    /// not know. Vendor-prefixed and custom properties are not reported.
    /// </summary>
    private static void Css( List<SourceDiagnostic> findings, string draft, string css, int start, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var parser = Parser( includeUnknown: true );
        parser.Error += ( _, args ) =>
        {
            if ( args is not CssErrorEvent error || findings.Count > MaximumFindings ||
                ( CssParseError ) error.Code is CssParseError.UnknownAtRule or CssParseError.UnknownDeclarationName or CssParseError.InvalidValue )
                return;
            var located = SourceDiagnostic.At( css, error.Position.Line, error.Position.Column, BookModelErrors.CssSyntaxRule, BookModelErrors.InvalidCssSyntax );
            findings.Add( At( draft, start + located.Offset, located.Length, BookModelErrors.CssSyntaxRule, BookModelErrors.InvalidCssSyntax, SourceDiagnosticSeverity.Error ) );
        };
        var declared = Names( parser.ParseStyleSheet( css ) );
        var known = Names( Parser( includeUnknown: false ).ParseStyleSheet( css ) );
        var unknown = declared
            .Except( known )
            .Where( name => !name.StartsWith( '-' ) )
            .SelectMany( name => Regex.Matches( css, $@"(?<![\w-]){Regex.Escape( name )}\s*:", RegexOptions.IgnoreCase ),
                ( name, use ) => At( draft, start + use.Index, name.Length, SourceEditingErrors.CssLintRule, ErrorText.Format( SourceEditingErrors.UnknownCssProperty, name ), SourceDiagnosticSeverity.Warning ) );
        findings.AddRange( unknown );
    }

    private static CssParser Parser( bool includeUnknown ) => new( new CssParserOptions
    {
        IsIncludingUnknownDeclarations = includeUnknown,
        IsIncludingUnknownRules = includeUnknown,
        IsToleratingInvalidSelectors = true
    } );

    /// <summary>The property names declared in the style rules of a sheet, its nested rules included.</summary>
    private static HashSet<string> Names( ICssStyleSheet sheet )
    {
        HashSet<string> names = new( StringComparer.OrdinalIgnoreCase );

        Visit( sheet.Rules );
        return names;

        void Visit( ICssRuleList rules )
        {
            foreach ( var rule in rules )
            {
                switch ( rule )
                {
                    case ICssStyleRule style:
                        names.UnionWith( style.Style.Select( property => property.Name ) );
                        break;
                    case ICssGroupingRule group:
                        Visit( group.Rules );
                        break;
                }
            }
        }
    }

    private static SourceDiagnostic At( string draft, int offset, int length, string rule, string message, SourceDiagnosticSeverity severity )
    {
        var starts = SourceText.LineStarts( draft );
        var line = Array.BinarySearch( starts, offset );
        line = line >= 0 ? line : ~ line - 1;
        return new( offset, length, line + 1, offset - starts[ line ] + 1, rule, message )
        {
            Severity = severity
        };
    }
}
