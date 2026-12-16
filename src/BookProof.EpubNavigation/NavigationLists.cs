namespace Vipl.BookProof.EpubNavigation;

/// <summary>Finds a typed nav of an EPUB 3 navigation document and its top-level ordered list.</summary>
internal static class NavigationLists
{
    /// <summary>The XHTML elements in document order, the first nav of <paramref name="type"/> and its nonempty top-level list.</summary>
    internal static ( SourceElement[] Elements, SourceElement? Nav, SourceElement? List ) Find( string source, string type )
    {
        // The reader yields an element when it closes; entries are listed in document order.
        var elements = SourceXml.Read( source ).Where( element => element.Namespace == XmlNamespaces.Xhtml ).OrderBy( element => element.Start ).ToArray();
        var nav = elements.FirstOrDefault( element => element.Local == HtmlTags.Nav && NoteSemantics.HasType( element.Types, type ) );
        var list = nav is null ? null
            : elements.FirstOrDefault( element => element.Local == HtmlTags.OrderedList && element.Depth == nav.Depth + 1 && Inside( element, nav ) && !element.Empty );
        return ( elements, nav, list );
    }

    internal static bool Inside( SourceElement element, SourceElement container ) => element.Start > container.Start && element.End <= container.End;
}
