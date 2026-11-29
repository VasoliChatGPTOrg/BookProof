using System.Xml;
using System.Xml.Linq;

namespace BookProof.Core;

public enum EpubRuleset
{
    Custom, Epub3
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
            yield return new( InspectionRule.EpubPackageVersion, book.Name, new( nameof( ErrorText.EpubRulesetPackageMissing ) ) );
            yield break;
        }
        if ( Parse( Book.Decode( bytes ) ) is not { } package )
        {
            yield return new( InspectionRule.EpubPackageVersion, path, new( nameof( ErrorText.EpubRulesetPackageMissing ) ) );
            yield break;
        }
        if ( ( string? ) package.Root?.Attribute( "version" ) != "3.0" )
        {
            yield return new( InspectionRule.EpubPackageVersion, path,
                new( nameof( ErrorText.EpubRulesetVersionMismatch ), "3.0", ( string? ) package.Root?.Attribute( "version" ) ?? "—" ) );
        }

        var marked = EpubFormat.PackageChildren( package, EpubElements.Manifest )
            .Where( item => Tokens( ( string? ) item.Attribute( "properties" ) ).Contains( "nav", StringComparer.Ordinal ) ).ToArray();
        if ( marked.Length != 1 || ( string? ) marked[ 0 ].Attribute( "media-type" ) != EpubFormat.Xhtml || Resolve( path, ( string? ) marked[ 0 ].Attribute( MarkupAttributes.Href ) ) is not { } navPath )
        {
            yield return new( InspectionRule.EpubNavigationDocument, path, new( nameof( ErrorText.Epub3RequiresNavigationItem ) ) );
            yield break;
        }
        XNamespace epub = XmlNamespaces.Epub;
        XNamespace xhtml = XmlNamespaces.Xhtml;
        if ( !book.Resources.TryGetValue( navPath, out var nav ) || Parse( Book.Decode( nav ) ) is not { } navigation ||
            !navigation.Descendants( xhtml + HtmlTags.Nav ).Any( element => Tokens( ( string? ) element.Attribute( epub + MarkupAttributes.Type ) ).Contains( "toc", StringComparer.Ordinal ) ) )
        {
            yield return new( InspectionRule.EpubNavigationDocument, navPath, new( nameof( ErrorText.Epub3RequiresNavigationToc ) ) );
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
