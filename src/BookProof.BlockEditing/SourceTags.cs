using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.BlockEditing;

/// <summary>Preserves selection direction, markup and ID references while rewriting XHTML tags.</summary>
public static class SourceTags
{
    internal static SourceStructureResult RemoveElement( Book book, string path, int anchor, int active, string tag, string selectTarget, CancellationToken ct )
    {
        var source = book.GetDocumentSource( path );
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var target = SourceXml.At( elements.Where( element => element is { InBody: true, Namespace: XmlNamespaces.Xhtml } && element.Local == tag ), anchor, active )
            ?? throw new InvalidDataException( selectTarget );
        foreach ( var member in elements.Where( element => element.Start >= target.Start && element.End <= target.End ) )
        {
            if ( member.Id is { Length: > 0 } id )
            {
                ElementAttributes.RequireUnreferencedId( book, path, id, target.Start, target.End, ct );
            }
        }
        var updated = SourceText.ApplyEdits( source, [ ( target.Start, target.End - target.Start, "" ) ], ct );
        return new( updated, target.Start, target.Start );
    }

    public static readonly IReadOnlyList<string> InlineTags = HtmlGrammar.EditableInline;
    public static readonly IReadOnlyList<string> ParagraphTags = HtmlGrammar.Paragraphs;

    public static SourceStructureResult Wrap( string source, int anchor, int active, string tag )
    {
        SourceStructure.CheckRange( source, anchor, active );
        if ( !InlineTags.Contains( tag ) )
        {
            throw new InvalidDataException( BlockEditingErrors.ChooseASupportedInlineWrapper );
        }

        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        if ( start == end )
        {
            throw new InvalidDataException( BlockEditingErrors.SelectSourceContentToWrapFirst );
        }

        var parent = SourceXml.At( Elements( source ), anchor, active );
        var prefix = parent?.Name is { } name ? name[ .. ( name.IndexOf( ':' ) + 1 ) ] : "";
        var opening = "<" + prefix + tag + ">";
        var result = source[ .. start ] + opening + source[ start .. end ] + "</" + prefix + tag + ">" + source[ end .. ];
        SourceText.ValidateXhtml( result );
        var elements = Elements( result );
        var wrapper = elements.SingleOrDefault( e => e.Start == start && e.Local == tag && e.Namespace == XmlNamespaces.Xhtml );
        if ( wrapper is null || !wrapper.InBody || !AllowsPhrasingParent( elements, wrapper ) || HasUnsupportedDescendant( elements, wrapper ) )
        {
            throw new InvalidDataException( BlockEditingErrors.WrapOnlyCompletePhrasingContentInsideTheXHTMLBody );
        }

        return new( result, anchor + opening.Length, active + opening.Length );
    }

    public static SourceStructureResult Unwrap( string source, int anchor, int active )
    {
        SourceStructure.CheckRange( source, anchor, active );
        var elements = Elements( source );
        var element = At( elements, anchor, active );
        if ( !element.InBody || element.Namespace != XmlNamespaces.Xhtml || !InlineTags.Contains( element.Local ) || element.Empty )
        {
            throw new InvalidDataException( BlockEditingErrors.ChooseANonemptySupportedInlineElementToUnwrap );
        }

        if ( !AllowsPhrasingParent( elements, element ) || HasUnsupportedDescendant( elements, element ) )
        {
            throw new InvalidDataException( BlockEditingErrors.UnwrapOnlySupportedPhrasingContentInACompatibleParent );
        }

        if ( element.AttributeCount != 0 )
        {
            throw new InvalidDataException( BlockEditingErrors.UnwrapWouldRemoveAttributesSuchAsIDsLanguageClasses );
        }

        var changes = new[]
        {
            new SourceCleanupChange( element.Start, element.OpenEnd - element.Start, source[ element.Start .. element.OpenEnd ], "", SourceModelErrors.RemoveOpeningTag ),
            new SourceCleanupChange( element.CloseStart, element.End - element.CloseStart, source[ element.CloseStart .. element.End ], "", SourceModelErrors.RemoveClosingTag )
        };
        return Apply( source, anchor, active, changes );
    }

    public static SourceStructureResult Rename( string source, int anchor, int active, string tag )
    {
        SourceStructure.CheckRange( source, anchor, active );
        var elements = Elements( source );
        var element = At( elements, anchor, active );
        var inline = InlineTags.Contains( element.Local ) && InlineTags.Contains( tag );
        var paragraph = ParagraphTags.Contains( element.Local ) && ParagraphTags.Contains( tag );
        if ( !element.InBody || element.Namespace != XmlNamespaces.Xhtml || ( !inline && !paragraph ) )
        {
            throw new InvalidDataException( BlockEditingErrors.RenameWithinSupportedInlineTagsOrWithinParagraphHeading );
        }

        if ( HasUnsupportedDescendant( elements, element ) )
        {
            throw new InvalidDataException( BlockEditingErrors.ThisElementContainsBlockOrUnsupportedContentRenameIt );
        }

        var prefix = element.Name.Contains( ':' ) ? element.Name[ .. ( element.Name.IndexOf( ':' ) + 1 ) ] : "";
        var name = prefix + tag;
        var changes = new List<SourceCleanupChange>
        {
            new( element.NameStart, element.Name.Length, element.Name, name, BlockEditingErrors.RenameOpeningTag )
        };
        if ( !element.Empty )
        {
            changes.Add( new( element.CloseStart + 2, element.Name.Length, element.Name, name, BlockEditingErrors.RenameClosingTag ) );
        }

        return Apply( source, anchor, active, changes );
    }

    private static SourceStructureResult Apply( string source, int anchor, int active, IReadOnlyList<SourceCleanupChange> changes )
    {
        var edit = SourceCleanupPreview.Apply( source, changes );
        return new( edit.After, edit.MapOffset( anchor ), edit.MapOffset( active ) );
    }

    private static bool HasUnsupportedDescendant( List<SourceElement> elements, SourceElement parent ) =>
        elements.Any( element => element.Start > parent.Start && element.End < parent.End &&
            ( element.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.Phrasing.Contains( element.Local ) ) );

    private static bool AllowsPhrasingParent( List<SourceElement> elements, SourceElement element )
    {
        var parent = elements.Where( e => e.Start < element.Start && e.End > element.End ).OrderBy( e => e.End - e.Start ).FirstOrDefault();
        return parent is not null && parent.Namespace == XmlNamespaces.Xhtml && HtmlGrammar.PhrasingParents.Contains( parent.Local );
    }

    private static SourceElement At( List<SourceElement> elements, int anchor, int active ) => SourceXml.At( elements, anchor, active )
        ?? throw new InvalidDataException( BlockEditingErrors.PlaceTheCaretInsideAnXHTMLElementOrSelect );

    private static List<SourceElement> Elements( string source ) => [ .. SourceXml.Read( source ) ];
}
