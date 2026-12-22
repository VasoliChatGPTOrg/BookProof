using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Notes;
using Vipl.BookProof.Notes.Localization;
using Vipl.BookProof.RichContent.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite
{
    // #646, #471 and #632. RichContent owns the six note and index handlers. Renumbering depends on the revision only,
    // writing depends on the content position, and removal first needs the caret in a footnote (ribbon-v8.2 Footnote tab).
    [ Fact( DisplayName = "Note and index commands separate the revision, the content position and the footnote context" ) ]
    public async Task ApparatusCommandTargets()
    {
        string? revision = null;
        string? editing = null;
        var footnote = "outside a footnote";
        ApparatusCommands commands = new( () => revision, () => editing, () => footnote );
        var ( router, record, last ) = Recorder();
        ( string Id, string Target )[] writing = [ ( "insert-footnote", "footnote" ), ( "insert-endnote", "endnote" ), ( "insert-index-entry", "entry" ), ( "insert-index", "index" ) ];
        commands.Register( router, new( record( "footnote" ), record( "endnote" ), record( "remove" ), record( "renumber" ), record( "entry" ), record( "index" ) ) );
        Assert.True( await router.ExecuteAsync( "footnote-remove" ) == footnote && last() is null );
        editing = "read-only";
        Assert.True( writing.All( command => router.Unavailable( command.Id ) == editing ) );
        Assert.True( router.Unavailable( "footnote-remove" ) == footnote );
        Assert.True( await router.ExecuteAsync( "footnote-renumber" ) is null && last() == "renumber" );
        footnote = null;
        Assert.True( router.Unavailable( "footnote-remove" ) == editing );
        revision = "no revision";
        Assert.True( router.Unavailable( "footnote-renumber" ) == revision );
        editing = null;
        foreach ( var ( id, target ) in writing )
        {
            Assert.True( await router.ExecuteAsync( id ) is null && last() == target );
        }

        Assert.True( await router.ExecuteAsync( "footnote-remove" ) is null && last() == "remove" );
    }

    // #340 (95955eae4) and #581. The preview reads the committed revision. A book without numbered notes asks nothing, an answer for another
    // revision or another session is refused, and the accepted numbers are one Undo step.
    [ Fact( DisplayName = "Renumbering asks with the proposed labels, commits them once and refuses an answer for a changed book" ) ]
    public async Task RenumbersAfterReview()
    {
        var refreshed = 0;
        var active = true;
        var ( plain, _ ) = await OpenChapterAsync( "<p>No notes</p>" );
        Assert.Equal( NotesErrors.NoNumberedFootnotes, await ApparatusEdits.RenumberAsync( plain, () => true, _ => throw new InvalidOperationException(), Refresh ) );

        var ( session, _ ) = await OpenChapterAsync( "<p xmlns:epub='http://www.idpf.org/2007/ops'>A<a id='r1' epub:type='noteref' href='#n1'>4</a></p>"
            + "<aside xmlns:epub='http://www.idpf.org/2007/ops' id='n1' epub:type='footnote'><p>One</p><a epub:type='backlink' href='#r1'>4</a></aside>" );
        var source = session.Project.After!.GetDocumentSource( Chapter );
        Assert.Null( await Renumber( _ => null ) );
        Assert.Equal( RichContentText.FootnoteEditContextChanged, await Renumber( _ =>
        {
            active = false;
            return [];
        } ) );
        active = true;
        Assert.Equal( RichContentText.FootnoteEditContextChanged, await Renumber( _ =>
        {
            session.Touch();
            return [];
        } ) );
        Assert.True( refreshed == 0 && !session.CanUndo );

        FootnoteNumberingPreview? asked = null;
        Assert.Equal( ControlsText.Format( RichContentText.FootnotesRenumbered, 1 ), await Renumber( preview =>
        {
            asked = preview;
            return [];
        } ) );
        Assert.True( asked is { Changed: 1, Labels: [ { Current: "4", Proposed: "1" } ] } );
        Assert.Equal( source.Replace( ">4</a>", ">1</a>", StringComparison.Ordinal ), session.Project.After!.GetDocumentSource( Chapter ) );
        Assert.Equal( 1, refreshed );
        await CheckOnlyEditUndoneAsync( session, Chapter, source, TestContext.Current.CancellationToken );
        return;

        Task<string?> Renumber( Func<FootnoteNumberingPreview, ImmutableHashSet<string>?> answer ) =>
            ApparatusEdits.RenumberAsync( session, () => active, preview => Task.FromResult( answer( preview( ImmutableHashSet<string>.Empty ) ) ), Refresh );

        Task Refresh()
        {
            refreshed ++;
            return Task.CompletedTask;
        }
    }

    /// <summary>A router for handler tests with actions that record the name they were created with.</summary>
    private static ( CommandRegistry<ICommandDeclaration> Router, Func<string, Func<Task>> Record, Func<string?> Last ) Recorder()
    {
        string? action = null;
        return ( new( () => null, () => [] ), Record, () => action );
        Func<Task> Record( string id ) => () =>
        {
            action = id;
            return Task.CompletedTask;
        };
    }
}
