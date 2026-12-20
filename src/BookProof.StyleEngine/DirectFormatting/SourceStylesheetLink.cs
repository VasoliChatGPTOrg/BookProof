using System.Security;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

/// <summary>Places the owned override link last in head while retaining source and selection offsets.</summary>
public static class SourceStylesheetLink
{
    internal static SourceStructureResult EnsureLast( string path, SourceStructureResult source, string stylesheet, CancellationToken ct )
    {
        var preview = Preview( path, source.Text, stylesheet, ct );
        return new( preview.After, preview.MapOffset( source.Anchor ), preview.MapOffset( source.Active ) );
    }

    public static SourceCleanupPreview Preview( string path, string source, string stylesheet, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).ToArray();
        var head = elements.FirstOrDefault( element => element is { Local: HtmlTags.Head, Namespace: XmlNamespaces.Xhtml, Empty: false } )
            ?? throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.NeedsAnXHTMLHeadForItsStylesheetLink, path ) );
        var links = elements.Where( element => element.Start > head.Start && element.End <= head.End &&
                                               element is { Local: HtmlTags.Link, Namespace: XmlNamespaces.Xhtml } &&
                                               element.Attribute( MarkupAttributes.Rel, "" )?.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Contains( HtmlGrammar.StylesheetRelation, StringComparer.OrdinalIgnoreCase ) == true &&
                                               ResolvesTo( path, element.Attribute( MarkupAttributes.Href, "" ), stylesheet ) ).ToArray();
        if ( links.Length == 1 && !elements.Any( element => element.Start > links[ 0 ].End && element.Start < head.CloseStart &&
            element.Local is HtmlTags.Link or HtmlTags.Style ) )
            return SourceCleanupPreview.Apply( source, [], ct );

        var name = head.Name[ .. ( head.Name.IndexOf( ':' ) + 1 ) ] + HtmlTags.Link;
        var link = links.FirstOrDefault() is { } existing ? source[ existing.Start .. existing.End ] :
            $"<{name} {MarkupAttributes.Rel}=\"{HtmlGrammar.StylesheetRelation}\" {MarkupAttributes.Type}=\"{EpubFormat.Css}\" {MarkupAttributes.Href}=\"{SecurityElement.Escape( SourceNavigation.Relative( path, stylesheet ) )}\"/>";
        var changes = links.Select( element => new SourceCleanupChange( element.Start, element.End - element.Start,
            source[ element.Start .. element.End ], "", StyleEngineErrors.DirectStylesheetLinkChange ) ).ToList();
        changes.Add( new( head.CloseStart, 0, "", link, StyleEngineErrors.DirectStylesheetLinkChange ) );
        return SourceCleanupPreview.Apply( source, changes, ct );
    }

    private static bool ResolvesTo( string document, string? href, string stylesheet )
    {
        if ( string.IsNullOrEmpty( href ) || Book.IsRemote( href ) )
            return false;
        try
        {
            return Book.ResolvePath( document, href ) == stylesheet;
        }
        catch ( Exception error ) when ( error is ArgumentException or InvalidDataException or FormatException )
        {
            return false;
        }
    }
}
