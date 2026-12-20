namespace Vipl.BookProof.References.Tests;

// #606–#609, #659: the persisted coordinate model and its optional readers use identical books and archive fixtures.
public sealed partial class ReferenceSuite
{
    private const string KantChapter = "kant.xhtml";
    private const string GreekChapter = "greek.xhtml";
    private const string BibleChapter = "bible.xhtml";
    private const string KantBoth = "Die transzendentale Ästhetik";
    private const string KantFirstOnly = "Von den Paralogismen";
    private const string KantSecondOnly = "Widerlegung des Idealismus";
    private const string PlatoStart = "Μετὰ ταῦτα δή";
    private const string PlatoMiddle = ", εἶπον, ἀπείκασον τοιούτῳ πάθει ";
    private const string PlatoEnd = "τὴν ἡμετέραν φύσιν.";
    private const int PlatoEndOffset = 46;
    private const string AristotleStart = "Πᾶσα τέχνη";
    private const string BibleVerse = "И Ријеч постаде тијело";

    private static readonly ReferenceScheme KantA = new( "kant-kdrv-a", 1, "Kant A", "kant-kdrv", [ new( "page", ReferenceLevelKind.Number, "A" ) ], "kant-kdrv-1781" );
    private static readonly ReferenceScheme KantB = KantA with
    {
        Id = "kant-kdrv-b",
        Name = "Kant B",
        Levels = [ new( "page", ReferenceLevelKind.Number, "B" ) ],
        Source = "kant-kdrv-1787"
    };
    private static readonly ReferenceScheme MeinerPages = new( "meiner-pages", 1, "Meiner page", "kant-kdrv", [ new( "page", ReferenceLevelKind.Text ) ], "kant-kdrv-meiner" );
    private static readonly ReferenceScheme Stephanus = new( "stephanus",
        1,
        "Stephanus",
        "plato-republic",
        [ new( "page", ReferenceLevelKind.Number ), new( "section", ReferenceLevelKind.Enumeration )
        {
            Values = [ "a", "b", "c", "d", "e" ]
        } ] );
    private static readonly ReferenceScheme Bekker = new( "bekker",
        1,
        "Bekker",
        "aristotle-ethics",
        [ new( "page", ReferenceLevelKind.Number ), new( "column", ReferenceLevelKind.Enumeration )
        {
            Values = [ "a", "b" ]
        }, new( "line", ReferenceLevelKind.Number ) ] );
    private static readonly ReferenceScheme Bible = new( "bible-sr",
        1,
        "Библија",
        "bible",
        [ new( "book", ReferenceLevelKind.Enumeration )
        {
            Values = [ "Мт", "Јн", "1 Јн" ]
        },
            new( "chapter", ReferenceLevelKind.Number, " " ),
            new( "verse", ReferenceLevelKind.Number, ":" ) ] );

    private static ReferenceLabel Label( params string[] values ) => new( [ .. values ] );

    private static Task<Book> ReferenceBook() => ChapterBook(
        ( KantChapter, $"<h1>Kritik</h1>\n<p id='k1'>{KantBoth} ist die Wissenschaft.</p>\n<p id='k2'>{KantFirstOnly} der ersten Auflage.</p>\n" +
            $"<p id='k3'>{KantSecondOnly}, nur in der zweiten.</p>" ),
        ( GreekChapter, $"<p id='s514'>{PlatoStart}{PlatoMiddle}{PlatoEnd}</p>\n<p id='b1094'>{AristotleStart} καὶ πᾶσα μέθοδος.</p>" ),
        ( BibleChapter, $"<p id='jn1'><span id='v14'>{BibleVerse}</span> 📖</p>" ) );

    private static ReferenceCoordinate Coordinate( ReferenceScheme scheme, ReferenceLabel label, string path, string id, string text, int start = 0 ) =>
        new( Guid.NewGuid(), scheme.Id, label, new( path, id, text, start ) );

    /// <summary>Works, sources and coexisting schemes, with A19/B33 on one passage, an A-only and a B-only passage and an unplaced label.</summary>
    private static ReferenceSystemLibrary ReferenceSystems() => new()
    {
        Works = [ new( "kant-kdrv", "Kritik der reinen Vernunft" ), new( "plato-republic", "Πολιτεία" )
        {
            Identifiers = [ "urn:cts:greekLit:tlg0059.tlg030" ]
        }, new( "aristotle-ethics", "Ἠθικὰ Νικομάχεια" ), new( "bible", "Свето писмо" ) ],
        Sources = [ new( "kant-kdrv-1781", "kant-kdrv", "Erste Auflage" )
        {
            Date = "1781"
        },
            new( "kant-kdrv-1787", "kant-kdrv", "Zweite Auflage" )
        {
            Date = "1787"
        },
            new( "kant-kdrv-meiner", "kant-kdrv", "Philosophische Bibliothek 505" )
        {
            Edition = "1998",
            Record = new( "zotero", "user:1", "MEINER98" )
        } ],
        Schemes = [ KantA, KantB, MeinerPages, Stephanus, Bekker, Bible ],
        Coordinates =
        [
            Coordinate( KantA, Label( "19" ), KantChapter, "k1", KantBoth ),
            Coordinate( KantB, Label( "33" ), KantChapter, "k1", KantBoth ),
            Coordinate( MeinerPages, Label( "93" ), KantChapter, "k1", KantBoth ),
            Coordinate( KantA, Label( "341" ), KantChapter, "k2", KantFirstOnly ),
            Coordinate( KantB, Label( "274" ), KantChapter, "k3", KantSecondOnly ),
            new( Guid.NewGuid(), KantB.Id, Label( "275" ) ),
            Coordinate( Stephanus, Label( "514", "a" ), GreekChapter, "s514", PlatoStart ) with
            {
                End = new( GreekChapter, "s514", PlatoEnd, PlatoEndOffset )
            },
            Coordinate( Bekker, Label( "1094", "a", "1" ), GreekChapter, "b1094", AristotleStart ),
            Coordinate( Bible, Label( "Јн", "1", "14" ), BibleChapter, "v14", BibleVerse )
        ]
    };

    // Shared by the #606 and #607 reference system tests (moved here from their local functions without changing what they check).
    private static async Task<( EditingSession Session, SourceBuffer Bible, string Draft )> DraftedReferenceSession( ImmutableArray<byte> pdf )
    {
        var session = new EditingSession( new()
        {
            After = await ReferenceBook(),
            PdfContent = pdf
        } );
        var bible = session.Open( BookSide.Revision, BibleChapter );
        var draft = bible.Draft.Replace( "📖", "📖 ✎", StringComparison.Ordinal );
        session.UpdateDraft( bible, draft );
        return ( session, bible, draft );
    }

    private static void Refused( Action edit, string message )
    {
        try
        {
            edit();
            Check( false, "The reference system edit was accepted" );
        }
        catch ( BookOperationRefusedException error )
        {
            Check( error.Message == message, $"Expected '{message}', got '{error.Message}'" );
        }
    }

    /// <summary>Saves the project as <paramref name="name"/> in the directory and reopens it, which must give back the library.</summary>
    private static async Task<( string Path, ReviewProject Saved )> SavedAndReopened( ReviewProject project, string directory, string name, ReferenceSystemLibrary library )
    {
        var path = Path.Combine( directory, name + ReviewProject.FileExtension );
        await project.SaveAsync( path );
        var saved = await ReferenceProject.LoadAsync( path );
        Check( saved.References == library, "The reopened reference systems differ from the saved ones" );
        return ( path, saved );
    }

    /// <summary>Writes each damaged entry over the saved one and checks that loading fails with the expected localized message.</summary>
    private static async Task RefusedReferenceEntries( string path, string saved, IEnumerable<( string Json, string Expected )> damaged )
    {
        foreach ( var ( json, expected ) in damaged )
        {
            Check( json != saved, "The damaged fixture equals the saved entry" );
            await WriteReferenceEntry( path, json );
            try
            {
                await ReferenceProject.LoadAsync( path );
                Check( false, "A damaged reference system entry was loaded" );
            }
            catch ( InvalidDataException error )
            {
                Check( error.Message.StartsWith( expected.Split( '{', '$' )[ 0 ], StringComparison.Ordinal ), $"Expected '{expected}', got '{error.Message}'" );
            }
        }
    }

    private static async Task<string> ReadReferenceEntry( string path )
    {
        await using var archive = await ZipFile.OpenReadAsync( path );
        using var reader = new StreamReader( await archive.GetEntry( "references.json" )!.OpenAsync() );
        return await reader.ReadToEndAsync();
    }

    private static async Task WriteReferenceEntry( string path, string json )
    {
        await using var archive = await ZipFile.OpenAsync( path, ZipArchiveMode.Update );
        archive.GetEntry( "references.json" )!.Delete();
        await using var stream = await archive.CreateEntry( "references.json" ).OpenAsync();
        await stream.WriteAsync( Encoding.UTF8.GetBytes( json ) );
    }
}
