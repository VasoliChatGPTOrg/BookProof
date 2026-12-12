using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

public abstract partial class BookFixtureSuite
{
    // #659: the original #390 records and source session exercise both Core transactions and References commands.
    protected const string CitationQuote = "(Жић, 2024)";

    protected static CitationLibrary CitedWorks()
    {
        var first = new BibliographicKey( "zotero", "personal", "A" );
        var second = first with
        {
            Library = "shared"
        };
        var metadata = new BibliographicMetadata
        {
            Title = "О читању",
            Creators = [ new( "author", "Жић", "Ана" ) ],
            Date = "2024",
            Language = "sr-Cyrl",
            Container = "Časopis",
            Edition = "2",
            Doi = "10.1234/test",
            Isbn = "9780306406157",
            Type = "book"
        };
        var occurrence = new CitationOccurrence( Guid.NewGuid(),
            CitationOwnership.LinkedExisting,
            new( CitationChapter, "ref", CitationQuote, CitationLead.Length ),
            [ new( first, "page", "12–14", "видети ", ", таб. 2", true ), new( second ) ] );
        return new()
        {
            Style = "chicago-author-date",
            Items = [ new( first, metadata, "7" ), new( second, metadata with
            {
                Title = "Други рад"
            }, "3" ) ],
            Occurrences = [ occurrence ]
        };
    }

    /// <summary>The cited works without occurrences, as a project holds them right after an import.</summary>
    protected static CitationLibrary CitationRecords() => CitedWorks() with
    {
        Occurrences = []
    };

    /// <summary>A citation session whose library holds the records and whose chapter source is open for selection.</summary>
    protected static ( EditingSession Session, SourceBuffer Buffer, string Source ) CitationLinkSession( string path, Book book )
    {
        var session = new EditingSession( new()
        {
            After = book
        } );
        session.ChangeCitations( session.Project.Citations, CitationRecords() );
        var buffer = session.Open( BookSide.Revision, path );
        return ( session, buffer, buffer.Draft );
    }
}
