namespace Vipl.BookProof.Core;

public sealed record SourceStructureResult( string Text, int Anchor, int Active );

/// <summary>Conservative structural commands for exact, well-formed XHTML source ranges.</summary>
public static class SourceStructure
{
    internal static SourceStructureResult RemoveElement( Book book, string path, int anchor, int active, string tag, string selectTarget, CancellationToken ct )
    {
        var source = book.GetDocumentSource( path );
        var elements = ReadRange( source, anchor, active, ct );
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

        var parent = SourceXml.At( Elements( source ), anchor, active );
        var prefix = parent?.Name is { } name ? name[ .. ( name.IndexOf( ':' ) + 1 ) ] : "";
        var opening = "<" + prefix + tag + ">";
        var result = source[ .. start ] + opening + source[ start .. end ] + "</" + prefix + tag + ">" + source[ end .. ];
        SourceBuffer.ValidateXhtml( result );
        var elements = Elements( result );
        var wrapper = elements.SingleOrDefault( e => e.Start == start && e.Local == tag && e.Namespace == XmlNamespaces.Xhtml );
        if ( wrapper is null || !wrapper.InBody || !AllowsPhrasingParent( elements, wrapper ) || HasUnsupportedDescendant( elements, wrapper ) )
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

        if ( !AllowsPhrasingParent( elements, element ) || HasUnsupportedDescendant( elements, element ) )
        {
            throw new InvalidDataException( ErrorText.UnwrapOnlySupportedPhrasingContentInACompatibleParent );
        }

        if ( element.AttributeCount != 0 )
        {
            throw new InvalidDataException( ErrorText.UnwrapWouldRemoveAttributesSuchAsIDsLanguageClasses );
        }

        var changes = new[]
        {
            new SourceCleanupChange( element.Start, element.OpenEnd - element.Start, source[ element.Start .. element.OpenEnd ], "", ErrorText.RemoveOpeningTag ),
            new SourceCleanupChange( element.CloseStart, element.End - element.CloseStart, source[ element.CloseStart .. element.End ], "", ErrorText.RemoveClosingTag )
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

        if ( HasUnsupportedDescendant( elements, element ) )
        {
            throw new InvalidDataException( ErrorText.ThisElementContainsBlockOrUnsupportedContentRenameIt );
        }

        var prefix = element.Name.Contains( ':' ) ? element.Name[ .. ( element.Name.IndexOf( ':' ) + 1 ) ] : "";
        var name = prefix + tag;
        var changes = new List<SourceCleanupChange>
        {
            new( element.NameStart, element.Name.Length, element.Name, name, ErrorText.RenameOpeningTag )
        };
        if ( !element.Empty )
        {
            changes.Add( new( element.CloseStart + 2, element.Name.Length, element.Name, name, ErrorText.RenameClosingTag ) );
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

    internal static void CheckRange( string source, int anchor, int active, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        SourceBuffer.ValidateXhtml( source );
        if ( anchor < 0 || active < 0 || anchor > source.Length || active > source.Length )
        {
            throw new InvalidDataException( ErrorText.TheSourceSelectionIsOutOfDate );
        }

        foreach ( var offset in new[] { anchor, active } )
        {
            if ( SourceText.SplitsSurrogate( source, offset ) )
            {
                throw new InvalidDataException( ErrorText.TheSelectionSplitsAUnicodeCharacter );
            }
        }
    }

    internal static SourceElement PhrasingParent( SourceElement[] elements, int anchor, int active, string refusal )
    {
        var parent = SourceXml.At( elements, anchor, active );
        if ( anchor != active || parent is null || parent.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.PhrasingParents.Contains( parent.Local ) ||
            !( parent.InBody || parent.Local == HtmlTags.Body ) || anchor < parent.OpenEnd || anchor > parent.CloseStart )
        {
            throw new InvalidDataException( refusal );
        }
        return parent;
    }

    internal static SourceElement[] ReadRange( string source, int anchor, int active, CancellationToken ct )
    {
        CheckRange( source, anchor, active, ct );
        return SourceXml.Read( source, ct ).ToArray();
    }

    internal static SourceElement? FindBodyElement( string source, int anchor, int active, Func<SourceElement, bool> matches, CancellationToken ct ) =>
        SourceXml.At( ReadRange( source, anchor, active, ct ).Where( element => element is { InBody: true, Namespace: XmlNamespaces.Xhtml } && matches( element ) ), anchor, active );

    private static SourceElement At( List<SourceElement> elements, int anchor, int active ) => SourceXml.At( elements, anchor, active )
        ?? throw new InvalidDataException( ErrorText.PlaceTheCaretInsideAnXHTMLElementOrSelect );

    private static List<SourceElement> Elements( string source ) => SourceXml.Read( source ).ToList();
}
