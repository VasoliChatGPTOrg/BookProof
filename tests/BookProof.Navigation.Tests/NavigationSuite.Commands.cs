using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Navigation.Tests;

internal sealed partial class NavigationSuite
{
    private async Task CommandBindings( IServiceScopeFactory factory )
    {
        string[] ids = [ "find", "find-run", "find-next", "find-previous", "find-selected", "replace", "replace-all", "undo-replacement" ];
        List<string> calls = [];
        FindSession? active = null;
        FindSession? replacementOwner = null;
        Action? undo = null;
        var language = "first";
        FindCommands commands = new( () => active, key => language + "/" + key );

        // #684. A read-only workspace can bind all navigation commands without an editor.
        await Test( "Find without editing omits replacement and undo handlers",
            () =>
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            var readOnly = commands.Register( router, () => Record( "focus" ), () => Record( "run" ), _ => Record( "move" ), () => Record( "selected" ) );
            Check( readOnly.SequenceEqual( ids.Take( 5 ) ) );
            Check( !ids.Skip( 5 ).Any( router.HasHandler ) );
            Check( router.ContentChangeCommands.IsEmpty );
            return Task.CompletedTask;
        } );

        // #646, #471 and #632. Panel commands are exact bindings. A collision on the final ID must roll back the group.
        await Test( "Find rejects an incomplete or conflicting group and never consumes neighboring commands",
            () =>
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            router.Register( FindCommands.Undo, () => Record( "existing" ) );
            Check( Throws<InvalidOperationException>( () => Bind( router ) ) );
            Check( router.HasHandler( FindCommands.Undo ) && router.ContentChangeCommands.IsEmpty );
            Check( !ids.SkipLast( 1 ).Any( router.HasHandler ) );
            Check( Throws<InvalidOperationException>( () => router.VerifyHandlers( ids, [] ) ) );
            return Task.CompletedTask;
        } );

        // #646 and #159 (44c49c41). Forward navigation direction and preview scope without bypassing the active view.
        await Test( "The shared router controls Find navigation, both previews and the current view's Undo",
            async () =>
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            Check( Bind( router ).SequenceEqual( ids ) );
            router.VerifyHandlers( ids, [] );
            Check( router.ContentChangeCommands.SequenceEqual( [ FindCommands.Undo ] ) );
            Check( !router.HasHandler( "find-other" ) && !router.HasHandler( "replace-all-proof" ) );
            foreach ( var id in ids )
            {
                Check( await router.ExecuteAsync( id ) == "first/FindNotIncluded" );
            }
            Check( calls.Count == 0 );

            var session = await OpenRevisionAsync();
            using var first = OpenView( factory, session, out var owner );
            using var second = OpenView( factory, session, out var peer );
            active = owner;
            foreach ( var id in ids.SkipLast( 1 ) )
            {
                Check( await router.ExecuteAsync( id ) is null );
            }
            Check( calls.SequenceEqual( [ "focus", "run", "forward", "back", "selected", "one", "all" ] ) );
            calls.Clear();
            var batch = session.PreviewReplacement( Snapshot( session, "judgement" ).Result.Matches, "verdict" );
            var inverse = session.ApplyReplacement( batch );
            replacementOwner = owner;
            undo = () => session.ApplyReplacement( inverse );
            Check( router.Unavailable( FindCommands.Undo ) is null );
            active = peer;
            language = "second";
            Check( await router.ExecuteAsync( FindCommands.Undo ) == "second/NoReplacementToUndo" );
            Check( undo is not null && session.HasDrafts && calls.Count == 0 );
            active = owner;
            Check( await router.ExecuteAsync( FindCommands.Undo ) is null );
            Check( !session.HasDrafts && undo is null && calls.SequenceEqual( [ "refresh" ] ) );
            Check( await router.ExecuteAsync( FindCommands.Undo ) == "second/NoReplacementToUndo" && calls.Count == 1 );
        } );
        return;

        ImmutableArray<string> Bind( CommandRegistry<ICommandDeclaration> router ) => commands.Register( router,
            () => Record( "focus" ),
            () => Record( "run" ),
            step => Record( step switch
            {
                1 => "forward",
                - 1 => "back",
                _ => "invalid"
            } ),
            () => Record( "selected" ),
            new( all => Record( all ? "all" : "one" ), () => undo is not null && active == replacementOwner, Undo, () => Record( "refresh" ) ) );

        bool Undo()
        {
            if ( undo is null || active != replacementOwner )
                return false;
            undo();
            undo = null;
            return true;
        }

        Task Record( string name )
        {
            calls.Add( name );
            return Task.CompletedTask;
        }
    }
}
