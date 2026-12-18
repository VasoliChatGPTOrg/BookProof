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
}
