using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.References;

public static partial class BibliographyGeneration
{
    /// <summary>The file name of a bibliography placed in its own document; a taken name receives the first free numeric suffix.</summary>
    private const string OwnDocumentName = "bibliography";

    /// <summary>
    /// Inserts the bibliography after the last block of the document's body, as Insert places it at a caret there. The same refusals
    /// apply: a document that already holds the generated bibliography and one with a namespace prefix for XHTML.
    /// </summary>
    public static SourceStructureResult InsertAtEnd( string source, GeneratedBibliography bibliography, CancellationToken ct = default )
        => InsertAtEnd( source, bibliography, false, ct );

    private static SourceStructureResult InsertAtEnd( string source, GeneratedBibliography bibliography, bool legacy, CancellationToken ct )
    {
        var body = SourceXml.Read( source, ct ).FirstOrDefault( element => element is { Local: HtmlTags.Body, Empty: false } )
            ?? throw new InvalidDataException( ReferenceUiText.BibliographyBelongsBetweenBlocks );
        return Insert( source, body.CloseStart, body.CloseStart, bibliography, legacy, ct );
    }

    /// <summary>
    /// Places the bibliography in the staged revision outside a caret (#392): after the last block of the last spine document, or in
    /// a new document added after it whose title is the heading. A book that already holds the generated bibliography, a last spine
    /// document that cannot be edited and a book that cannot take a new document are refused. A new document is also appended
    /// to each existing EPUB table of contents, including its NCX for legacy readers. Returns the staged book and the path that holds the bibliography.
    /// </summary>
    internal static async Task<( Book Book, string Path )> PlaceAsync( Book book, GeneratedBibliography bibliography, BibliographyPlacement placement, CancellationToken ct )
    {
        if ( GeneratedIn( book, ct ) is { } existing )
        {
            throw new BookOperationRefusedException( ReferenceUiText.Format( ReferenceUiText.BibliographyAlreadyGenerated, existing ) );
        }
        var last = book.Documents.LastOrDefault( document => book.CanEditSource( document.Path ) )?.Path
            ?? throw new BookOperationRefusedException( ReferenceUiText.BibliographyNeedsEditableDocument );
        var legacy = UsesLegacyMarkup( book );

        switch ( placement )
        {
            case BibliographyPlacement.EndOfBook:
                var placed = InsertAtEnd( book.GetDocumentSource( last ), bibliography, legacy, ct );
                await book.ReplaceDocumentSourceAsync( last, placed.Text, ct ).ConfigureAwait( false );
                return ( book, last );
            case BibliographyPlacement.OwnDocument:
                var name = FreeDocumentName( book, BookFiles.Folder( last ) );
                var path = BookFiles.AddDocument( book, name, bibliography.Heading, last, Markup( bibliography, new( StringComparer.Ordinal ), legacy ) );
                if ( EpubNavigationFiles.NavigationPath( book ) is { } navigation )
                {
                    await TableOfContents.AppendDocumentAsync( book, navigation, path, bibliography.Heading, ct ).ConfigureAwait( false );
                    book = await BookSnapshot.Capture( book, ct ).RestoreAsync( ct ).ConfigureAwait( false );
                }
                if ( EpubNavigationFiles.NcxPath( book ) is { } ncx )
                {
                    book = await NcxContents.AppendDocumentAsync( book, ncx, path, bibliography.Heading, ct ).ConfigureAwait( false );
                }

                return ( book, path );
            case BibliographyPlacement.Caret:
            default:
                throw new ArgumentOutOfRangeException( nameof( placement ), placement, null );
        }
    }

    /// <summary>The first free bibliography file name in <paramref name="folder"/>, excluding names reserved by the manifest.</summary>
    private static string FreeDocumentName( Book book, string folder )
    {
        var reserved = book.Resources.Keys.Concat( BookAssets.ManifestPaths( book ) ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        var name = OwnDocumentName + EpubFormat.XhtmlExtension;
        for ( var suffix = 2; reserved.Contains( folder + name ); suffix ++ )
        {
            name = $"{OwnDocumentName}-{suffix}{EpubFormat.XhtmlExtension}";
        }
        return name;
    }
}
