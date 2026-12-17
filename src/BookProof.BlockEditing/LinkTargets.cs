using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.Projects.Localization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;

namespace Vipl.BookProof.BlockEditing;

/// <summary>What a cross-reference can point to.</summary>
public enum CrossReferenceKind
{
    Heading, Figure, Table, Anchor
}

/// <summary>A cross-reference target: the relative link to it, its visible text and its kind.</summary>
public sealed record CrossReferenceTarget( string Href, string Label, CrossReferenceKind Kind );

/// <summary>An immutable view of packaged resources and current drafts, safe to inspect away from the UI thread.</summary>
public sealed partial class LinkTargets
{
    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();

    private readonly ImmutableArray<string> _documents;
    private readonly ImmutableDictionary<string, ImmutableArray<byte>> _resources;
    private readonly ImmutableDictionary<string, string> _sources;
    private readonly ImmutableHashSet<string> _xmlPaths;

    private LinkTargets( EditingSession session )
    {
        var book = session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
        _resources = book.Resources.Snapshot();
        _sources = session.CaptureRevisionSources();
        _documents = [ .. book.Documents.Select( document => document.Path ) ];
        _xmlPaths = book.GetResourceCatalog()
            .Where( resource => resource.IsContent || resource.IsText && ResourceSource.SyntaxFor( resource ) == ResourceSyntax.Xml )
            .Select( resource => resource.Path )
            .ToImmutableHashSet( StringComparer.Ordinal );
    }

    public static LinkTargets Capture( EditingSession session ) => new( session );

    public IReadOnlyList<string> Suggestions( string from, CancellationToken ct = default )
    {
        var result = ImmutableArray.CreateBuilder<string>();
        foreach ( var path in _xmlPaths.Order( StringComparer.Ordinal ) )
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var ids = SourceXml.Read( Source( path ), ct )
                    .Where( element => !string.IsNullOrEmpty( element.Id ) )
                    .GroupBy( element => element.Id, StringComparer.Ordinal );
                result.AddRange( ids
                    .Where( group => group.Count() == 1 )
                    .Select( group =>
                    ( path == from ? "" : SourceNavigation.Relative( from, path ) ) + "#" + Uri.EscapeDataString( group.Key! ) ) );
            }
            catch ( XmlException )
            {
                // Invalid drafts remain intact and do not contribute guessed targets.
            }
        }
        return result.ToImmutable();
    }

    /// <summary>
    /// Headings, figures, tables and plain anchors that have a unique ID, in spine order, each with the text a reader sees there (a
    /// figure or table by its caption) and a link relative to <paramref name="from"/>. Invalid drafts contribute no targets.
    /// </summary>
    public IReadOnlyList<CrossReferenceTarget> CrossReferences( string from, CancellationToken ct = default )
    {
        var result = new List<CrossReferenceTarget>();
        foreach ( var path in _documents )
        {
            ct.ThrowIfCancellationRequested();
            SourceElement[] elements;
            var source = Source( path );
            try
            {
                elements = [ .. SourceXml.Read( source, ct ).Where( element => element is { InBody: true, Namespace: XmlNamespaces.Xhtml } ).OrderBy( element => element.Start ) ];
            }
            catch ( XmlException )
            {
                continue;
            }

            var unique = elements
                .Where( element => !string.IsNullOrEmpty( element.Id ) )
                .GroupBy( element => element.Id, StringComparer.Ordinal )
                .Where( group => group.Count() == 1 )
                .Select( group => group.Single() );
            foreach ( var element in unique )
            {
                if ( Kind( element ) is not { } kind )
                    continue;
                var labelled = kind is CrossReferenceKind.Figure or CrossReferenceKind.Table
                    ? elements.FirstOrDefault( child => child.Start > element.Start && child.End <= element.End && child.Local is HtmlTags.FigureCaption or HtmlTags.Caption ) ?? element
                    : element;
                var label = Text( source, labelled );
                if ( label.Length == 0 )
                    continue;
                result.Add( new( ( path == from ? "" : SourceNavigation.Relative( from, path ) ) + "#" + Uri.EscapeDataString( element.Id! ), label, kind ) );
            }
        }

        return result;
    }

    private static CrossReferenceKind? Kind( SourceElement element ) => element.Local switch
    {
        _ when HtmlGrammar.Headings.Contains( element.Local ) => CrossReferenceKind.Heading,
        HtmlTags.Figure => CrossReferenceKind.Figure,
        HtmlTags.Table => CrossReferenceKind.Table,
        HtmlTags.Anchor when element.Attribute( MarkupAttributes.Href, "" ) is null && !element.IsSemanticReference => CrossReferenceKind.Anchor,
        _ => null
    };

    private static string Text( string source, SourceElement element ) => element.Empty ? ""
        : string.Join( ' ',
            WebUtility.HtmlDecode( Tags().Replace( source[ element.OpenEnd .. element.CloseStart ], " " ) ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );

    public void Validate( string from, string reference, string? currentSource = null, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( string.IsNullOrWhiteSpace( reference ) || reference != reference.Trim() || reference.Any( char.IsControl ) )
        {
            throw new InvalidDataException( BlockEditingErrors.LinkReferenceRequired );
        }
        if ( reference.StartsWith( "//", StringComparison.Ordinal ) || Uri.TryCreate( reference, UriKind.Absolute, out _ ) )
        {
            if ( !LinkUris.IsAllowedExternal( reference ) || LinkUris.IsExecutable( reference ) || !Uri.IsWellFormedUriString( reference, UriKind.Absolute ) )
            {
                throw new InvalidDataException( BlockEditingErrors.LinkProtocolNotAllowed );
            }
            return;
        }
        var target = SourceNavigation.Resolve( _resources.Keys.ToImmutableHashSet( StringComparer.Ordinal ), from, reference );
        if ( target.Fragment is not { } fragment )
            return;
        if ( !_xmlPaths.Contains( target.Path ) )
        {
            throw new InvalidDataException( BlockEditingErrors.LinkFragmentRequiresXml );
        }
        SourceNavigation.FindId( target.Path == from && currentSource is not null ? currentSource : Source( target.Path ), fragment, ct: ct );
    }

    private string Source( string path ) => _sources.GetValueOrDefault( path ) ?? Book.Decode( _resources[ path ] );
}
