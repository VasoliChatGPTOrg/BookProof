using System.Net;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>The accessibility checks the audit makes; contrast is not among them because rendered colors are not computed.</summary>
public enum AccessibilityRule
{
    MissingBookLanguage,
    MissingDocumentLanguage,
    ImageWithoutAlternative,
    SvgWithoutName,
    EmptyHeading,
    SkippedHeadingLevel,
    DuplicateHeading,
    LinkWithoutText,
    TableWithoutHeaders
}

public enum AccessibilitySeverity
{
    Error, Warning
}

/// <summary>One finding at an exact source range: the start tag of the element it concerns, or the package for the book language.</summary>
public sealed record AccessibilityFinding( AccessibilityRule Rule, AccessibilitySeverity Severity, string Path, int Offset, int Length, string Evidence );

/// <summary>
/// Audits the book's actual XHTML in reading order without changing it. Findings name what is missing and where; they never propose
/// invented text such as an image description.
/// </summary>
public static partial class AccessibilityAudit
{
    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Spaces();

    public static ImmutableArray<AccessibilityFinding> Run( Book book, CancellationToken ct = default ) =>
        Run( [ .. book.Documents.Select( document => ( document.Path, book.GetDocumentSource( document.Path ) ) ) ],
            book.PackagePath,
            book.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value,
            ct );

    /// <summary>
    /// The findings of the documents in reading order; heading levels continue from one document to the next. A book without a package
    /// is a single HTML document, whose language its root element declares.
    /// </summary>
    public static ImmutableArray<AccessibilityFinding> Run( IReadOnlyList<( string Path, string Source )> documents, string? packagePath, string? bookLanguage,
        CancellationToken ct = default )
    {
        List<AccessibilityFinding> findings = [];
        if ( packagePath is not null && string.IsNullOrWhiteSpace( bookLanguage ) )
        {
            findings.Add( new( AccessibilityRule.MissingBookLanguage, AccessibilitySeverity.Error, packagePath, 0, 0, packagePath ) );
        }

        var previousLevel = 0;
        foreach ( var ( path, source ) in documents )
        {
            ct.ThrowIfCancellationRequested();
            var elements = SourceXml.Read( source, ct ).ToArray();
            CheckLanguage( findings, path, elements );
            previousLevel = CheckHeadings( findings, path, source, elements, previousLevel );
            foreach ( var element in elements.Where( element => element.InBody ) )
            {
                if ( Check( path, source, elements, element ) is { } finding )
                {
                    findings.Add( finding );
                }
            }
        }

        return [ .. findings ];
    }

    private static void CheckLanguage( List<AccessibilityFinding> findings, string path, SourceElement[] elements )
    {
        if ( elements.FirstOrDefault( element => element.Local == HtmlTags.Html ) is { } root && root.Language is null && root.XmlLanguage is null )
        {
            findings.Add( new( AccessibilityRule.MissingDocumentLanguage, AccessibilitySeverity.Error, path, root.Start, root.OpenEnd - root.Start, HtmlTags.Html ) );
        }
    }

    /// <summary>Headings in order: empty ones, levels that skip a level after the previous heading, and repeated texts at one level.</summary>
    private static int CheckHeadings( List<AccessibilityFinding> findings, string path, string source, SourceElement[] elements, int previousLevel )
    {
        HashSet<( int Level, string Text )> seen = [];
        foreach ( var heading in elements.Where( element => element.InBody && HtmlGrammar.Headings.Contains( element.Local ) ).OrderBy( element => element.Start ) )
        {
            var level = heading.Local[ 1 ] - '0';
            var text = Text( source, heading );
            AccessibilityFinding Finding( AccessibilityRule rule, AccessibilitySeverity severity ) => new( rule, severity, path, heading.Start, heading.OpenEnd - heading.Start, text );
            if ( text.Length == 0 && !Named( heading ) )
            {
                findings.Add( Finding( AccessibilityRule.EmptyHeading, AccessibilitySeverity.Error ) );
            }
            else if ( !seen.Add( ( level, text ) ) )
            {
                findings.Add( Finding( AccessibilityRule.DuplicateHeading, AccessibilitySeverity.Warning ) );
            }

            if ( previousLevel > 0 && level > previousLevel + 1 )
            {
                findings.Add( Finding( AccessibilityRule.SkippedHeadingLevel, AccessibilitySeverity.Warning ) );
            }

            previousLevel = level;
        }

        return previousLevel;
    }

    private static AccessibilityFinding? Check( string path, string source, SourceElement[] elements, SourceElement element )
    {
        AccessibilityFinding Finding( AccessibilityRule rule, AccessibilitySeverity severity, string evidence ) =>
            new( rule, severity, path, element.Start, element.OpenEnd - element.Start, evidence );
        var src = element.Attribute( MarkupAttributes.Src, "" ) ?? element.Local;
        if ( element.Local == HtmlTags.Image && element.Namespace == XmlNamespaces.Xhtml && element.Attribute( MarkupAttributes.Alt, "" ) is null && !Hidden( element ) )
            return Finding( AccessibilityRule.ImageWithoutAlternative, AccessibilitySeverity.Error, src );
        if ( element.Local == HtmlTags.Svg && element.Namespace == XmlNamespaces.Svg && !Hidden( element ) && !Named( element ) &&
            !elements.Any( child => child.Local == HtmlTags.Title && child.Start > element.Start && child.End <= element.End && Text( source, child ).Length > 0 ) &&
            !elements.Any( parent => parent.Local == HtmlTags.Svg && parent.Start < element.Start && parent.End >= element.End ) )
            return Finding( AccessibilityRule.SvgWithoutName, AccessibilitySeverity.Warning, HtmlTags.Svg );
        if ( element.Local == HtmlTags.Anchor && element.Attribute( MarkupAttributes.Href, "" ) is not null && !element.Empty && !Hidden( element ) &&
            Text( source, element ).Length == 0 && !Named( element ) &&
            !elements.Any( child => child.Local == HtmlTags.Image && child.Start > element.Start && child.End <= element.End && !string.IsNullOrWhiteSpace( child.Attribute( MarkupAttributes.Alt, "" ) ) ) )
            return Finding( AccessibilityRule.LinkWithoutText, AccessibilitySeverity.Error, element.Attribute( MarkupAttributes.Href, "" )! );
        if ( element.Local == HtmlTags.Table && !Hidden( element ) &&
            !elements.Any( cell => cell.Local == HtmlTags.TableHeader && cell.Start > element.Start && cell.End <= element.End ) )
            return Finding( AccessibilityRule.TableWithoutHeaders, AccessibilitySeverity.Warning, HtmlTags.Table );
        return null;
    }

    private static bool Named( SourceElement element ) =>
        !string.IsNullOrWhiteSpace( element.Attribute( MarkupAttributes.AriaLabel, "" ) ) || !string.IsNullOrWhiteSpace( element.Attribute( MarkupAttributes.AriaLabelledby, "" ) ) ||
        !string.IsNullOrWhiteSpace( element.Attribute( MarkupAttributes.Title, "" ) );

    private static bool Hidden( SourceElement element ) =>
        element.Attribute( MarkupAttributes.AriaHidden, "" ) == "true" || element.Role is { } role && HtmlGrammar.PresentationRoles.Contains( role );

    private static string Text( string source, SourceElement element ) => element.Empty
        ? ""
        : Spaces().Replace( WebUtility.HtmlDecode( Tags().Replace( source[ element.OpenEnd .. element.CloseStart ], " " ) ), " " ).Trim();
}
