using Vipl.BookProof.DocumentNavigation.Localization;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using Vipl.BookProof.Markup;

namespace Vipl.BookProof.DocumentNavigation;

public enum SourceLandmarkKind
{
    Element, Heading, PrintedPage
}

public sealed record SourceLandmark( string Label, string? Id, int Offset, int Line )
{
    public SourceLandmarkKind Kind { get; init; }
    public string? PrintedLabel { get; init; }
}

public static partial class SourceOutline
{
    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex LandmarkWhitespace();

    private const int OutlineExcerptLength = 80;

    /// <summary>Parse source references rather than searching for heading text or duplicate identifiers.</summary>
    public static IReadOnlyList<SourceLandmark> Read( string source )
    {
        using var dom = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } ).ParseDocument( source );
        return dom.All
            .Where( e => e.SourceReference is not null && ( !string.IsNullOrEmpty( e.Id ) || Semantics.IsPage( e ) || HtmlGrammar.Headings.Contains( e.LocalName ) ) )
            .Select( e =>
            {
                var text = LandmarkWhitespace().Replace( e.TextContent, " " ).Trim();
                if ( Semantics.IsPage( e ) )
                {
                    return new SourceLandmark( ErrorText.Format( DocumentNavigationErrors.EpubPageLandmark, Semantics.PageLabel( e ) ) + ( !string.IsNullOrEmpty( e.Id ) ? ErrorText.Format( DocumentNavigationErrors.LandmarkIdSuffix, e.Id ) : "" ),
                        string.IsNullOrEmpty( e.Id ) ? null : e.Id,
                        e.SourceReference!.Position.Index,
                        e.SourceReference.Position.Line )
                    {
                        Kind = SourceLandmarkKind.PrintedPage,
                        PrintedLabel = Semantics.PageLabel( e )
                    };
                }

                return new SourceLandmark( e.LocalName + ( !string.IsNullOrEmpty( e.Id ) ? " #" + e.Id : "" ) + " · " + text[ .. Math.Min( OutlineExcerptLength, text.Length ) ],
                    string.IsNullOrEmpty( e.Id ) ? null : e.Id,
                    e.SourceReference!.Position.Index,
                    e.SourceReference.Position.Line )
                {
                    Kind = HtmlGrammar.Headings.Contains( e.LocalName ) ? SourceLandmarkKind.Heading : SourceLandmarkKind.Element
                };
            } )
            .ToList();
    }
}
