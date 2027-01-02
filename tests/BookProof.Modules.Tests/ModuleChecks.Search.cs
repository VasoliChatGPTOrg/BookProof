using System.Globalization;
using Vipl.BookProof.Modules.Localization;
using Xunit;

namespace Vipl.BookProof.Modules.Tests;

public sealed partial class ModuleChecks
{
    private sealed record Listing( string Id, string Title, string Category ) : ISearchableCommand;
    // #646 and #471: keep the palette's field matching, localized spelling and title-to-ID compact fallback.
    [ Fact( DisplayName = "Each palette term can match a different field and compact search crosses the title and ID" ) ]
    public void MatchesAcrossFields()
    {
        Listing latin = new( "insert-note", "Dodaj belešku", "Izmene" );
        Listing cyrillic = new( "read-note", "Čitaj белешку", "Читање" );
        Listing[] catalog = [ latin, cyrillic ];
        Assert.True( CommandSearch.Find( "  Izmene   BELEŠKU  insert ", catalog ).SequenceEqual( [ latin ] ) );
        Assert.True( CommandSearch.Find( "beleškuInsertNote", catalog ).SequenceEqual( [ latin ] ) );
        Assert.True( CommandSearch.Find( "ЧИТАЊЕ čitajБЕЛЕШКУ", catalog ).SequenceEqual( [ cyrillic ] ) );
        Assert.Empty( CommandSearch.Find( "izme-ne", catalog ) );
        Assert.Empty( CommandSearch.Find( "izmene read", catalog ) );
    }

    // #747 ("a synonym for a command globally"). Localized words supplement the existing title, category and ID.
    [ Fact( DisplayName = "Localized command aliases combine with other fields without adding duplicate results" ) ]
    public void MatchesLocalizedAliases()
    {
        Listing find = new( "find", "Pronađi", "Uređivanje" );
        Listing next = new( "find-next", "Pronađi sledeće", "Uređivanje" );
        Listing[] commands = [ next, find ];
        const string query = "pretraga UREĐIVANJE pronađi TRAŽI find";
        Assert.Empty( CommandSearch.Find( query, commands ) );
        Assert.Equal( find, Assert.Single( CommandSearch.Find( query, commands, null, Aliases ) ) );
        Assert.Empty( CommandSearch.Find( "traži sledeće", commands, null, Aliases ) );
        return;

        static string? Aliases( Listing item ) => item.Id == "find" ? "Traži Pretraga" : null;
    }

    // #747 ("Rank the active context first"). The active command would be outside the first page in caption order.
    [ Fact( DisplayName = "Active commands rank before the result limit while exact IDs and empty catalog order remain reliable" ) ]
    public void PrefersActiveCommandsBeforeLimit()
    {
        Listing active = new( "book-note", "Insert note", "Z" );
        Listing exact = new( "note", "Annotate", "Z" );
        var others = Enumerable.Range( 0, 60 ).Select( index => new Listing( $"item-{index}", $"Note {index}", "A" ) );
        var commands = others.Append( active ).Append( exact ).ToArray();
        Assert.DoesNotContain( active, CommandSearch.Find( "note", commands ) );
        var results = CommandSearch.Find( "  NOTE  ", commands, item => item == active, null ).ToArray();
        Assert.Equal( 60, results.Length );
        Assert.Equal( exact, results[ 0 ] );
        Assert.Equal( active, results[ 1 ] );
        Assert.Equal( CommandSearch.Find( "", commands ), CommandSearch.Find( "  ", commands, item => item == active, null ) );
    }

    // #646, #471: a symbol-only term has no compact spelling. Treating it as an empty substring
    // previously returned every command, even when combined with a second search term.
    [ Fact( DisplayName = "The palette matches symbols literally in any field without turning them into wildcards" ) ]
    public void TreatsSymbolsLiterally()
    {
        Listing title = new( "increase", "A+", "Font" );
        Listing category = new( "read", "Open", "📚" );
        Listing identifier = new( "add#note", "Add", "Edit" );
        Listing[] commands = [ title, category, identifier ];
        Assert.True( CommandSearch.Find( "+", commands ).Single() == title );
        Assert.True( CommandSearch.Find( "📚", commands ).Single() == category );
        Assert.True( CommandSearch.Find( "#", commands ).Single() == identifier );
        Assert.True( !CommandSearch.Find( "!", commands ).Any() && !CommandSearch.Find( "📚 Font", commands ).Any() );
    }

    // #646: preserve ranking and stable ties before the palette applies its display limit.
    [ Fact( DisplayName = "Palette prefixes rank before category and title while ties preserve contribution order" ) ]
    public void RanksPrefixes()
    {
        Listing byId = new( "note-by-id", "Elsewhere", "A" );
        Listing first = new( "first-note", "Note", "Z" );
        Listing second = new( "second-note", "Note", "Z" );
        Listing alphabetic = new( "alpha-note", "Note A", "Z" );
        Listing earlier = new( "earlier-note", "Note Z", "B" );
        Listing[] items = [ byId, alphabetic, first, earlier, second ];
        Assert.True( CommandSearch.Find( "nOTE", items ).SequenceEqual( [ earlier, first, second, alphabetic, byId ] ) );
        var many = Enumerable.Range( 0, 70 ).Select( index => new Listing( $"fixture-{index:D2}", "Other", "Z" ) ).ToArray();
        Assert.True( CommandSearch.Find( "", many.Append( byId ) ).SequenceEqual( many.Take( 59 ).Prepend( byId ) ) );
    }

    // #646 and #471: the prefix ranking from 17f62897 must survive pasted whitespace at the display limit.
    [ Fact( DisplayName = "Whitespace between palette terms cannot push a matching title out of the first 60 results" ) ]
    public void IgnoresExtraSpaces()
    {
        Listing exact = new( "open", "Open book", "Z" );
        var commands = Enumerable.Range( 0, 60 ).Select( index => new Listing( $"fixture-{index:D2}", $"Reopen book {index}", "A" ) ).Append( exact ).ToArray();
        var expected = CommandSearch.Find( "Open book", commands ).ToArray();
        Assert.True( expected.Length == 60 && expected[ 0 ] == exact );
        foreach ( var query in new[] { "  Open book  ", "Open    book", "Open\u00a0book", "Open\tbook" }

        )
        {
            Assert.True( CommandSearch.Find( query, commands ).SequenceEqual( expected ) );
        }

        Assert.True( CommandSearch.Find( "Z\tOpen book", commands ).Single() == exact );
    }

    // #646: dynamic named styles and panels can have arbitrarily long titles, including punctuation.
    [ Fact( DisplayName = "A long dynamic command remains reachable through compact search" ) ]
    public void FindsLongCommands()
    {
        Listing item = new( "fixture-action", new string( 'x', 8192 ) + " Find me!", "Tools" );
        Assert.True( CommandSearch.Find( "findmefixture", new[] { item } ).Single() == item );
    }

    public static TheoryData<string, string> CaptionOrders => new()
    {
        {
            "sr-Latn-RS", "Citat Čisto Ćirilica Dodaj Džep Đak Luk Ljestvica Nula Njegov Slika Štampaj Zatvori Žig"
        },
        {
            "sr-Cyrl-RS", "Дугме Ђак Језик Лук Љествица Нула Његов Ћирилица Уреди Џеп Штампај"
        },
        {
            "sv", "Avsluta Visa Zooma Ångra Ändra Öppna"
        },
        {
            "de", "Ändern Anzeigen Beenden Öffnen Ordnen Überblick Verlauf"
        }
    };

    // #521: "sorting where applicable". The palette ordered captions by character code, which put Čisto and Štampaj after Z.
    // The order is that of the interface language, also when the system's formats are those of another one.
    [ Theory( DisplayName = "Commands without a better match stand in the alphabetical order of the interface language" ) ]
    [ MemberData( nameof( CaptionOrders ) ) ]
    public Task OrdersCaptionsByInterfaceLanguage( string language, string captions ) => Task.Run( () =>
    {
        // The cultures end with this task.
        ( CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture ) = ( CultureInfo.GetCultureInfo( language ), CultureInfo.GetCultureInfo( "en-US" ) );
        var expected = captions.Split( ' ' );
        var commands = expected.Reverse().Select( title => new Listing( title, title, "X" ) ).ToArray();
        Assert.Equal( expected, CommandSearch.Find( "", commands ).Select( command => command.Title ) );
        Assert.Equal( expected, expected.Reverse().Order( InterfaceOrder.Captions ) );
    },
        TestContext.Current.CancellationToken );
}
