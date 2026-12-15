using System.Globalization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Disambiguation, cite grouping and page ranges of the CSL processor (#391). Most cases are transcribed from the official CSL
/// test suite (github.com/citation-style-language/test-suite at 6eefc5b0, processor-tests/humans); each names its fixture, keeps its style,
/// items and expected output, and omits only the empty info element and the items' unused fields.
/// </summary>
internal sealed partial class ReferenceSuite
{
    /// <summary>The items of disambiguate_AddNamesSuccess: two works of 1980 whose first authors are the same.</summary>
    private const string CslSmithBrownJones = """
        [{"id":"ITEM-1","type":"book","issued":{"date-parts":[[1980]]},"author":[{"family":"Smith","given":"John"},{"family":"Brown","given":"John"},{"family":"Jones","given":"John"}]},
         {"id":"ITEM-2","type":"book","issued":{"date-parts":[[1980]]},"author":[{"family":"Smith","given":"John"},{"family":"Beefheart","given":"Captain"},{"family":"Jones","given":"John"}]}]
        """;

    /// <summary>The style of disambiguate_AddNamesSuccess and disambiguate_AddNamesFailure, with the given citation options.</summary>
    private static CslStyle CslAddNamesStyle( string options ) => CslSuiteStyle( $"""
        <citation et-al-min="3" et-al-use-first="1" {options}>
          <layout delimiter="; ">
            <group delimiter=" ">
              <names delimiter=", " variable="author"><name and="symbol" delimiter-precedes-last="never" form="short"/></names>
              <date variable="issued" prefix="(" suffix=")"><date-part name="year"/></date>
            </group>
          </layout>
        </citation>
        """ );

    /// <summary>The style of the given-name fixtures that render short names with the year and year suffix in parentheses.</summary>
    private static CslStyle CslShortNamesWithYearStyle( string options, string name ) => CslSuiteStyle( $"""
        <citation {options}>
          <layout delimiter="; ">
            <names delimiter=", " variable="author">{name}</names>
            <group prefix=" (" suffix=")"><date variable="issued"><date-part name="year"/></date><text variable="year-suffix"/></group>
          </layout>
        </citation>
        """ );

    /// <summary>The items of disambiguate_AllNamesBaseNameCountOnFailureIfYearSuffixAvailable, with the second given name of ITEM-2 as given.</summary>
    private static string CslAsthmaDropsy( string secondGiven ) => $$"""
        [{"id":"ITEM-1","type":"book","title":"Book A","issued":{"date-parts":[["1990"]]},"author":[{"family":"Asthma","given":"Albert"},{"family":"Bronchitis","given":"Bosworth"},{"family":"Cold","given":"Crispin"}]},
         {"id":"ITEM-2","type":"book","title":"Book B","issued":{"date-parts":[["1990"]]},"author":[{"family":"Asthma","given":"Albert"},{"family":"Bronchitis","given":"{{secondGiven}}"},{"family":"Cold","given":"Crispin"}]},
         {"id":"ITEM-3","type":"book","title":"Book C","issued":{"date-parts":[["2000"]]},"author":[{"family":"Dropsy","given":"Devon"},{"family":"Enteritis","given":"Edward"},{"family":"Fever","given":"Xavier"}]},
         {"id":"ITEM-4","type":"book","title":"Book D","issued":{"date-parts":[["2000"]]},"author":[{"family":"Dropsy","given":"Devon"},{"family":"Enteritis","given":"Ernie"},{"family":"Fever","given":"Yves"}]}]
        """;

    /// <summary>A style as the CSL test suite writes it: class="note", CSL 1.0, and the given citation, macros and bibliography.</summary>
    private static CslStyle CslSuiteStyle( string body ) => CslStyle.Parse( $"""
        <style xmlns="http://purl.org/net/xbiblio/csl" class="note" version="1.0">
          <info><title>CSL test suite</title><id>urn:bookproof:test:csl-suite</id></info>
          {body}
        </style>
        """ );

    /// <summary>The plain text of each cluster, given as the IDs of its items; the suite cites all items in one cluster when it lists none.</summary>
    private static IEnumerable<string> CslSuiteCitations( CslStyle style, string json, params string[][] clusters )
    {
        var rendering = RenderCsl( style, clusters.Select( ( ids, index ) => new CslCluster( "c" + index, [ .. ids.Select( id => new CslCite( id ) ) ] ) ), json: json );
        Check( rendering.Findings.IsEmpty, string.Join( "; ", rendering.Findings.Select( finding => finding.Message ) ) );
        return rendering.Citations.Select( citation => citation.Text );
    }

    private async Task CslDisambiguationChecks()
    {
        // Issue #391 (disambiguation; official CSL fixtures; repeated references, same author/year): disambiguate-add-names shows
        // hidden names one at a time until the cites differ (disambiguate_AddNamesSuccess), takes them back when no number of
        // names helps (disambiguate_AddNamesFailure), and keeps the names that split a group before year suffixes tell the rest
        // apart (disambiguate_YearSuffixAtTwoLevels).
        await Test( "CSL disambiguation adds hidden names one at a time and keeps those that split an ambiguous group",
            () =>
            {
                SameTexts( CslSuiteCitations( CslAddNamesStyle( """disambiguate-add-names="true" """ ), CslSmithBrownJones, [ "ITEM-1", "ITEM-2" ] ),
                    "Smith, Brown, et al. (1980); Smith, Beefheart, et al. (1980)" );

                const string identical = """
                    [{"id":"ITEM-1","type":"book","issued":{"date-parts":[[1980]]},"author":[{"family":"Smith","given":"John"},{"family":"Brown","given":"John"},{"family":"Jones","given":"John"}]},
                     {"id":"ITEM-2","type":"book","issued":{"date-parts":[[1980]]},"author":[{"family":"Smith","given":"John"},{"family":"Brown","given":"John"},{"family":"Jones","given":"John"}]}]
                    """;
                SameTexts( CslSuiteCitations( CslAddNamesStyle( """disambiguate-add-names="true" """ ), identical, [ "ITEM-1", "ITEM-2" ] ),
                    "Smith et al. (1980); Smith et al. (1980)" );

                const string twoLevels = """
                    [{"id":"ITEM-1","type":"book","issued":{"date-parts":[[1986]]},"author":[{"family":"Smith","given":"John"},{"family":"Jones","given":"John"},{"family":"Brown","given":"John"}]},
                     {"id":"ITEM-2","type":"book","issued":{"date-parts":[[1986]]},"author":[{"family":"Smith","given":"John"},{"family":"Jones","given":"John"},{"family":"Brown","given":"John"}]},
                     {"id":"ITEM-3","type":"book","issued":{"date-parts":[[1986]]},"author":[{"family":"Smith","given":"John"},{"family":"Jones","given":"John"},{"family":"Brown","given":"John"},{"family":"Green","given":"John"}]},
                     {"id":"ITEM-4","type":"book","issued":{"date-parts":[[1986]]},"author":[{"family":"Smith","given":"John"},{"family":"Jones","given":"John"},{"family":"Brown","given":"John"},{"family":"Green","given":"John"}]}]
                    """;
                var withSuffixes = CslAddNamesStyle( """disambiguate-add-names="true" disambiguate-add-year-suffix="true" """ );
                SameTexts( CslSuiteCitations( withSuffixes, twoLevels, [ "ITEM-1", "ITEM-2", "ITEM-3", "ITEM-4" ] ),
                    "Smith, Jones & Brown (1986a); Smith, Jones & Brown (1986b); Smith, Jones, Brown, et al. (1986a); Smith, Jones, Brown, et al. (1986b)" );
                return Task.CompletedTask;
            } );

        // Issue #391 (disambiguation; official CSL fixtures; names in Serbian and other scripts): the by-cite rule expands only the
        // names that tell ambiguous cites apart, to initials when they differ (disambiguate_ByCiteGivennameShortFormInitializeWith)
        // and to the given name when the initials are the same (disambiguate_ByCiteMinimalGivennameExpandMinimalNames), together
        // with added names (disambiguate_ByCiteRetainNamesOnFailureIfYearSuffixNotAvailable); a cite that is not ambiguous keeps
        // its short name.
        await Test( "CSL by-cite given-name disambiguation expands only the names that tell ambiguous cites apart",
            () =>
            {
                const string people = """
                    [{"id":"ITEM-1","type":"book","author":[{"family":"Roe","given":"Jane"}]},{"id":"ITEM-2","type":"book","author":[{"family":"Doe","given":"John"}]},
                     {"id":"ITEM-3","type":"book","author":[{"family":"Doe","given":"Aloysius"}]},{"id":"ITEM-4","type":"book","author":[{"family":"Smith","given":"Thomas"}]},
                     {"id":"ITEM-5","type":"book","author":[{"family":"Smith","given":"Ted"}]}]
                    """;
                var shortNames = CslSuiteStyle( """
                    <citation disambiguate-add-givenname="true" givenname-disambiguation-rule="by-cite">
                      <layout delimiter="; "><names variable="author"><name form="short" initialize-with=""/></names></layout>
                    </citation>
                    """ );
                SameTexts( CslSuiteCitations( shortNames, people, [ "ITEM-1" ], [ "ITEM-2", "ITEM-3" ], [ "ITEM-4", "ITEM-5" ] ), "Roe", "J Doe; A Doe", "Thomas Smith; Ted Smith" );

                const string minimal = """
                    [{"id":"ambigs-16","type":"book","title":"Book M","issued":{"date-parts":[["1990"]]},"author":[{"family":"Asthma","given":"Albert"},{"family":"Bronchitis","given":"Brandon"},{"family":"Cold","given":"Charles"}]},
                     {"id":"ambigs-17","type":"book","title":"Book M","issued":{"date-parts":[["1990"]]},"author":[{"family":"Asthma","given":"Albert"},{"family":"Bronchitis","given":"Biff"},{"family":"Cold","given":"Curtis"}]}]
                    """;
                var initialized = CslSuiteStyle( """
                    <citation disambiguate-add-givenname="true" disambiguate-add-names="true" et-al-min="3" et-al-use-first="1" givenname-disambiguation-rule="by-cite">
                      <layout delimiter="; "><names variable="author"><name delimiter=", " initialize-with="."/></names></layout>
                    </citation>
                    """ );
                SameTexts( CslSuiteCitations( initialized, minimal, [ "ambigs-16", "ambigs-17" ] ), "A. Asthma, Brandon Bronchitis, et al.; A. Asthma, Biff Bronchitis, et al." );

                var retained = CslShortNamesWithYearStyle(
                    """disambiguate-add-givenname="true" disambiguate-add-names="true" et-al-min="3" et-al-use-first="1" givenname-disambiguation-rule="by-cite" """,
                    """<name delimiter=", " form="short" initialize-with="."/>""" );
                SameTexts( CslSuiteCitations( retained, CslAsthmaDropsy( "Beauregarde" ), [ "ITEM-1", "ITEM-2", "ITEM-3", "ITEM-4" ] ),
                    "Asthma, Bosworth Bronchitis, et al. (1990); Asthma, Beauregarde Bronchitis, et al. (1990); " +
                    "Dropsy, Edward Enteritis, et al. (2000); Dropsy, Ernie Enteritis, et al. (2000)" );
                return Task.CompletedTask;
            } );

        // Issue #391 (disambiguation; official CSL fixtures): the global rules expand every name that shares its family name with
        // another person, whether or not the cite is ambiguous (disambiguate_AllNamesGenerally); the initials rules stop at initials
        // and leave names whose initials match (disambiguate_ToInitialOnly); the primary-name rules expand only first names
        // (disambiguate_PrimaryNameWithInitialsLimitedToPrimary); spacing in initials does not make two people
        // (disambiguate_DifferentSpacingInInitials); and identical cites drop the added names again when year suffixes can tell
        // them apart (disambiguate_AllNamesBaseNameCountOnFailureIfYearSuffixAvailable).
        await Test( "CSL global given-name rules expand ambiguous names everywhere, to initials or for first names only",
            () =>
            {
                const string bronchitis = """
                    [{"id":"ITEM-1","type":"book","title":"Book A","issued":{"date-parts":[["1980"]]},"author":[{"family":"Asthma","given":"Albert"},{"family":"Bronchitis","given":"Bosworth"},{"family":"Cold","given":"Crispin"}]},
                     {"id":"ITEM-2","type":"book","title":"Book B","issued":{"date-parts":[["1995"]]},"author":[{"family":"Asthma","given":"Albert"},{"family":"Bronchitis","given":"Beauregarde"},{"family":"Cold","given":"Odeous"}]}]
                    """;
                const string allNamesName = """<name and="text" delimiter=", " delimiter-precedes-last="never" form="short" initialize-with="."/>""";
                var allNames = CslShortNamesWithYearStyle( """disambiguate-add-givenname="true" disambiguate-add-year-suffix="true" givenname-disambiguation-rule="all-names" """,
                    allNamesName );
                SameTexts( CslSuiteCitations( allNames, bronchitis, [ "ITEM-1", "ITEM-2" ] ),
                    "Asthma, Bosworth Bronchitis and C. Cold (1980); Asthma, Beauregarde Bronchitis and O. Cold (1995)" );

                const string smiths = """
                    [{"id":"ITEM-1","type":"book","author":[{"family":"Smith","given":"Cecil"}]},{"id":"ITEM-2","type":"book","author":[{"family":"Smith","given":"Charles"}]},
                     {"id":"ITEM-3","type":"book","author":[{"family":"Muggins","given":"Bob"}]},{"id":"ITEM-4","type":"book","author":[{"family":"Muggins","given":"Jardine"}]}]
                    """;
                var initialsOnly = CslSuiteStyle( """
                    <citation disambiguate-add-givenname="true" givenname-disambiguation-rule="all-names-with-initials">
                      <layout delimiter="; ">
                        <names delimiter=", " variable="author"><name and="text" delimiter-precedes-last="never" initialize-with="." form="short"/></names>
                      </layout>
                    </citation>
                    """ );
                SameTexts( CslSuiteCitations( initialsOnly, smiths, [ "ITEM-1", "ITEM-2", "ITEM-3", "ITEM-4" ] ), "Smith; Smith; B. Muggins; J. Muggins" );

                const string primary = """
                    [{"id":"ITEM-1","type":"book","title":"Book A","issued":{"date-parts":[["1980"]]},"author":[{"family":"Asthma","given":"Albert"},{"family":"Bronchitis","given":"Bosworth"},{"family":"Cold","given":"Crispin"}]},
                     {"id":"ITEM-2","type":"book","title":"Book B","issued":{"date-parts":[["1995"]]},"author":[{"family":"Asthma","given":"Gargoyle"},{"family":"Bronchitis","given":"Billy"},{"family":"Cold","given":"Odeous"}]},
                     {"id":"ITEM-3","type":"book","title":"Book B","issued":{"date-parts":[["1995"]]},"author":[{"family":"Dropsy","given":"Duncan"},{"family":"Asthma","given":"Albert"}]}]
                    """;
                var primaryNames = CslShortNamesWithYearStyle(
                    """et-al-min="3" et-al-use-first="1" disambiguate-add-givenname="true" disambiguate-add-year-suffix="true" givenname-disambiguation-rule="primary-name-with-initials" """,
                    allNamesName );
                SameTexts( CslSuiteCitations( primaryNames, primary, [ "ITEM-1", "ITEM-2", "ITEM-3" ] ), "A. Asthma et al. (1980); G. Asthma et al. (1995); Dropsy and Asthma (1995)" );

                const string spacing = """
                    [{"id":"ITEM-1","type":"book","title":"His Anonymous Life (part 1)","author":[{"family":"Doe","given":"J. J."}]},
                     {"id":"ITEM-2","type":"book","title":"His Anonymous Life (part 2)","author":[{"family":"Doe","given":"J.J."}]}]
                    """;
                var spacingStyle = CslSuiteStyle( """
                    <citation disambiguate-add-givenname="true" givenname-disambiguation-rule="all-names">
                      <layout delimiter="; ">
                        <names variable="author"><name form="short" initialize-with=". " name-as-sort-order="first" sort-separator=", "/></names>
                        <text variable="title" prefix=", "/>
                      </layout>
                    </citation>
                    """ );
                SameTexts( CslSuiteCitations( spacingStyle, spacing, [ "ITEM-1", "ITEM-2" ] ), "Doe, His Anonymous Life (part 1); Doe, His Anonymous Life (part 2)" );

                var baseCount = CslShortNamesWithYearStyle(
                    """disambiguate-add-givenname="true" disambiguate-add-names="true" disambiguate-add-year-suffix="true" et-al-min="3" et-al-use-first="1" givenname-disambiguation-rule="all-names" """,
                    """<name delimiter=", " form="short" initialize-with="."/>""" );
                SameTexts( CslSuiteCitations( baseCount, CslAsthmaDropsy( "Bosworth" ), [ "ITEM-1", "ITEM-2", "ITEM-3", "ITEM-4" ] ),
                    "Asthma et al. (1990a); Asthma et al. (1990b); Dropsy, Edward Enteritis, et al. (2000); Dropsy, Ernie Enteritis, et al. (2000)" );
                return Task.CompletedTask;
            } );

        // Issue #391 (disambiguation, note styles, ibid/subsequent logic; official CSL fixtures): an element under
        // disambiguate="true" renders only for cites that names cannot tell apart (disambiguate_ByCiteDisambiguateCondition), and
        // the bibliography shows it for the same items (disambiguate_DisambiguateTrueReflectedInBibliography). A note style's
        // ambiguity is decided on the subsequent form, so only the short notes of one author's two cited works gain a title
        // (disambiguate_BasedOnSubsequentFormWithBackref2).
        await Test( "CSL disambiguate condition renders only for otherwise identical cites and in their bibliography entries",
            () =>
            {
                const string doeRoe = """
                    [{"id":"ITEM-1","type":"book","title":"Book A","issued":{"date-parts":[["2000"]]},"author":[{"family":"Doe","given":"John"},{"family":"Roe","given":"Jane"}]},
                     {"id":"ITEM-2","type":"book","title":"Book B","issued":{"date-parts":[["2000"]]},"author":[{"family":"Doe","given":"John"},{"family":"Roe","given":"Jane"}]}]
                    """;
                var byCite = CslSuiteStyle( """
                    <citation disambiguate-add-givenname="true" disambiguate-add-names="true" et-al-min="2" et-al-use-first="1" givenname-disambiguation-rule="by-cite">
                      <layout delimiter="; ">
                        <group delimiter=", ">
                          <names variable="author"><name and="symbol" delimiter=", " form="short"/></names>
                          <choose><if disambiguate="true"><text font-style="italic" variable="title"/></if></choose>
                        </group>
                        <group prefix=" (" suffix=")"><date variable="issued"><date-part name="year"/></date></group>
                      </layout>
                    </citation>
                    """ );
                var rendering = RenderCsl( byCite, [ CslClusterOf( "c", new CslCite( "ITEM-1" ), new CslCite( "ITEM-2" ) ) ], json: doeRoe );
                SameText( rendering.Citations[ 0 ].Xhtml, "Doe et al., <i>Book A</i> (2000); Doe et al., <i>Book B</i> (2000)" );

                const string smithBrown = """
                    [{"id":"ITEM-1","type":"book","title":"Book One","author":[{"family":"Smith","given":"Alan"}]},
                     {"id":"ITEM-2","type":"book","title":"Book Two","author":[{"family":"Smith","given":"Alan"}]},
                     {"id":"ITEM-3","type":"book","title":"Book the X","author":[{"family":"Brown","given":"Cadbury"}]}]
                    """;
                const string authorWithTitle = """
                    <layout delimiter="; ">
                      <group delimiter=", "><text macro="author"/><choose><if disambiguate="true"><text variable="title"/></if></choose></group>
                    </layout>
                    """;
                var reflected = CslSuiteStyle( $"""
                    <macro name="author"><names variable="author"><name form="short"/></names></macro>
                    <citation>{authorWithTitle}</citation>
                    <bibliography>{authorWithTitle.Replace( " delimiter=\"; \"", "", StringComparison.Ordinal )}</bibliography>
                    """ );
                var bibliography = RenderCsl( reflected, [ CslClusterOf( "c", new CslCite( "ITEM-1" ), new CslCite( "ITEM-2" ), new CslCite( "ITEM-3" ) ) ], json: smithBrown );
                SameTexts( bibliography.Bibliography.Select( entry => entry.Text ), "Smith, Book One", "Smith, Book Two", "Brown" );

                const string backref = """
                    [{"id":"ITEM-1","type":"book","title":"His Book","issued":{"date-parts":[["2000"]]},"author":[{"family":"Doe","given":"John"}]},
                     {"id":"ITEM-2","type":"book","title":"His Other Book","issued":{"date-parts":[["2001"]]},"author":[{"family":"Doe","given":"John"}]},
                     {"id":"ITEM-3","type":"book","title":"Her Book","issued":{"date-parts":[["1998"]]},"author":[{"family":"Roe","given":"Jane"}]},
                     {"id":"ITEM-4","type":"book","title":"Her Other Book","issued":{"date-parts":[["1999"]]},"author":[{"family":"Roe","given":"Jane"}]}]
                    """;
                var notes = CslSuiteStyle( """
                    <citation>
                      <layout delimiter="; " suffix=".">
                        <choose>
                          <if position="first">
                            <names variable="author"><name/></names>
                            <text prefix=", " variable="title"/>
                            <date variable="issued"><date-part name="year" prefix=" (" suffix=")"/></date>
                          </if>
                          <else-if position="subsequent">
                            <names variable="author"><name form="short"/></names>
                            <choose><if disambiguate="true"><text prefix=", " variable="title"/></if></choose>
                            <text prefix=", " suffix=" " value="supra note"/>
                            <text variable="first-reference-note-number"/>
                          </else-if>
                          <else><text value="FAILED TO MATCH"/></else>
                        </choose>
                      </layout>
                    </citation>
                    """ );
                CslCluster[] clusters =
                [
                    new( "CITATION-1", [ new( "ITEM-1" ), new( "ITEM-2" ) ], 1 ),
                    new( "CITATION-2", [ new( "ITEM-3" ) ], 2 ),
                    new( "CITATION-3", [ new( "ITEM-3" ) ], 3 ),
                    new( "CITATION-4", [ new( "ITEM-1" ) ], 4 ),
                    new( "CITATION-5", [ new( "ITEM-3" ) ], 5 )
                ];
                SameTexts( RenderCsl( notes, clusters, json: backref ).Citations.Select( citation => citation.Text ),
                    "John Doe, His Book (2000); John Doe, His Other Book (2001).", "Jane Roe, Her Book (1998).", "Roe, supra note 2.", "Doe, His Book, supra note 1.",
                    "Roe, supra note 2." );
                return Task.CompletedTask;
            } );

        // Issue #391 (author-date styles, repeated references, citation order changes; official CSL fixtures): collapse="year"
        // names an author once for consecutive cites (collapse_AuthorCollapse), also before a cite without a date
        // (collapse_AuthorCollapseNoDate), but not when et al. makes the names differ
        // (collapse_AuthorCollapseDifferentAuthorsOneWithEtAl); cite-group-delimiter moves cites of one author together after
        // sorting (sort_CiteGroupDelimiter); and in a collapsed group a cite with a locator is followed by the after-collapse
        // delimiter (the second citation of collapse_ChicagoAfterCollapse, with its 500-line style reduced to the elements that
        // citation renders). Editors that stand in for the author collapse the same way, and the later cites drop the whole
        // substitute rather than falling through to the title after it.
        await Test( "CSL collapse year names each author once per cite group and cite grouping keeps an author's cites together",
            () =>
            {
                const string smith = """
                    [{"id":"ITEM-1","type":"book","title":"Ignore me 1","issued":{"date-parts":[[1900]]},"author":[{"family":"Smith","given":"John"}]},
                     {"id":"ITEM-2","type":"book","title":"Ignore me 2","issued":{"date-parts":[[2000]]},"author":[{"family":"Smith","given":"John"}]},
                     {"id":"ITEM-3","type":"book","title":"Ignore me 3","author":[{"family":"Smith","given":"John"}]}]
                    """;
                SameTexts( CslSuiteCitations( Collapsing( "" ), smith, [ "ITEM-1", "ITEM-2" ] ), "(Smith 1900, 2000)" );
                SameTexts( CslSuiteCitations( Collapsing( "" ), smith, [ "ITEM-3", "ITEM-1", "ITEM-2" ] ), "(Smith, 1900, 2000)" );
                const string etAl = """
                    [{"id":"ITEM-1","type":"book","issued":{"date-parts":[[1900]]},"author":[{"family":"Smith","given":"John"}]},
                     {"id":"ITEM-2","type":"book","issued":{"date-parts":[[2000]]},"author":[{"family":"Smith","given":"John"},{"family":"Jones","given":"Rodney"}]}]
                    """;
                SameTexts( CslSuiteCitations( Collapsing( """et-al-min="2" et-al-use-first="1" """ ), etAl, [ "ITEM-1", "ITEM-2" ] ), "(Smith 1900, Smith et al. 2000)" );
                const string edited = """
                    [{"id":"e1","type":"book","title":"Zbornik I","issued":{"date-parts":[[2001]]},"editor":[{"family":"Lukić","given":"Lazar"}]},
                     {"id":"e2","type":"book","title":"Zbornik II","issued":{"date-parts":[[2002]]},"editor":[{"family":"Lukić","given":"Lazar"}]}]
                    """;
                var substituted = CslStyle.Parse( CslStyleSource( """
                    <group delimiter=" ">
                      <names variable="author"><name form="short"/><substitute><names variable="editor"/><text variable="title"/></substitute></names>
                      <date variable="issued"><date-part name="year"/></date>
                    </group>
                    """, citationAttributes: """collapse="year" """ ).Replace( "<layout>", """<layout prefix="(" suffix=")" delimiter="; ">""", StringComparison.Ordinal ) );
                SameTexts( CslSuiteCitations( substituted, edited, [ "e1", "e2" ] ), "(Lukić 2001, 2002)" );

                var grouping = CslStyle.Parse( """
                    <style xmlns="http://purl.org/net/xbiblio/csl" class="in-text" version="1.0">
                      <info><title>CSL test suite</title><id>urn:bookproof:test:csl-suite</id></info>
                      <macro name="author"><names variable="author"><name form="short"/></names></macro>
                      <citation cite-group-delimiter=", ">
                        <sort><key variable="issued"/></sort>
                        <layout delimiter="; ">
                          <group delimiter=" "><text macro="author"/><date form="text" variable="issued" date-parts="year"/></group>
                        </layout>
                      </citation>
                    </style>
                    """ );
                const string aaltoBanda = """
                    [{"id":"ITEM-1","type":"book","issued":{"date-parts":[[2001]]},"author":[{"family":"Aalto","given":"Alan"}]},
                     {"id":"ITEM-2","type":"book","issued":{"date-parts":[[2000]]},"author":[{"family":"Aalto","given":"Alan"}]},
                     {"id":"ITEM-3","type":"book","issued":{"date-parts":[[1999]]},"author":[{"family":"Banda","given":"Gino"}]}]
                    """;
                SameTexts( CslSuiteCitations( grouping, aaltoBanda, [ "ITEM-1", "ITEM-3", "ITEM-2" ] ), "Banda 1999; Aalto 2000, Aalto 2001" );

                var chicago = CslSuiteStyle( """
                    <citation collapse="year" after-collapse-delimiter="; ">
                      <layout prefix="(" suffix=")" delimiter=", ">
                        <group delimiter=", ">
                          <group delimiter=" ">
                            <names variable="author"><name form="short" and="text" delimiter=", " initialize-with=". "/></names>
                            <date variable="issued"><date-part name="year"/></date>
                          </group>
                          <text variable="locator"/>
                        </group>
                      </layout>
                    </citation>
                    """ );
                const string wongGarcia = """
                    [{"id":"ITEM-5","type":"book","issued":{"date-parts":[[1999]]},"author":[{"family":"Wong","given":"Richard"}]},
                     {"id":"ITEM-6","type":"book","issued":{"date-parts":[[2000]]},"author":[{"family":"Wong","given":"Richard"}]},
                     {"id":"ITEM-7","type":"book","issued":{"date-parts":[[1998]]},"author":[{"family":"Garcia","given":"Randy"}]}]
                    """;
                var located = RenderCsl( chicago, [ CslClusterOf( "c", new CslCite( "ITEM-5", "328" ), new CslCite( "ITEM-6", "475" ), new CslCite( "ITEM-7", "67" ) ) ],
                    json: wongGarcia );
                SameText( located.Citations[ 0 ].Text, "(Wong 1999, 328; 2000, 475; Garcia 1998, 67)" );
                return Task.CompletedTask;

                static CslStyle Collapsing( string options ) => CslSuiteStyle( $"""
                    <citation collapse="year" {options}>
                      <layout prefix="(" suffix=")" delimiter=", ">
                        <group delimiter=" ">
                          <names variable="author"><name form="short"/></names>
                          <date variable="issued"><date-part name="year"/></date>
                        </group>
                      </layout>
                    </citation>
                    """ );
            } );

        // Issue #391 (locators and page numbers; official CSL fixtures): page-range-format follows the CSL appendix, with the
        // numeric examples of page_Chicago, page_Chicago16 and page_Minimal, minimal-two from the specification's examples, and a
        // range inside other text (number_MixedPageRange); a style without the attribute keeps the range as written.
        await Test( "CSL page ranges follow the expanded, minimal, minimal-two and Chicago formats",
            () =>
            {
                SamePages( "chicago",
                    ( "101-108", "101–8" ),
                    ( "3-10", "3–10" ),
                    ( "71-72", "71–72" ),
                    ( "96-117", "96–117" ),
                    ( "100-4", "100–104" ),
                    ( "600-13", "600–613" ),
                    ( "1100-23", "1100–1123" ),
                    ( "107-108", "107–8" ),
                    ( "505-17", "505–17" ),
                    ( "1002-1006", "1002–6" ),
                    ( "321-325", "321–25" ),
                    ( "415-532", "415–532" ),
                    ( "1536-538", "1536–38" ),
                    ( "11564-11568", "11564–68" ),
                    ( "11564-11578", "11564–78" ),
                    ( "13792-13803", "13792–803" ),
                    ( "1496-504", "1496–1504" ),
                    ( "2787-816", "2787–2816" ),
                    ( "11153-12359", "11153–2359" ),
                    ( "142-145 & 235", "142–45 & 235" ) );
                SamePages( "chicago-16",
                    ( "3-10", "3–10" ),
                    ( "71-2", "71–72" ),
                    ( "96-117", "96–117" ),
                    ( "100-104", "100–104" ),
                    ( "1100-13", "1100–1113" ),
                    ( "101-108", "101–8" ),
                    ( "808-833", "808–33" ),
                    ( "1103-1104", "1103–4" ),
                    ( "321-8", "321–28" ),
                    ( "498-532", "498–532" ),
                    ( "1087-89", "1087–89" ),
                    ( "1496-1500", "1496–500" ),
                    ( "11564-11615", "11564–615" ),
                    ( "12991-123001", "12991–123001" ) );
                SamePages( "minimal",
                    ( "101-108", "101–8" ),
                    ( "3-10", "3–10" ),
                    ( "71-72", "71–2" ),
                    ( "100-4", "100–4" ),
                    ( "1100-23", "1100–23" ),
                    ( "321-325", "321–5" ),
                    ( "1536-538", "1536–8" ),
                    ( "13792-13803", "13792–803" ),
                    ( "1496-504", "1496–504" ),
                    ( "2787-816", "2787–816" ) );
                SamePages( "minimal-two", ( "42-45", "42–45" ), ( "321-328", "321–28" ), ( "2787-2816", "2787–816" ) );
                SamePages( "expanded", ( "42-5", "42–45" ), ( "321-28", "321–328" ), ( "2787-816", "2787–2816" ) );
                SamePages( null, ( "321-28", "321–28" ), ( "1496-504", "1496–504" ) );
                return Task.CompletedTask;

                static void SamePages( string? format, params ( string Page, string Expected )[] cases )
                {
                    var style = CslStyle.Parse( CslStyleSource( """<text variable="page"/>""" )
                        .Replace( "version=\"1.0\"", format is null ? "version=\"1.0\"" : $"version=\"1.0\" page-range-format=\"{format}\"", StringComparison.Ordinal ) );
                    var json = "[" + string.Join( ",", cases.Select( ( entry, index ) => $$"""{"id":"p{{index}}","page":"{{entry.Page}}"}""" ) ) + "]";
                    var clusters = cases.Select( ( _, index ) => CslClusterOf( "c" + index, new CslCite( "p" + index ) ) );
                    Check( style.Findings.IsEmpty );
                    SameTexts( RenderCsl( style, clusters, json: json ).Citations.Select( citation => citation.Text ), [ .. cases.Select( entry => entry.Expected ) ] );
                }
            } );

        // Issue #391 (test official CSL styles; disambiguation; same author/year; name particles in Serbian data; no hardcoded APA
        // imitation): the bundled APA 7 and Chicago 18 styles now use nothing the processor reports. APA and Chicago author-date
        // name one author once for two works of one year, give two authors with one family name their initials, and add the
        // second author to tell apart two works whose first authors are the same; the Chicago styles shorten page ranges by the
        // chicago-16 rules. Every detail comes from the unmodified styles.
        await Test( "CSL bundled APA and Chicago styles render disambiguation, collapsing and page ranges without findings",
            () =>
            {
                const string items = """
                    [{"id":"nikolic2020a","type":"book","title":"Tipografija","edition":"2","publisher":"Clio","issued":{"date-parts":[[2020]]},"author":[{"family":"Nikolić","given":"Nada"}]},
                     {"id":"nikolic2020b","type":"book","title":"Prelom teksta","publisher":"Clio","issued":{"date-parts":[[2020]]},"author":[{"family":"Nikolić","given":"Nada"}]},
                     {"id":"jovanovicA","type":"book","title":"Slog","publisher":"Clio","issued":{"date-parts":[[2021]]},"author":[{"family":"Jovanović","given":"Ana"}]},
                     {"id":"jovanovicM","type":"book","title":"Korektura","publisher":"Clio","issued":{"date-parts":[[2021]]},"author":[{"family":"Jovanović","given":"Milan"}]},
                     {"id":"ilic1","type":"article-journal","title":"Prvi rad","container-title":"Zbornik","volume":"3","page":"1496-1504","issued":{"date-parts":[[2019]]},
                      "author":[{"family":"Ilić","given":"Ivan"},{"family":"Lukić","given":"Lazar"},{"family":"Perić","given":"Pera"}]},
                     {"id":"ilic2","type":"article-journal","title":"Drugi rad","container-title":"Zbornik","volume":"3","page":"321-28","issued":{"date-parts":[[2019]]},
                      "author":[{"family":"Ilić","given":"Ivan"},{"family":"Marković","given":"Marko"},{"family":"Perić","given":"Pera"}]}]
                    """;
                CslCluster[] clusters =
                [
                    new( "a", [ new( "nikolic2020a" ), new( "nikolic2020b", "12" ) ], 1 ),
                    new( "b", [ new( "jovanovicA" ), new( "jovanovicM" ) ], 2 ),
                    new( "c", [ new( "ilic1" ), new( "ilic2", "5-17" ) ], 3 ),
                    new( "d", [ new( "nikolic2020b" ) ], 4 )
                ];
                var styles = CitationStyleCatalog.Bundled.ToDictionary( option => option.Id, option => option.Style );
                Check( styles.Values.All( style => style.Findings.IsEmpty ),
                    string.Join( "; ", styles.Values.SelectMany( style => style.Findings ).Select( finding => finding.Message ) ) );

                var apa = RenderCsl( styles[ "http://www.zotero.org/styles/apa" ], clusters, json: items );
                Check( apa.Findings.IsEmpty, string.Join( "; ", apa.Findings.Select( finding => finding.Message ) ) );
                SameTexts( apa.Citations.Select( citation => citation.Text ), "(Nikolić, 2020b, 2020a, p. 12)", "(A. Jovanović, 2021; M. Jovanović, 2021)",
                    "(Ilić, Lukić, et al., 2019; Ilić, Marković, et al., 2019, pp. 5–17)", "(Nikolić, 2020a)" );
                SameText( apa.Bibliography[ 1 ].Text, "Ilić, I., Marković, M., & Perić, P. (2019). Drugi rad. Zbornik, 3, 321–328." );

                var authorDate = RenderCsl( styles[ "http://www.zotero.org/styles/chicago-author-date" ], clusters, json: items );
                Check( authorDate.Findings.IsEmpty, string.Join( "; ", authorDate.Findings.Select( finding => finding.Message ) ) );
                SameTexts( authorDate.Citations.Select( citation => citation.Text ), "(Nikolić 2020b, 2020a, 12)", "(A. Jovanović 2021; M. Jovanović 2021)",
                    "(Ilić, Lukić, et al. 2019; Ilić, Marković, et al. 2019, 5–17)", "(Nikolić 2020a)" );
                SameText( authorDate.Bibliography[ 0 ].Text, "Ilić, Ivan, Lazar Lukić, and Pera Perić. 2019. “Prvi Rad.” Zbornik 3: 1496–504." );

                var notes = RenderCsl( styles[ "http://www.zotero.org/styles/chicago-notes-bibliography" ], clusters, json: items );
                Check( notes.Findings.IsEmpty, string.Join( "; ", notes.Findings.Select( finding => finding.Message ) ) );
                SameText( notes.Citations[ 2 ].Text, "Ivan Ilić et al., “Prvi Rad,” Zbornik 3 (2019): 1496–504; Ivan Ilić et al., “Drugi Rad,” Zbornik 3 (2019): 5–17." );
                SameText( notes.Citations[ 3 ].Text, "Nikolić, Prelom Teksta." );
                return Task.CompletedTask;
            } );

        // Issue #391 (named limits; deterministic rendering; order changes): disambiguation does not depend on the order of the
        // input items, and data whose identical cites would need more renderings than the named limit is refused with a localized
        // message instead of rendering part of it.
        await Test( "CSL disambiguation is independent of item order and refuses data beyond its rendering limit",
            () =>
            {
                var style = CslAddNamesStyle( """disambiguate-add-names="true" disambiguate-add-year-suffix="true" """ );
                var items = CslItems( CslSmithBrownJones );
                var cluster = CslClusterOf( "c", new CslCite( "ITEM-1" ), new CslCite( "ITEM-2" ) );
                var forward = CslProcessor.Render( new( style, items, [ cluster ] ) );
                var backward = CslProcessor.Render( new( style, [ .. items.Reverse() ], [ cluster ] ) );
                SameText( backward.Citations[ 0 ].Text, forward.Citations[ 0 ].Text );

                // Every item hides the same 129 names behind et al., so the by-cite rule tries each hidden position for all of
                // them and takes it back: 1 000 + 2 × 1 000 × 129 renderings exceed the limit of 250 000.
                const int hiddenNames = 129;
                const int identicalItems = 1_000;
                var lead = new CslName
                {
                    Family = "Lead",
                    Given = "Ann"
                };
                var many = Enumerable.Range( 0, identicalItems )
                    .Select( item => new CslItemData( "i" + item.ToString( CultureInfo.InvariantCulture ),
                        "book",
                        ImmutableDictionary<string, string>.Empty,
                        ImmutableDictionary<string, ImmutableArray<CslName>>.Empty.Add( "author",
                            [
                                lead,
                                .. Enumerable.Range( 1, hiddenNames ).Select( position => new CslName
                            {
                                Family = "F" + position.ToString( CultureInfo.InvariantCulture ),
                                Given = "G" + item.ToString( CultureInfo.InvariantCulture )
                            } )
                        ] ),
                        ImmutableDictionary<string, CslDate>.Empty ) )
                    .ToImmutableArray();
                var expanding = CslStyleSource( """<names variable="author"><name form="short"/></names>""",
                    citationAttributes: """disambiguate-add-givenname="true" et-al-min="2" et-al-use-first="1" """ );
                var all = new CslCluster( "all", [ .. many.Select( item => new CslCite( item.Id ) ) ] );
                CslRefused( () => CslProcessor.Render( new( CslStyle.Parse( expanding ), many, [ all ] ) ),
                    ErrorText.Format( ReferenceUiText.CslDisambiguationBudgetExceeded, CslLimits.MaximumDisambiguationRenders ) );
                return Task.CompletedTask;
            } );
    }
}
