using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

// The classes of a book with their definitions, uses and effect (#466). The checks moved here from the Core suite with
// the inventory itself when the Formatting module took over the style library domain (#677); their assertions are unchanged.
// Since #599 the inventory reads a session with its drafts instead of a book with a source provider, so the checks edit
// real drafts where they passed replaced sources.
public sealed partial class FormattingSuite
{
    private static StyleInventory Inventory( EditingSession session, StyleInventory? previous = null ) =>
        StyleInventory.Read( new( session, session.Project.After! ), previous, TestContext.Current.CancellationToken );

    /// <summary>The classes the inventory lists while a source has this draft, which it takes back afterwards.</summary>
    private static ImmutableArray<StyleClassEntry> Drafted( EditingSession session, string path, Func<string, string> change )
    {
        var buffer = session.Open( Revision, path );
        var before = buffer.Draft;
        session.UpdateDraft( buffer, change( before ) );
        Assert.Null( buffer.Error );
        var classes = Inventory( session ).Classes;
        session.UpdateDraft( buffer, before );
        return classes;
    }

    // Issue #466 ("catalog named/generated styles, usage count, inherited/computed properties, selector/source context,
    // find instances"; "Test cascading, ... invalid CSS, multiple resources"): every class of the book is listed once
    // with where it comes from, each rule that names it at its place in its stylesheet or document, and its uses.
    [ Fact( DisplayName = "The style inventory lists named, author and undefined classes with their rules, places, conditions and uses across stylesheets" ) ]
    public async Task StyleList()
    {
        const string first = "styles/book.css", second = "styles/extra.css";
        var files = new Dictionary<string, string>
        {
            [ first ] = "body { color: navy; }\np.note,\n.aside { text-align: justify; }\n.note { margin: 0 !important; }\n@media print {\n  .note { color: black; }\n}\na[href$='.note'] { color: red; }\n.broken { color: }\n",
            [ second ] = ".aside > .note { font-style: italic; }\n",
            [ "a.xhtml" ] = Page( "<style>\n.local { font-weight: bold; }\n</style>", "<p class='note'>Alpha</p><div class='aside'><p class='note local'>Beta</p></div>" ),
            [ "b.xhtml" ] = Page( "", "<p class='note ghost'>Gamma</p><p>Delta</p>" ),
            [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='s1' href='{first}' media-type='text/css'/><item id='s2' href='{second}' media-type='text/css'/>" + "<item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='b.xhtml' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='a'/><itemref idref='b'/></spine></package>"
        };
        var book = await EpubBook( "inventory.epub", "package.opf", files );
        var before = book.Resources.ToDictionary( resource => resource.Key, resource => resource.Value );
        var session = new EditingSession();
        session.SetBook( Revision, book );
        var read = Inventory( session );
        var inventory = read.Classes;
        Assert.True( inventory.Select( entry => entry.ClassName ).SequenceEqual( [ "aside", "broken", "local", "note", "ghost" ] ),
            "The classes are not listed once, defined before undefined: " + string.Join( ",", inventory.Select( entry => entry.ClassName ) ) );
        var note = ClassEntry( "note" );
        Assert.True( note is { Origin: StyleClassOrigin.Author, Uses: 3 }
            && note.Documents.SequenceEqual( [ "a.xhtml", "b.xhtml" ] )
            && note.Rules.Select( rule => ( rule.Resource, rule.Line, rule.Condition ) ).SequenceEqual( [ ( first, 2, null ), ( first, 4, null ), ( first, 6, "@media print" ), ( second, 1, null ) ] ),
            "The rules of .note are not listed at their places: " + string.Join( " | ", note.Rules.Select( rule => $"{rule.Resource}:{rule.Line} {rule.Condition} {rule.Selector}" ) ) );
        Assert.True( note.Rules[ 1 ].Declarations.All( declaration => declaration.Important )
            && note.Rules[ 1 ].Declarations.Any( declaration => declaration.Property == "margin-top" )
            && files[ first ][ note.Rules[ 1 ].Offset .. ].StartsWith( ".note { margin", StringComparison.Ordinal ),
            "A rule does not state its declarations, as the cascade reads them, and the offset of its selector" );
        // Issue #599 ("exact nested conditional rule locations", superseding the #466 slice that listed a nested rule at
        // its group's condition): a rule inside conditional groups stands at its own selector and states every
        // condition around it, and a rule after the group is still found at its own place.
        Assert.True( files[ first ][ note.Rules[ 2 ].Offset .. ].StartsWith( ".note { color: black", StringComparison.Ordinal ), "A rule inside a media group is not at its own selector" );
        const string nested = "@media screen {\n  .deep { color: red; }\n  @supports (display: grid) {\n    .deep { color: blue; }\n  }\n}\n.deep { color: green; }\n";
        var withNested = Drafted( session, second, _ => nested );
        var deep = withNested.Single( entry => entry.ClassName == "deep" );
        Assert.True( deep.Rules.Select( rule => ( rule.Line, rule.Condition, nested[ rule.Offset .. ].Split( '}' )[ 0 ].Trim() ) ).SequenceEqual( [ ( 2, "@media screen", ".deep { color: red;" ), ( 4, "@media screen @supports (display: grid)", ".deep { color: blue;" ), ( 7, null, ".deep { color: green;" ) ] ),
            "Nested conditional rules are not at their own places: " + string.Join( " | ", deep.Rules.Select( rule => $"{rule.Line} {rule.Condition}" ) ) );
        // Issue #599 ("Inventory valid stylesheet drafts"): a stylesheet's draft source replaces its committed text, so
        // the classes, rules and places are the draft's, and the committed bytes stay as they were.
        Assert.True( withNested.All( entry => entry.ClassName != "aside" || entry.Rules.Length == 1 )
            && ClassEntry( "aside" ).Rules.Length == 2
            && inventory.All( entry => entry.ClassName != "deep" ),
            "A stylesheet draft did not replace the committed rules of that stylesheet only" );
        // An attribute test that ends in ".note" names no class; a rule that does not parse states nothing but still names its class.
        Assert.True( note.Rules.All( rule => !rule.Selector.Contains( "href", StringComparison.Ordinal ) )
            && StyleInventory.ClassNames( "a[href$='.x'].b:not(.c) > p.d\\.e" ).SequenceEqual( [ "b", "c", "d.e" ] ),
            "Class names were read from an attribute test, or a selector's classes were not all found" );
        Assert.True( ClassEntry( "aside" ) is { Origin: StyleClassOrigin.Author, Uses: 1, Rules.Length: 2 }
            && ClassEntry( "ghost" ) is { Origin: StyleClassOrigin.Undefined, Uses: 1, Rules.Length: 0 }
            && ClassEntry( "broken" ) is { Uses: 0 },
            "A class is not classified by its definition and use" );
        // A style element of a document is a source too, at its line of that document.
        var local = ClassEntry( "local" );
        Assert.True( local.Rules is [ { Resource: "a.xhtml", Line: 2 } ]
            && files[ "a.xhtml" ][ local.Rules[ 0 ].Offset .. ].StartsWith( ".local", StringComparison.Ordinal ),
            "The embedded rule is not found in its document" );
        // The effect of a class is the cascade of its first use: the winner, what it overrides, and what is inherited.
        var effect = read.Effect( local )!;
        Assert.True( effect.Use is { Path: "a.xhtml", Tag: "p", Excerpt: "Beta" }
            && Property( "margin-top" ).Declarations.Single( declaration => declaration.Applied ).Important
            && Property( "font-style" ).Declarations is [ { Selector: ".aside>.note", Origin: second, Applied: true } ]
            && Property( "color" ) is { InheritedFrom: "body" }
            && Property( "font-weight" ).Declarations[ 0 ].Origin == "a.xhtml",
            "The effect of .local is not the cascade of its first element: " + effect.Use + " " + string.Join( " | ",
                effect.Properties.Select( property => property.Property + "=" + property.Specified + "@" + property.InheritedFrom + "#" + string.Join( ";", property.Declarations.Select( declaration => declaration.Selector + "<" + declaration.Origin + ( declaration.Applied ? "!" : "" ) ) ) ) ) );
        Assert.True( read.Effect( ClassEntry( "broken" ) ) is null && read.Effect( note ) is { Use.Excerpt: "Alpha" },
            "A class without a use has an effect, or the effect is not that of the first use" );
        // #599. A class of a container is used where the container begins: at its first paragraph.
        Assert.True( read.Effect( ClassEntry( "aside" ) ) is { Use: { Tag: "div", BlockIndex: 1 } }, "A container does not lead to its first paragraph" );
        // A valid draft is read in place of the committed document; the book itself is never changed.
        var drafted = Drafted( session, "b.xhtml", source => source.Replace( "<p>Delta</p>", "<p class='ghost aside'>Delta</p>", StringComparison.Ordinal ) );
        Assert.True( drafted.Single( entry => entry.ClassName == "ghost" ).Uses == 2
            && drafted.Single( entry => entry.ClassName == "aside" ).Documents.SequenceEqual( [ "a.xhtml", "b.xhtml" ] )
            && book.Resources.Count == before.Count
            && before.All( resource => book.Resources[ resource.Key ].SequenceEqual( resource.Value ) ),
            "The inventory did not follow the draft, or it changed the book" );
        return;
        static string Page( string head, string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>t</title><link rel='stylesheet' href='{first}'/><link rel='stylesheet' href='{second}'/>{head}</head><body>\n{body}\n</body></html>";
        StyleClassEntry ClassEntry( string name ) => inventory.Single( entry => entry.ClassName == name );
        CssPropertyInspection Property( string name ) => effect.Properties.Single( property => property.Property == name );
    }

    // Issue #466 ("catalog named/generated styles"; "explicit style operations via existing transactions; no print
    // override leakage"): a saved named style is listed as named with its catalog style and the rule the catalog
    // wrote, a direct-formatting class as generated, and neither a print profile nor display styles add entries.
    [ Fact( DisplayName = "The style inventory names catalog styles and generated classes and reads nothing but the book" ) ]
    public async Task StyleNames()
    {
        var session = await CssSession();
        var style = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead" );
        await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        var book = session.Project.After!;
        var inventory = Inventory( session ).Classes;
        var named = inventory.Single( entry => entry.ClassName == style.ClassName );
        Assert.True( named is { Origin: StyleClassOrigin.Named, Uses: 0 }
            && named.Style?.Id == style.Id
            && named.Rules is [ var rule ]
            && book.StylesheetPaths.Contains( rule.Resource )
            && rule.Resource != CssSheet
            && rule.Selector.EndsWith( NamedStyle.CssIdentifier( style.ClassName ), StringComparison.Ordinal ),
            "A saved named style is not listed with its catalog style and its rule" );
        Assert.True( inventory.First() == named
            && inventory.Where( entry => entry.Origin == StyleClassOrigin.Author ).Select( entry => entry.ClassName ).SequenceEqual( [ "fixed", "note" ] ),
            "Named styles do not come first, or the author classes are not listed: " + string.Join( ",", inventory.Select( entry => entry.Origin + ":" + entry.ClassName ) ) );
        // A class with the direct-formatting prefix is generated whether or not a rule defines it.
        var generated = Drafted( session, "a.xhtml", source => source.Replace( "class='note'", "class='note bp-d-0123abcd-1'", StringComparison.Ordinal ).Replace( "class=\"note\"", "class=\"note bp-d-0123abcd-1\"", StringComparison.Ordinal ) );
        Assert.True( generated.Single( entry => entry.ClassName == "bp-d-0123abcd-1" ) is { Origin: StyleClassOrigin.Generated, Uses: 1 }, "A direct-formatting class is not listed as generated" );
        // The print profile states its own CSS for the print only: the inventory of the book is the same with it.
        // #466 (833969a2). The print model left Core (#649), so this suite no longer builds the profile that states
        // ".printonly { color: red; }"; that a profile holds its own CSS is checked by the print model suite
        // ("extraCss" in PrintModelSuite.PrintProfiles and PrintInspector). The inventory half is unchanged.
        Assert.True( Inventory( session ).Classes.Select( entry => entry.ClassName ).SequenceEqual( inventory.Select( entry => entry.ClassName ) )
            && inventory.All( entry => entry.ClassName != "printonly"
            && entry.Rules.All( found => book.Resources.ContainsKey( found.Resource ) ) ),
            "The inventory lists something the book does not hold" );
    }

    // Issue #599 ("distinguish author vs user-named styles"): the catalog offers every class that a paragraph of the book carries
    // as a style, so a catalog style alone does not make a class the user's. A class is the user's only when the user
    // named it, built in when the application defines it, and generated for every class that direct formatting writes.
    [ Fact ]
    public async Task ClassOrigins()
    {
        var session = await CssSession();
        await session.ModifyStyleAsync( BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead" ), ct: TestContext.Current.CancellationToken );
        var heading = BookStyles.Copy( BookStyles.Defaults.First( style => style.Tag == "h1" ) );
        heading.Properties[ CssProperties.FontSize ] = "30px";
        await session.ModifyStyleAsync( heading, ct: TestContext.Current.CancellationToken );
        var classes = Drafted( session, "a.xhtml", source => source.Replace( "Alpha", "<span class='bp-font-0123abcd bp-size-0123abcd bp-align-0123abcd bp-d-0123abcd-1 ghost'>Alpha</span>", StringComparison.Ordinal ) );
        Assert.Equal(
            [ ( StyleClassOrigin.Named, "Lead" ),
                ( StyleClassOrigin.BuiltIn, heading.ClassName ),
                ( StyleClassOrigin.Author, "note" ),
                ( StyleClassOrigin.Generated, "bp-align-0123abcd" ),
                ( StyleClassOrigin.Generated, "bp-d-0123abcd-1" ),
                ( StyleClassOrigin.Generated, "bp-font-0123abcd" ),
                ( StyleClassOrigin.Generated, "bp-size-0123abcd" ),
                ( StyleClassOrigin.Undefined, "ghost" ) ],
            classes.Where( entry => entry.ClassName != "fixed" && ( entry.Origin != StyleClassOrigin.BuiltIn || entry.Style!.Id == heading.Id ) )
                .Select( entry => ( entry.Origin, entry.Origin == StyleClassOrigin.Named ? entry.Style!.Name : entry.ClassName ) ) );
        Assert.True( classes.Single( entry => entry.ClassName == "note" ).Style is { } author && !BookStyles.IsUserStyle( author ), "The catalog no longer offers the author's class as a style" );
    }

    // Issue #599 ("draft-aware effective cascade"; "Test invalid/multiple draft CSS, undo"): the effect at the first use is the
    // cascade of the drafts of every stylesheet and document. An invalid draft counts as it last was valid, and taking the
    // drafts back brings the committed cascade back.
    [ Fact ]
    public async Task EffectFollowsDrafts()
    {
        const string first = "styles/book.css", second = "styles/extra.css";
        var session = new EditingSession();
        session.SetBook( Revision,
            await EpubBook( "drafts.epub",
                "package.opf",
                new Dictionary<string, string>
                {
                    [ first ] = ".note { color: navy; margin-top: 1px; }",
                    [ second ] = ".note { margin-top: 2px; }",
                    [ "a.xhtml" ] = Page( "<p class='note'>Alpha</p>" ),
                    [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='s1' href='{first}' media-type='text/css'/><item id='s2' href='{second}' media-type='text/css'/><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='a'/></spine></package>"
                } ) );
        var committed = Note();
        Assert.Equal( ( "rgba(0, 0, 128, 1)", "2px", second ), committed );
        var ( book, extra, chapter ) = ( session.Open( Revision, first ), session.Open( Revision, second ), session.Open( Revision, "a.xhtml" ) );
        session.UpdateDraft( book, ".note { color: red; margin-top: 3px !important; }" );
        Assert.Equal( ( "rgba(255, 0, 0, 1)", "3px", first ), Note() );
        session.UpdateDraft( extra, ".note { margin-top: 4px !important; }" );
        Assert.Equal( ( "rgba(255, 0, 0, 1)", "4px", second ), Note() );
        session.UpdateDraft( extra, ".note { margin-top: 5px; content: \"unfinished\n}" );
        Assert.NotNull( extra.Error );
        Assert.Equal( ( "rgba(255, 0, 0, 1)", "4px", second ), Note() );
        session.UpdateDraft( chapter, chapter.Draft.Replace( "<p class", "<p style='margin-top: 6px !important' class", StringComparison.Ordinal ) );
        Assert.Equal( "6px", Note().Margin );
        foreach ( var buffer in new[] { book, extra, chapter } )
        {
            session.UpdateDraft( buffer, buffer.Baseline );
        }

        Assert.Equal( committed, Note() );
        return;

        static string Page( string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>t</title><link rel='stylesheet' href='{first}'/><link rel='stylesheet' href='{second}'/></head><body>\n{body}\n</body></html>";

        ( string Color, string Margin, string Origin ) Note()
        {
            var inventory = Inventory( session );
            var effect = inventory.Effect( inventory.Classes.Single() )!;
            var margin = effect.Properties.Single( property => property.Property == "margin-top" );
            return ( effect.Properties.Single( property => property.Property == "color" ).Computed, margin.Computed, margin.Declarations.Single( declaration => declaration.Applied ).Origin );
        }
    }

    // Issue #599 ("live preview"): the inventory follows typing in a large book, so a source that did not change is not
    // parsed again. The rules of such a source are the same objects as before.
    [ Fact ]
    public async Task UnchangedSourcesAreReadOnce()
    {
        var session = await CssSession();
        var first = Inventory( session );
        var chapter = session.Open( Revision, "a.xhtml" );
        session.UpdateDraft( chapter, chapter.Draft.Replace( "Alpha</p>", "Alpha</p><p class='note'>More</p>", StringComparison.Ordinal ) );
        var typed = Inventory( session, first );
        Assert.Equal( 3, Note( typed ).Uses );
        Assert.Same( Note( first ).Rules.Single(), Note( typed ).Rules.Single() );
        var sheet = session.Open( Revision, CssSheet );
        session.UpdateDraft( sheet, sheet.Draft + " .late { color: red; }" );
        var styled = Inventory( session, typed );
        Assert.NotSame( Note( typed ).Rules.Single(), Note( styled ).Rules.Single() );
        Assert.Equal( 3, Note( styled ).Uses );
        Assert.Contains( styled.Classes, entry => entry.ClassName == "late" );
        return;

        static StyleClassEntry Note( StyleInventory inventory ) => inventory.Classes.Single( entry => entry.ClassName == "note" );
    }
}
