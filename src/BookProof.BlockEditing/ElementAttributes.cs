using System.Security;
using System.Xml;
using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

/// <summary>An attribute of an element as written in its opening tag.</summary>
public sealed record ElementAttribute( string Name, string Value );

/// <summary>The element at a source selection: its document, opening tag position, name and attributes.</summary>
public sealed record AttributeTarget( string Path, int Start, string Element, ImmutableArray<ElementAttribute> Attributes );

/// <summary>
/// Edits the class, ID and other attributes of one body element. Values change in place inside their quotes, removed
/// attributes leave the rest of the tag as written, and added ones are appended. A renamed ID is updated in every
/// link and ARIA or table-header reference to it across the book in the same step; an ID that is still referenced
/// cannot be removed, and IDs stay unique in their document. The integrity and profile findings of the book are
/// compared before and after, so no new broken reference or unapproved attribute or class is written.
/// </summary>
public static class ElementAttributes
{
    private const string NamespaceDeclaration = "xmlns";
    /// <summary>Attributes whose value lists IDs in the same document.</summary>
    public static readonly string[] IdListAttributes = [ "aria-labelledby", "aria-describedby", "aria-controls", "aria-owns", "aria-flowto", "headers", "for" ];

    /// <summary>One lexical replacement in a document source.</summary>
    private sealed record SourceEdit( int Start, int Length, string Text );

    public static AttributeTarget Describe( string path, string source, int anchor, int active, CancellationToken ct = default )
    {
        var element = SourceXml.At( SourceXml.Read( source, ct ), anchor, active ) ?? throw new InvalidDataException( BlockEditingErrors.PlaceTheCaretInsideAnXMLElementOrTag );
        return element.InBody
            ? new( path, element.Start, element.Name, Written( element ) )
            : throw new InvalidDataException( BlockEditingErrors.SelectABodyElementToEditItsAttributes );
    }

    /// <summary>Writes <paramref name="desired"/> as the element's attributes and updates references to a renamed ID.</summary>
    internal static async Task<Book> ApplyAsync( Book book, AttributeTarget target, ImmutableArray<ElementAttribute> desired, ValidationProfile profile, CancellationToken ct )
    {
        var source = book.GetDocumentSource( target.Path );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var element = elements.FirstOrDefault( candidate => candidate.Start == target.Start && candidate.Name == target.Element );
        if ( element is null || !Written( element ).SequenceEqual( target.Attributes ) )
        {
            throw new BookOperationRefusedException( BlockEditingErrors.TheElementChangedBeforeItsAttributesWereApplied );
        }

        Validate( desired, element, elements );
        var sources = new Dictionary<string, List<SourceEdit>>( StringComparer.Ordinal )
        {
            [ target.Path ] = [ .. TagEdits( element, desired ) ]
        };
        var oldId = element.Id;
        var newId = desired.FirstOrDefault( attribute => attribute.Name == MarkupAttributes.Id )?.Value;
        if ( oldId is not null && oldId != newId )
        {
            var references = References( book, target.Path, oldId, newId ?? "", ct ).ToArray();
            if ( newId is null && references.Length > 0 )
            {
                throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.TheIDIsStillReferenced, oldId, references.Length ) );
            }

            foreach ( var ( path, edit ) in references )
            {
                ( sources.TryGetValue( path, out var edits ) ? edits : sources[ path ] = [] ).Add( edit );
            }
        }

        var existing = EditConformance.Findings( book, profile, ct );
        var edited = await book.ApplyTextSourcesAsync( sources.Select( pair => new TextResourceEdit( pair.Key, Rewrite( book.GetResourceSource( pair.Key ), pair.Value ) ) ), ct ).ConfigureAwait( false );
        EditConformance.ThrowIfIntroduced( existing, edited, profile, ct );
        return edited;
    }

    private static ImmutableArray<ElementAttribute> Written( SourceElement element ) => [ .. element.Attributes
        .Where( attribute => attribute.Name != NamespaceDeclaration && !attribute.Name.StartsWith( NamespaceDeclaration + ":", StringComparison.Ordinal ) )
        .Select( attribute => new ElementAttribute( attribute.Name, attribute.Value ) ) ];

    /// <summary>Refuses duplicate or invalid names, characters XML cannot hold, an invalid ID and an ID already used in the document.</summary>
    private static void Validate( ImmutableArray<ElementAttribute> desired, SourceElement element, SourceElement[] elements )
    {
        if ( desired.GroupBy( attribute => attribute.Name, StringComparer.Ordinal ).FirstOrDefault( group => group.Count() > 1 ) is { } duplicate )
        {
            throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.TheAttributeIsListedTwice, duplicate.Key ) );
        }

        foreach ( var attribute in desired )
        {
            try
            {
                XmlConvert.VerifyName( attribute.Name );
                XmlConvert.VerifyXmlChars( attribute.Value );
            }
            catch ( XmlException )
            {
                throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.TheAttributeIsNotValidXml, attribute.Name ) );
            }

            if ( attribute.Name == NamespaceDeclaration || attribute.Name.StartsWith( NamespaceDeclaration + ":", StringComparison.Ordinal ) )
            {
                throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.TheAttributeIsNotValidXml, attribute.Name ) );
            }
        }

        if ( desired.FirstOrDefault( attribute => attribute.Name == MarkupAttributes.Id ) is not { } id || id.Value == element.Id )
            return;
        try
        {
            XmlConvert.VerifyNCName( id.Value );
        }
        catch ( XmlException )
        {
            throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.TheIDIsNotValid, id.Value ) );
        }

        if ( elements.Any( other => other.Start != element.Start && other.Id == id.Value ) )
        {
            throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.TheIDIsAlreadyUsedInThisDocument, id.Value ) );
        }
    }

    /// <summary>Changed values in place, removed attributes and appended new ones, leaving the rest of the tag as written.</summary>
    private static IEnumerable<SourceEdit> TagEdits( SourceElement element, ImmutableArray<ElementAttribute> desired )
    {
        var wanted = desired.ToDictionary( attribute => attribute.Name, attribute => attribute.Value, StringComparer.Ordinal );
        foreach ( var attribute in element.Attributes.Where( attribute => Written( element ).Any( written => written.Name == attribute.Name ) ) )
        {
            if ( !wanted.TryGetValue( attribute.Name, out var value ) )
            {
                yield return new( attribute.Start - 1, attribute.End - attribute.Start + 1, "" );
            }
            else if ( value != attribute.Value )
            {
                yield return new( attribute.ValueStart, attribute.ValueLength, SecurityElement.Escape( value ) );
            }
        }

        var added = string.Concat( desired
            .Where( attribute => element.Attributes.All( written => written.Name != attribute.Name ) )
            .Select( attribute => $" {attribute.Name}=\"{SecurityElement.Escape( attribute.Value )}\"" ) );
        if ( added.Length > 0 )
        {
            yield return new( element.OpenEnd - ( element.Empty ? 2 : 1 ), 0, added );
        }
    }

    internal static void RequireUnreferencedId( Book book, string path, string id, int removedStart, int removedEnd, CancellationToken ct )
    {
        var count = References( book, path, id, "", ct ).Count( reference => reference.Path != path || reference.Edit.Start < removedStart || reference.Edit.Start >= removedEnd );
        if ( count > 0 )
        {
            throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.TheIDIsStillReferenced, id, count ) );
        }
    }

    /// <summary>Every link to <paramref name="id"/> in <paramref name="path"/>, and every ID reference to it in that document, rewritten to <paramref name="replacement"/>.</summary>
    private static IEnumerable<( string Path, SourceEdit Edit )> References( Book book, string path, string id, string replacement, CancellationToken ct )
    {
        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        foreach ( var document in book.AllDocuments )
        {
            var source = document.Serialize();
            foreach ( var element in SourceXml.Read( source, ct ) )
            {
                foreach ( var attribute in element.Attributes )
                {
                    if ( attribute is { Local: MarkupAttributes.Href, Namespace.Length: 0 } && Targets( paths, document.Path, attribute.Value, path, id ) )
                    {
                        yield return ( document.Path, new( attribute.ValueStart, attribute.ValueLength, SecurityElement.Escape( attribute.Value[ .. ( attribute.Value.IndexOf( '#' ) + 1 ) ] + replacement ) ) );
                    }
                    else if ( document.Path == path && IdListAttributes.Contains( attribute.Name ) && attribute.Value.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Contains( id ) )
                    {
                        var tokens = attribute.Value.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Select( token => token == id ? replacement : token ).Where( token => token.Length > 0 );
                        yield return ( document.Path, new( attribute.ValueStart, attribute.ValueLength, SecurityElement.Escape( string.Join( ' ', tokens ) ) ) );
                    }
                }
            }
        }
    }

    private static bool Targets( IReadOnlySet<string> paths, string from, string href, string path, string id )
    {
        try
        {
            return SourceNavigation.Resolve( paths, from, href ) is { Fragment: { } fragment } target && target.Path == path && fragment == id;
        }
        catch ( InvalidDataException )
        {
            return false;
        }
    }

    private static string Rewrite( string source, IEnumerable<SourceEdit> edits ) => edits
        .OrderByDescending( edit => edit.Start )
        .Aggregate( source, ( text, edit ) => text[ .. edit.Start ] + edit.Text + text[ ( edit.Start + edit.Length ) .. ] );
}
