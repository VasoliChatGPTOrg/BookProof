using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    private const string CslRepeatedAuthorsFixture = """
        [{"id":"A","type":"book","title":"Prva","author":[{"family":"Doe","given":"John"},{"family":"Roe","given":"Richard"}]},
         {"id":"B","type":"book","title":"Druga","author":[{"family":"Doe","given":"John"},{"family":"Roe","given":"Richard"}]},
         {"id":"C","type":"book","title":"Treća","author":[{"family":"Doe","given":"John"},{"family":"Poe","given":"Pat"}]},
         {"id":"D","type":"book","title":"Četvrta","author":[{"family":"Moe","given":"Mo"}]}]
        """;

    // Issue #687 (transferred #391 open point "subsequent-author-substitute is still reported as a finding"; CSL 1.0.2
    // "Reference Grouping"): each rule replaces the names of the first names element that repeat the entry before, compared
    // as rendered with the original names of that entry; the affixes of cs:names stay, and the style raises no finding.
    [ Theory( DisplayName = "subsequent-author-substitute replaces repeated names of the entry before by each rule" ) ]
    [ InlineData( "complete-all", "John Doe and Richard Roe. Prva|---. Druga|John Doe and Pat Poe. Treća|Mo Moe. Četvrta" ) ]
    [ InlineData( "complete-each", "John Doe and Richard Roe. Prva|--- and ---. Druga|John Doe and Pat Poe. Treća|Mo Moe. Četvrta" ) ]
    [ InlineData( "partial-each", "John Doe and Richard Roe. Prva|--- and ---. Druga|--- and Pat Poe. Treća|Mo Moe. Četvrta" ) ]
    [ InlineData( "partial-first", "John Doe and Richard Roe. Prva|--- and Richard Roe. Druga|--- and Pat Poe. Treća|Mo Moe. Četvrta" ) ]
    public void AuthorSubstitution( string rule, string expected )
    {
        var style = CslStyle.Parse( CslStyleSource( """<text variable="title"/>""", $"""
            <bibliography subsequent-author-substitute="---" subsequent-author-substitute-rule="{rule}">
              <layout><names variable="author" suffix="."><name and="text"/></names><text variable="title" prefix=" "/></layout>
            </bibliography>
            """ ), ct: TestContext.Current.CancellationToken );
        var rendering = RenderCslBibliography( style, CslRepeatedAuthorsFixture );
        Assert.Empty( style.Findings );
        Assert.Equal( expected, string.Join( "|", rendering.Bibliography.Select( entry => entry.Text ) ) );
    }

    // Issue #687 (transferred #391 open point "et-al-subsequent-* are still reported as findings"; CSL 1.0.2 "et-al-subsequent-min
    // and et-al-subsequent-use-first ... replace those of respectively et-al-min and et-al-use-first for subsequent cites"): the
    // first cite of an item shows every name, a later cite of it, ibid included, the shortened list, and another item's first
    // cite again every name.
    [ Fact( DisplayName = "et-al-subsequent options shorten the names of later cites of an item only" ) ]
    public void SubsequentEtAl()
    {
        var style = CslStyle.Parse( CslStyleSource( """<names variable="author"><name form="short" and="text"/></names>""",
            citationAttributes: """et-al-min="6" et-al-use-first="6" et-al-subsequent-min="3" et-al-subsequent-use-first="1" """ ), ct: TestContext.Current.CancellationToken );
        string[] cited = [ "jovanovic2021", "jovanovic2021", "petrovic2020", "nikolic2020a", "jovanovic2021" ];
        var rendering = RenderCsl( style, cited.Select( ( id, index ) => CslClusterOf( "c" + index, new CslCite( id ) ) ) );
        Assert.Empty( style.Findings );
        Assert.Equal( [ "Jovanović, Ilić, and Ђорђевић", "Jovanović et al.", "Petrović and Žić", "Nikolić", "Jovanović et al." ], rendering.Citations.Select( citation => citation.Text ) );
    }

    private const string CslYearSuffixFixture = """
        [{"id":"A1","type":"book","title":"A","issued":{"date-parts":[[2000]]},"author":[{"family":"Doe","given":"John"}]},
         {"id":"A2","type":"book","title":"B","issued":{"date-parts":[[2000]]},"author":[{"family":"Doe","given":"John"}]},
         {"id":"A3","type":"book","title":"C","issued":{"date-parts":[[2000]]},"author":[{"family":"Doe","given":"John"}]},
         {"id":"A4","type":"book","title":"D","issued":{"date-parts":[[2001]]},"author":[{"family":"Doe","given":"John"}]},
         {"id":"R1","type":"book","title":"E","issued":{"date-parts":[[2000]]},"author":[{"family":"Roe","given":"Richard"}]}]
        """;

    // Issue #687 (transferred #391 open point "collapse=\"year-suffix\" is still reported as a finding"; CSL 1.0.2 "Cite Collapsing"):
    // year-suffix renders only the suffix of a cite whose year repeats the cite before it in a group, joined by the
    // year-suffix delimiter, year-suffix-ranged joins three or more consecutive suffixes with an en dash while two stay apart
    // (suffixes go to the cited items only, so A1 and A3 are a and b), and a cite with a
    // locator is never shortened, with the after-collapse delimiter after it.
    [ Theory( DisplayName = "collapse year-suffix renders repeated years as their suffixes, and year-suffix-ranged joins consecutive ones" ) ]
    [ InlineData( "year-suffix", "A1 A2 A3 A4 R1", "(Doe 2000a, b, c, 2001; Roe 2000)" ) ]
    [ InlineData( "year-suffix-ranged", "A1 A2 A3 A4 R1", "(Doe 2000a–c, 2001; Roe 2000)" ) ]
    [ InlineData( "year-suffix-ranged", "A1 A3 R1", "(Doe 2000a, b; Roe 2000)" ) ]
    [ InlineData( "year-suffix", "A1 A2:5 A3", "(Doe 2000a, 2000b, 5; 2000c)" ) ]
    public void YearSuffixCollapsing( string collapse, string cited, string expected )
    {
        const string layout = """<group delimiter=" "><names variable="author"><name form="short"/></names><date variable="issued"><date-part name="year"/></date></group><text variable="locator" prefix=", "/>""";
        var style = CslStyle.Parse( CslStyleSource( layout, citationAttributes: $"""disambiguate-add-year-suffix="true" collapse="{collapse}" year-suffix-delimiter=", " """ )
            .Replace( "<layout>", """<layout prefix="(" suffix=")" delimiter="; ">""", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        CslCite[] cites = [ .. cited.Split( ' ' ).Select( cite => cite.Split( ':' ) is [ var id, var locator ] ? new CslCite( id, locator, "page" ) : new CslCite( cite ) ) ];
        var rendering = RenderCsl( style, [ new CslCluster( "c", [ .. cites ] ) ], json: CslYearSuffixFixture );
        Assert.Empty( style.Findings );
        Assert.Equal( expected, rendering.Citations.Single().Text );
    }
}
