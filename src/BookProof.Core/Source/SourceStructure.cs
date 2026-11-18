
namespace BookProof.Core;

public sealed record SourceStructureResult( string Text, int Anchor, int Active );

/// <summary>Conservative structural commands for exact, well-formed XHTML source ranges.</summary>
public static class SourceStructure
{
    public static readonly IReadOnlyList<string> InlineTags = HtmlGrammar.EditableInline;
    public static readonly IReadOnlyList<string> ParagraphTags = HtmlGrammar.Paragraphs;

    public static SourceStructureResult Wrap( string source, int anchor, int active, string tag )
    {
        CheckRange( source, anchor, active );
        if ( !InlineTags.Contains( tag ) )
        {
            throw new InvalidDataException( ErrorText.ChooseASupportedInlineWrapper );
        }

        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        if ( start == end )
        {
            throw new InvalidDataException( ErrorText.SelectSourceContentToWrapFirst );
        }

        var opening = "<" + tag + ">";
        var result = source[ .. start ] + opening + source[ start .. end ] + "</" + tag + ">" + source[ end .. ];
        SourceBuffer.ValidateXhtml( result );
        var elements = Elements( result );
        var wrapper = elements.SingleOrDefault( e => e.Start == start && e.Local == tag && e.Namespace == XmlNamespaces.Xhtml );
        if ( wrapper is null || !wrapper.InBody || !AllowsPhrasingParent( elements, wrapper ) || elements.Any( e => e.Start > wrapper.Start && e.End < wrapper.End && ( e.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.Phrasing.Contains( e.Local ) ) ) )
        {
            throw new InvalidDataException( ErrorText.WrapOnlyCompletePhrasingContentInsideTheXHTMLBody );
        }

        return new( result, anchor + opening.Length, active + opening.Length );
    }

    public static SourceStructureResult Unwrap( string source, int anchor, int active )
    {
        CheckRange( source, anchor, active );
        var elements = Elements( source );
        var element = At( elements, anchor, active );
        if ( !element.InBody || element.Namespace != XmlNamespaces.Xhtml || !InlineTags.Contains( element.Local ) || element.Empty )
        {
            throw new InvalidDataException( ErrorText.ChooseANonemptySupportedInlineElementToUnwrap );
        }

        if ( !AllowsPhrasingParent( elements, element ) || elements.Any( e => e.Start > element.Start && e.End < element.End && ( e.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.Phrasing.Contains( e.Local ) ) ) )
        {
            throw new InvalidDataException( ErrorText.UnwrapOnlySupportedPhrasingContentInACompatibleParent );
        }

        if ( element.AttributeCount != 0 )
        {
            throw new InvalidDataException( ErrorText.UnwrapWouldRemoveAttributesSuchAsIDsLanguageClasses );
        }

        var changes = new[]
        {
            new SourceCleanupChange( element.Start, element.OpenEnd - element.Start, source[ element.Start .. element.OpenEnd ], "", "Remove opening tag" ),
            new SourceCleanupChange( element.CloseStart, element.End - element.CloseStart, source[ element.CloseStart .. element.End ], "", "Remove closing tag" )
        };
        return Apply( source, anchor, active, changes );
    }

    public static SourceStructureResult Rename( string source, int anchor, int active, string tag )
    {
        CheckRange( source, anchor, active );
        var elements = Elements( source );
        var element = At( elements, anchor, active );
        var inline = InlineTags.Contains( element.Local ) && InlineTags.Contains( tag );
        var paragraph = ParagraphTags.Contains( element.Local ) && ParagraphTags.Contains( tag );
        if ( !element.InBody || element.Namespace != XmlNamespaces.Xhtml || ( !inline && !paragraph ) )
        {
            throw new InvalidDataException( ErrorText.RenameWithinSupportedInlineTagsOrWithinParagraphHeading );
        }

        if ( elements.Any( e => e.Start > element.Start && e.End < element.End && ( e.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.Phrasing.Contains( e.Local ) ) ) )
        {
            throw new InvalidDataException( ErrorText.ThisElementContainsBlockOrUnsupportedContentRenameIt );
        }

        var prefix = element.Name.Contains( ':' ) ? element.Name[ .. ( element.Name.IndexOf( ':' ) + 1 ) ] : "";
        var name = prefix + tag;
        var changes = new List<SourceCleanupChange>
        {
            new( element.NameStart, element.Name.Length, element.Name, name, "Rename opening tag" )
        };
        if ( !element.Empty )
        {
            changes.Add( new( element.CloseStart + 2, element.Name.Length, element.Name, name, "Rename closing tag" ) );
        }

        return Apply( source, anchor, active, changes );
    }

    private static SourceStructureResult Apply( string source, int anchor, int active, IReadOnlyList<SourceCleanupChange> changes )
    {
        var result = source;
        foreach ( var change in changes.Reverse() )
        {
            result = result.Remove( change.Start, change.Length ).Insert( change.Start, change.After );
        }

        SourceBuffer.ValidateXhtml( result );
        var map = new SourceCleanupPreview( source, result, changes );
        return new( result, map.MapOffset( anchor ), map.MapOffset( active ) );
    }

    private static bool AllowsPhrasingParent( List<SourceElement> elements, SourceElement element )
    {
        var parent = elements.Where( e => e.Start < element.Start && e.End > element.End ).OrderBy( e => e.End - e.Start ).FirstOrDefault();
        return parent is not null && parent.Namespace == XmlNamespaces.Xhtml && HtmlGrammar.PhrasingParents.Contains( parent.Local );
    }

    private static void CheckRange( string source, int anchor, int active )
    {
        SourceBuffer.ValidateXhtml( source );
        if ( anchor < 0 || active < 0 || anchor > source.Length || active > source.Length )
        {
            throw new InvalidDataException( ErrorText.TheSourceSelectionIsOutOfDate );
        }

        foreach ( var offset in new[] { anchor, active } )
        {
            if ( offset > 0 && offset < source.Length && char.IsHighSurrogate( source[ offset - 1 ] ) && char.IsLowSurrogate( source[ offset ] ) )
            {
                throw new InvalidDataException( ErrorText.TheSelectionSplitsAUnicodeCharacter );
            }
        }
    }

    private static SourceElement At( List<SourceElement> elements, int anchor, int active ) => SourceXml.At( elements, anchor, active )
        ?? throw new InvalidDataException( ErrorText.PlaceTheCaretInsideAnXHTMLElementOrSelect );

    private static List<SourceElement> Elements( string source ) => SourceXml.Read( source ).ToList();
}
