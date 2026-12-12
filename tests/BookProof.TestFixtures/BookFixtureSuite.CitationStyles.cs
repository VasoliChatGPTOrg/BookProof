using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

public abstract partial class BookFixtureSuite
{
    // #659: the #392 fixtures from 38679ab6 are shared by the style dialog and Core rendering and persistence checks.
    protected const string ApaStyleId = "http://www.zotero.org/styles/apa";
    protected const string ChicagoNotesStyleId = "http://www.zotero.org/styles/chicago-notes-bibliography";
    protected const string IeeeStyleId = "http://www.zotero.org/styles/ieee";

    protected static readonly BibliographicKey ZicRecord = new( "zotero", "personal", "ZIC" );
    protected static readonly BibliographicKey NikolicRecord = new( "zotero", "personal", "NIKOLIC" );

    /// <summary>Two chapters whose citations the library lists out of reading order, with one citation whose anchor is gone.</summary>
    protected static async Task<( EditingSession Session, CitationLibrary Library )> StyledCitationSession( Book? original = null )
    {
        var book = await ChapterBook( ( "a.xhtml", "<p id='a1'>Prvo (Žić 2024)</p><p id='a2'>Drugo (Nikolić 2020)</p>" ),
            ( "b.xhtml", "<p id='b1'>Треће (Жић 2024)</p>" ) );
        var session = new EditingSession( new ReviewProject
        {
            Before = original,
            After = book
        } );
        var library = new CitationLibrary
        {
            Items =
            [
                new( ZicRecord, new()
                {
                    Type = "book",
                    Title = "О читању",
                    Date = "2024",
                    Language = "sr-Cyrl",
                    Creators = [ new( "author", "Жић", "Ана" ) ]
                } ),
                new( NikolicRecord, new()
                {
                    Type = "book",
                    Title = "Tipografija",
                    Date = "2020",
                    Creators = [ new( "author", "Nikolić", "Nada" ) ]
                } )
            ],
            Occurrences =
            [
                Cited( "b.xhtml", "b1", "(Жић 2024)", 6, new( ZicRecord ) ),
                Cited( "a.xhtml", "a2", "(Nikolić 2020)", 6, new( NikolicRecord ) ),
                Cited( "a.xhtml", "a1", "(Žić 2024)", 5, new( ZicRecord, "page", "12" ) )
            ]
        };
        session.ChangeCitations( session.Project.Citations, library );
        return ( session, session.Project.Citations );

        CitationOccurrence Cited( string path, string id, string text, int start, CitationItem item ) =>
            new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( path, id, text, start ), [ item ] );
    }

    /// <summary>The library with one more citation whose anchor element was removed from the book after it was linked.</summary>
    protected static CitationLibrary WithRemovedAnchor( CitationLibrary library ) => library with
    {
        Occurrences = library.Occurrences.Add( library.Occurrences[ 1 ] with
        {
            Id = Guid.NewGuid(),
            Anchor = new( "a.xhtml", "gone", "(Nikolić 2020)", 6 )
        } )
    };

    protected static CitationStyleChoice BundledStyle( string id, string? locale = null ) =>
        new( CitationStyleCatalog.Bundled.Single( option => option.Id == id ), locale );

    /// <summary>The project saved to a temporary file, optionally rewritten there, and loaded again; the file is removed afterwards.</summary>
    protected static async Task<ReviewProject> SavedAndReopened( ReviewProject project, Action<string>? rewrite = null )
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
        try
        {
            await project.SaveAsync( path );
            rewrite?.Invoke( path );
            return await ReviewProject.LoadAsync( path );
        }
        finally
        {
            File.Delete( path );
        }
    }
}
