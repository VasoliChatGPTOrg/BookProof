using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
    public sealed class CommandTests
    {
        private static readonly string[] Ids = [ "find", "find-run", "find-next", "find-previous", "find-selected", "replace", "replace-all", "undo-replacement" ];
        private readonly List<string> _calls = [];
        private FindSession? _active;
        private FindSession? _replacementOwner;
        private Action? _undo;
        private string _language = "first";
        private readonly FindCommands _commands;

        public CommandTests()
        {
            _commands = new( () => _active, key => _language + "/" + key );
        }

        // #684. A read-only workspace can bind all navigation commands without an editor.
        [ Fact( DisplayName = "Find without editing omits replacement and undo handlers" ) ]
        public void BindsReadOnlyFind()
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            var readOnly = _commands.Register( router, () => Record( "focus" ), () => Record( "run" ), _ => Record( "move" ), () => Record( "selected" ) );
            Assert.True( readOnly.SequenceEqual( Ids.Take( 5 ) ) );
            Assert.True( !Ids.Skip( 5 ).Any( router.HasHandler ) );
            Assert.True( router.ContentChangeCommands.IsEmpty );
        }

        // #646, #471 and #632. Panel commands are exact bindings. A collision on the final ID must roll back the group.
        [ Fact( DisplayName = "Find rejects an incomplete or conflicting group and never consumes neighboring commands" ) ]
        public void RejectsCommandCollisions()
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            router.Register( FindCommands.Undo, () => Record( "existing" ) );
            Assert.True( Throws<InvalidOperationException>( () => Bind( router ) ) );
            Assert.True( router.HasHandler( FindCommands.Undo ) && router.ContentChangeCommands.IsEmpty );
            Assert.True( !Ids.SkipLast( 1 ).Any( router.HasHandler ) );
            Assert.True( Throws<InvalidOperationException>( () => router.VerifyHandlers( Ids, [] ) ) );
        }

        // #646 and #159 (44c49c41). Forward navigation direction and preview scope without bypassing the active view.
        [ Fact( DisplayName = "The shared router controls Find navigation, both previews and the current view's Undo" ) ]
        public async Task RoutesFindAndUndo()
        {
            await using var host = NavigationHost();
            var factory = host.GetRequiredService<IServiceScopeFactory>();
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            Assert.True( Bind( router ).SequenceEqual( Ids ) );
            router.VerifyHandlers( Ids, [] );
            Assert.True( router.ContentChangeCommands.SequenceEqual( [ FindCommands.Undo ] ) );
            Assert.True( !router.HasHandler( "find-other" ) && !router.HasHandler( "replace-all-proof" ) );
            foreach ( var id in Ids )
            {
                Assert.True( await router.ExecuteAsync( id ) == "first/FindNotIncluded" );
            }

            Assert.True( _calls.Count == 0 );
            var session = await OpenRevisionAsync();
            using var first = OpenView( factory, session, out var owner );
            using var second = OpenView( factory, session, out var peer );
            _active = owner;
            foreach ( var id in Ids.SkipLast( 1 ) )
            {
                Assert.True( await router.ExecuteAsync( id ) is null );
            }

            Assert.True( _calls.SequenceEqual( [ "focus", "run", "forward", "back", "selected", "one", "all" ] ) );
            _calls.Clear();
            var batch = session.PreviewReplacement( Snapshot( session, "judgement" ).Result.Matches, "verdict" );
            var inverse = session.ApplyReplacement( batch );
            _replacementOwner = owner;
            _undo = () => session.ApplyReplacement( inverse );
            Assert.True( router.Unavailable( FindCommands.Undo ) is null );
            _active = peer;
            _language = "second";
            Assert.True( await router.ExecuteAsync( FindCommands.Undo ) == "second/NoReplacementToUndo" );
            Assert.True( _undo is not null && session.HasDrafts && _calls.Count == 0 );
            _active = owner;
            Assert.True( await router.ExecuteAsync( FindCommands.Undo ) is null );
            Assert.True( !session.HasDrafts && _undo is null && _calls.SequenceEqual( [ "refresh" ] ) );
            Assert.True( await router.ExecuteAsync( FindCommands.Undo ) == "second/NoReplacementToUndo" && _calls.Count == 1 );
        }

        private ImmutableArray<string> Bind( CommandRegistry<ICommandDeclaration> router ) => _commands.Register( router,
            () => Record( "focus" ),
            () => Record( "run" ),
            step => Record( step switch
            {
                1 => "forward",
                - 1 => "back",
                _ => "invalid"
            } ),
            () => Record( "selected" ),
            new( all => Record( all ? "all" : "one" ), () => _undo is not null && _active == _replacementOwner, Undo, () => Record( "refresh" ) ) );

        private bool Undo()
        {
            if ( _undo is null || _active != _replacementOwner )
                return false;
            _undo();
            _undo = null;
            return true;
        }

        private Task Record( string name )
        {
            _calls.Add( name );
            return Task.CompletedTask;
        }
    }
}
