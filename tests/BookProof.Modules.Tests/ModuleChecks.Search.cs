namespace Vipl.BookProof.Modules.Tests;

internal static partial class ModuleChecks
{
    private sealed record Listing( string Id, string Title, string Category ) : ISearchableCommand;

    private static void SearchChecks( Action<string, Action> test )
    {
        // #646 and #471: keep the palette's field matching, localized spelling and title-to-ID compact fallback.
        test( "Each palette term can match a different field and compact search crosses the title and ID",
            () =>
            {
                Listing latin = new( "insert-note", "Dodaj belešku", "Izmene" );
                Listing cyrillic = new( "read-note", "Čitaj белешку", "Читање" );
                Listing[] catalog = [ latin, cyrillic ];
                Check( CommandSearch.Find( "  Izmene   BELEŠKU  insert ", catalog ).SequenceEqual( [ latin ] ) );
                Check( CommandSearch.Find( "beleškuInsertNote", catalog ).SequenceEqual( [ latin ] ) );
                Check( CommandSearch.Find( "ЧИТАЊЕ čitajБЕЛЕШКУ", catalog ).SequenceEqual( [ cyrillic ] ) );
                Check( !CommandSearch.Find( "izme-ne", catalog ).Any() );
                Check( !CommandSearch.Find( "izmene read", catalog ).Any() );
            } );

        // #646: preserve ranking and stable ties before the palette applies its display limit.
        test( "Palette prefixes rank before category and title while ties preserve contribution order",
            () =>
            {
                Listing byId = new( "note-by-id", "Elsewhere", "A" );
                Listing first = new( "first-note", "Note", "Z" );
                Listing second = new( "second-note", "Note", "Z" );
                Listing alphabetic = new( "alpha-note", "Note A", "Z" );
                Listing earlier = new( "earlier-note", "Note Z", "B" );
                Listing[] items = [ byId, alphabetic, first, earlier, second ];
                Check( CommandSearch.Find( "nOTE", items ).SequenceEqual( [ earlier, first, second, alphabetic, byId ] ) );
                var many = Enumerable.Range( 0, 70 ).Select( index => new Listing( $"fixture-{index:D2}", "Other", "Z" ) ).ToArray();
                Check( CommandSearch.Find( "", many.Append( byId ) ).SequenceEqual( many.Take( 59 ).Prepend( byId ) ) );
            } );

        // #646: dynamic named styles and panels can have arbitrarily long titles, including punctuation.
        test( "A long dynamic command remains reachable through compact search",
            () =>
            {
                Listing item = new( "fixture-action", new string( 'x', 8192 ) + " Find me!", "Tools" );
                Check( CommandSearch.Find( "findmefixture", new[] { item } ).Single() == item );
            } );
    }
}
