using System.Globalization;
using System.Text.Json;
using Vipl.BookProof.References.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 ("cross-work correspondences where specified"; the owner left the design to the runner, runner decision of 2026-12-18
/// recorded on the issue): a passage of one work may be confirmed as parallel to a passage of another. It is a distinct relation, never an
/// edition mapping (#609 still refuses a correspondence between works), recorded only on an explicit confirmation, kept from version 4 of
/// the reference systems entry and listed apart from edition equivalents, so one work's locators never resolve in the other.
/// </summary>
public sealed partial class ReferenceSuite
{
    /// <summary>
    /// Saves a project over the locator book with <paramref name="library"/> as <paramref name="name"/> in the directory, reopens it (which
    /// must give the library back) and returns the session, the saved project and its reference systems entry. Shared by the #686 version 4
    /// persistence checks of source identifiers and parallels.
    /// </summary>
    private static async Task<( EditingSession Session, string Path, string Json )> SavedLocatorEntry( ReferenceSystemLibrary library, string directory, string name )
    {
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        session.ChangeReferences( session.Project.References, library );
        var ( path, _ ) = await SavedAndReopened( session.Project, directory, name, library );
        return ( session, path, await ReadReferenceEntry( path ) );
    }

    // Confirmation: a parallel needs two works and is recorded with its relation, basis and source; an edition correspondence between
    // works, a parallel within one work and a repeated pair are refused with their localized reasons.
    [ Fact( DisplayName = "A parallel between two works is recorded only on explicit confirmation, and an edition link across works or a parallel within one is refused" ) ]
    public void ParallelConfirmation()
    {
        var library = LocatorSystems();
        var a19 = new ReferenceLocator( KantA.Id, Label( "19" ) );
        var stephanus = new ReferenceLocator( Stephanus.Id, Label( "514", "a" ) );
        var ( parallel, id ) = ReferenceCorrespondences.ConfirmParallel( library, a19, stephanus, basis: "Kant's reading of the Republic" );
        var recorded = Assert.Single( parallel.Correspondences, correspondence => correspondence.Id == id );
        Assert.Equal( ReferenceRelation.Parallel, recorded.Relation );
        Assert.Equal( "Kant's reading of the Republic", recorded.Provenance.Evidence );
        parallel.Validate();

        Refused( () => ReferenceCorrespondences.Confirm( library, a19, stephanus ), ReferencesErrors.ReferenceCorrespondenceOtherWork );
        Refused( () => ReferenceCorrespondences.ConfirmParallel( library, a19, new( KantB.Id, Label( "33" ) ) ), ReferencesErrors.ReferenceParallelSameWork );
        Refused( () => ReferenceCorrespondences.ConfirmParallel( parallel, stephanus, a19 ), ReferencesErrors.ReferenceCorrespondenceExists );

        var sameWork = library with
        {
            Correspondences = [ recorded with
            {
                To = new( KantB.Id, Label( "33" ) )
            } ]
        };
        var edition = library with
        {
            Correspondences = [ recorded with
            {
                Relation = null
            } ]
        };
        Assert.Throws<InvalidDataException>( sameWork.Validate );
        Assert.Throws<InvalidDataException>( edition.Validate );
    }

    // Comparison: a parallel never becomes an equivalent of the compared locator, so it is not matched in the witnesses or counted in
    // one-to-many, and it is listed in Parallels from either side.
    [ Fact( DisplayName = "Comparing a locator lists its parallels apart and never matches the other work's passage as an equivalent" ) ]
    public async Task ParallelComparison()
    {
        var revision = await LocatorBook();
        var a19 = new ReferenceLocator( KantA.Id, Label( "19" ) );
        var stephanus = new ReferenceLocator( Stephanus.Id, Label( "514", "a" ) );
        var ( library, id ) = ReferenceCorrespondences.ConfirmParallel( LocatorSystems(), a19, stephanus );
        ReferenceWitness[] witnesses = [ ReferenceWitness.Text( BookSide.Revision, revision ) ];

        var fromKant = ReferenceComparisons.Compare( library, a19, witnesses, ct: TestContext.Current.CancellationToken );
        var fromPlato = ReferenceComparisons.Compare( library, stephanus, witnesses, ct: TestContext.Current.CancellationToken );
        Assert.All( [ fromKant, fromPlato ],
            comparison =>
        {
            Assert.Single( comparison.Equivalents );
            Assert.Equal( id, Assert.Single( comparison.Parallels ).Id );
            Assert.Empty( comparison.OneToMany );
        } );
    }

    // Issue #686 ("cross-work correspondences where specified", runner decision of 2026-12-18: a parallel is its own relation, recorded
    // only on an explicit confirmation and listed apart): the edition comparison workbench records a parallel when the confirmed target
    // belongs to another work, lists it apart from the compared locator's equivalents and removes it, each as one Undo step.
    [ Fact( DisplayName = "The edition comparison records a parallel for a locator of another work, lists it apart from the equivalents and removes it, each as one step" ) ]
    public async Task ParallelWorkbench()
    {
        const string basis = "Kant's reading of the Republic";
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        session.ChangeReferences( session.Project.References, LocatorSystems() );
        var workbench = new EditionComparisonWorkbench( session, null );
        var a19 = new ReferenceLocator( KantA.Id, Label( "19" ) );
        var history = session.HistoryCount;
        Assert.True( workbench.IsParallel( a19, Stephanus.Id ) );
        Assert.False( workbench.IsParallel( a19, KantB.Id ) );
        Assert.False( workbench.IsParallel( a19, null ) );

        Assert.Equal( Text( ReferenceUiText.EditionComparisonParallelStatus, "A19", "514a" ), workbench.Confirm( a19, Stephanus.Id, " 514a ", basis ) );
        var parallel = Assert.Single( workbench.Library.Correspondences, correspondence => correspondence.Relation is ReferenceRelation.Parallel );
        Assert.Equal( basis, parallel.Provenance.Evidence );
        Assert.Equal( history + 1, session.HistoryCount );

        var ( rows, _ ) = await workbench.CompareAsync( "A19", KantA.Id, workbench.Available, ct: TestContext.Current.CancellationToken );
        Assert.DoesNotContain( rows, row => row.Equivalent.Locator.Scheme == Stephanus.Id );
        var listed = Assert.Single( workbench.Parallels( rows ) );
        Assert.Equal( parallel, listed.Parallel );
        Assert.Equal( Text( ReferenceUiText.EditionComparisonParallelRow, Text( ReferenceUiText.EditionComparisonLocator, "514a", Stephanus.Name ), "A19", "Πολιτεία", basis ), listed.Text );

        Assert.Equal( Text( ReferenceUiText.EditionComparisonParallelRemovedStatus, "A19", "514a" ), workbench.Remove( parallel ) );
        Assert.DoesNotContain( workbench.Library.Correspondences, correspondence => correspondence.Relation is not null );
        Assert.Equal( history + 2, session.HistoryCount );
        return;

        static string Text( string template, params object[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, arguments );
    }

    // Persistence: the relation is written in version 4 and reopens unchanged, and a version 3 entry that states it is refused rather
    // than adopted (reference-coordinates.md "Persistence").
    [ Fact( DisplayName = "A parallel survives save and reopen in version 4, and an earlier entry that states its relation is refused" ) ]
    public async Task ParallelPersistence()
    {
        var ( library, _ ) = ReferenceCorrespondences.ConfirmParallel( LocatorSystems(), new( KantA.Id, Label( "19" ) ), new( Stephanus.Id, Label( "514", "a" ) ) );
        var directory = Directory.CreateTempSubdirectory( "bookproof-parallel-" ).FullName;
        try
        {
            var ( _, path, json ) = await SavedLocatorEntry( library, directory, "parallel" );
            using var written = JsonDocument.Parse( json );
            Assert.Equal( "Parallel", written.RootElement.GetProperty( "correspondences" )[ 0 ].GetProperty( "relation" ).GetString() );
            await RefusedReferenceEntries( path,
                json,
                [ ( json.Replace( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", $"\"schemaVersion\": {ReferenceSystemLibrary.CorrespondenceVersion}", StringComparison.Ordinal ),
                    ReferencesErrors.InvalidReferenceSystems ) ] );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }
}
