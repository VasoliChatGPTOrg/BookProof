using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.RichContent;

public sealed record SourceLinkTarget( bool Existing, string Href );

public sealed record LinkEdit( string Href, bool Remove = false );

/// <summary>Exact source edits for anchors; text, author identities and every unrelated source range are preserved.</summary>
public static class SourceLinks
{
    public static SourceLinkTarget Describe( string source, int anchor, int active, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var link = ContainingLink( elements, anchor, active );
        if ( link is not null )
            return new( true, link.Attribute( MarkupAttributes.Href, "" ) ?? "" );
        return anchor == active ? throw new InvalidDataException( RichContentText.SelectLinkTextOrExistingAnchor ) : new( false, "" );
    }

    public static SourceStructureResult Apply( string source, int anchor, int active, LinkEdit edit, ValidationProfile profile, LinkTargets targets, string path, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var link = ContainingLink( elements, anchor, active );
        if ( edit.Remove )
        {
            return Remove( source, anchor, active, link ?? throw new InvalidDataException( RichContentText.SelectLinkTextOrExistingAnchor ), ct );
        }
        profile.ValidateConfiguration();
        if ( elements.Any( SourceNavigation.DeclaresBase ) )
        {
            throw new InvalidDataException( SourceModelErrors.ThisSourceDeclaresABaseURIUseBookTo );
        }
        if ( !profile.AllowedElements.Contains( HtmlTags.Anchor ) || !profile.AllowedAttributes.Contains( MarkupAttributes.Href ) )
        {
            throw new InvalidDataException( RichContentText.ActiveProfileDisallowsLinks );
        }
        targets.Validate( path, edit.Href, source, ct );
        var value = SourceAttributes.Assignment( MarkupAttributes.Href, edit.Href );
        if ( link is null )
            return Insert( source, anchor, active, value, ct );
        var change = SourceAttributes.Set( source, link, MarkupAttributes.Href, edit.Href, RichContentText.UpdateSourceLink );
        return ApplyChanges( source, anchor, active, change is null ? [] : [ change ], ct );
    }

    private static SourceStructureResult Insert( string source, int anchor, int active, string attribute, CancellationToken ct )
    {
        var wrapped = SourceTags.Wrap( source, anchor, active, HtmlTags.Span );
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        var elements = SourceXml.Read( wrapped.Text, ct ).ToArray();
        var parent = elements.Single( element => element.Start == start && element.Local == HtmlTags.Span );
        if ( elements.Any( element => element is { Namespace: XmlNamespaces.Xhtml, Local: HtmlTags.Anchor } &&
                                      ( element.Start < parent.Start && element.End > parent.End || element.Start > parent.Start && element.End < parent.End ) ) )
        {
            throw new InvalidDataException( RichContentText.LinkSelectionOverlapsAnchor );
        }
        var prefix = parent.Name[ .. ( parent.Name.IndexOf( ':' ) + 1 ) ];
        var opening = "<" + prefix + HtmlTags.Anchor + " " + attribute + ">";
        var text = SourceText.ApplyEdits( source, [ ( start, 0, opening ), ( end, 0, "</" + prefix + HtmlTags.Anchor + ">" ) ], ct );
        return new( text, anchor + opening.Length, active + opening.Length );
    }

    private static SourceStructureResult Remove( string source, int anchor, int active, SourceElement link, CancellationToken ct )
    {
        var retained = link.Attributes.Where( attribute => attribute.Local != MarkupAttributes.Href || attribute.Namespace.Length != 0 ).ToArray();
        List<SourceCleanupChange> changes = [];
        if ( retained.Length == 0 )
        {
            changes.Add( Change( source, link.Start, link.OpenEnd - link.Start, "" ) );
            if ( !link.Empty )
            {
                changes.Add( Change( source, link.CloseStart, link.End - link.CloseStart, "" ) );
            }
        }
        else
        {
            var name = link.Name[ .. ( link.Name.IndexOf( ':' ) + 1 ) ] + HtmlTags.Span;
            changes.Add( Change( source, link.NameStart, link.Name.Length, name ) );
            if ( !link.Empty )
            {
                changes.Add( Change( source, link.CloseStart + 2, link.Name.Length, name ) );
            }
            changes.AddRange( link.Attributes.Except( retained ).Select( attribute => Change( source, attribute.Start, attribute.End - attribute.Start, "" ) ) );
        }
        return ApplyChanges( source, anchor, active, changes, ct );
    }

    private static SourceCleanupChange Change( string source, int start, int length, string text ) => new( start, length, source.Substring( start, length ), text, RichContentText.UpdateSourceLink );

    private static SourceStructureResult ApplyChanges( string source, int anchor, int active, IEnumerable<SourceCleanupChange> changes, CancellationToken ct )
    {
        var preview = SourceCleanupPreview.Apply( source, changes, ct );
        return new( preview.After, preview.MapOffset( anchor ), preview.MapOffset( active ) );
    }

    private static SourceElement? ContainingLink( SourceElement[] elements, int anchor, int active ) => elements
        .Where( element => element is { InBody: true, Namespace: XmlNamespaces.Xhtml, Local: HtmlTags.Anchor } &&
                           element.Start <= Math.Min( anchor, active ) && element.End >= Math.Max( anchor, active ) && ( anchor != active || active < element.End ) )
        .MinBy( element => element.End - element.Start );
}
