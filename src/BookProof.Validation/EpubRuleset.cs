using System.Xml;
using System.Xml.Linq;
using Vipl.BookProof.Validation.Localization;

namespace Vipl.BookProof.Validation;

public enum EpubRuleset
{
    Custom, Epub3, Epub2
}

internal sealed record EpubRulesetFinding( InspectionRule Rule, string Path, InspectionMessage Message );

internal static class EpubRulesetInspection
{
    internal static IEnumerable<EpubRulesetFinding> Check( Book book, EpubRuleset ruleset )
    {
        if ( ruleset == EpubRuleset.Custom )
        {
            yield break;
        }
        if ( book.PackagePath is not { } path || !book.Resources.TryGetValue( path, out var bytes ) )
        {
            yield return new( InspectionRule.EpubPackageVersion, book.Name, new( nameof( ValidationErrors.EpubRulesetPackageMissing ) ) );
            yield break;
        }
        if ( Parse( Book.Decode( bytes ) ) is not { } package )
        {
            yield return new( InspectionRule.EpubPackageVersion, path, new( nameof( ValidationErrors.EpubRulesetPackageMissing ) ) );
            yield break;
        }
        var expected = ruleset == EpubRuleset.Epub2 ? "2.0" : "3.0";
        if ( ( string? ) package.Root?.Attribute( "version" ) != expected )
        {
            yield return new( InspectionRule.EpubPackageVersion, path,
                new( nameof( ValidationErrors.EpubRulesetVersionMismatch ), expected, ( string? ) package.Root?.Attribute( "version" ) ?? "—" ) );
        }

        var manifest = EpubFormat.PackageChildren( package, EpubElements.Manifest ).ToArray();
        foreach ( var finding in ruleset == EpubRuleset.Epub2 ? CheckEpub2( book, path, package, manifest ) : CheckEpub3( book, path, manifest ) )
        {
            yield return finding;
        }
    }

    private static IEnumerable<EpubRulesetFinding> CheckEpub2( Book book, string path, XDocument package, XElement[] manifest )
    {
        var spine = package.Root?.Elements().FirstOrDefault( element => element.Name.LocalName == EpubElements.Spine );
        var toc = ( string? ) spine?.Attribute( "toc" );
        var item = toc is null ? null : manifest.FirstOrDefault( candidate => ( string? ) candidate.Attribute( MarkupAttributes.Id ) == toc );
        if ( item is null || ( string? ) item.Attribute( "media-type" ) != EpubFormat.MediaTypeFor( EpubFormat.NcxExtension ) ||
            Resolve( path, ( string? ) item.Attribute( MarkupAttributes.Href ) ) is not { } ncx )
        {
            yield return new( InspectionRule.EpubNavigationDocument, path, new( nameof( ValidationErrors.Epub2RequiresNcxManifestItem ) ) );
        }
        else if ( !book.Resources.TryGetValue( ncx, out var bytes ) || Parse( Book.Decode( bytes ) )?.Root is not { } navigation ||
            navigation.Name != NcxNamespace + "ncx" ||
            !navigation.Elements( NcxNamespace + "navMap" ).Elements( NcxNamespace + "navPoint" ).Any() )
        {
            yield return new( InspectionRule.EpubNavigationDocument, ncx, new( nameof( ValidationErrors.Epub2RequiresNcxNavigationMap ) ) );
        }

        foreach ( var document in book.AllDocuments )
        {
            var incompatible = document.Dom.All
                .Select( element => element.LocalName )
                .Where( tag => tag is HtmlTags.Nav or HtmlTags.Section or HtmlTags.Article or HtmlTags.Aside or HtmlTags.Figure or HtmlTags.FigureCaption )
                .Distinct( StringComparer.Ordinal ).Order( StringComparer.Ordinal ).ToArray();
            if ( incompatible.Length > 0 )
            {
                yield return new( InspectionRule.EpubContentCompatibility, document.Path,
                    new( nameof( ValidationErrors.Epub2UnsupportedContent ), string.Join( ", ", incompatible ) ) );
            }
        }
    }

    private static readonly XNamespace NcxNamespace = XmlNamespaces.Ncx;

    private static IEnumerable<EpubRulesetFinding> CheckEpub3( Book book, string path, XElement[] manifest )
    {
        var marked = manifest
            .Where( item => Tokens( ( string? ) item.Attribute( "properties" ) ).Contains( "nav", StringComparer.Ordinal ) ).ToArray();
        if ( marked.Length != 1 || ( string? ) marked[ 0 ].Attribute( "media-type" ) != EpubFormat.Xhtml || Resolve( path, ( string? ) marked[ 0 ].Attribute( MarkupAttributes.Href ) ) is not { } navPath )
        {
            yield return new( InspectionRule.EpubNavigationDocument, path, new( nameof( ValidationErrors.Epub3RequiresNavigationItem ) ) );
            yield break;
        }
        XNamespace epub = XmlNamespaces.Epub;
        XNamespace xhtml = XmlNamespaces.Xhtml;
        if ( !book.Resources.TryGetValue( navPath, out var nav ) || Parse( Book.Decode( nav ) ) is not { } navigation ||
            !navigation.Descendants( xhtml + HtmlTags.Nav ).Any( element => Tokens( ( string? ) element.Attribute( epub + MarkupAttributes.Type ) ).Contains( "toc", StringComparer.Ordinal ) ) )
        {
            yield return new( InspectionRule.EpubNavigationDocument, navPath, new( nameof( ValidationErrors.Epub3RequiresNavigationToc ) ) );
        }
    }

    private static string[] Tokens( string? value ) => value?.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ?? [];

    private static XDocument? Parse( string source )
    {
        try
        {
            return XDocument.Parse( source );
        }
        catch ( XmlException )
        {
            return null;
        }
    }

    private static string? Resolve( string path, string? href )
    {
        if ( string.IsNullOrWhiteSpace( href ) || Book.IsRemote( href ) )
            return null;
        try
        {
            return Book.ResolvePath( path, href );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
