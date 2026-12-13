using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Modules.Tests;

internal static partial class ModuleChecks
{
    private sealed class SessionProbe( Action? activate = null, Action? changed = null ) : ISessionParticipant<object>
    {
        internal object? Session { get; private set; }
        internal int Changes { get; private set; }
        internal int Disposals { get; private set; }

        public void Activate( object session )
        {
            Session = session;
            activate?.Invoke();
        }

        public void OnChanged()
        {
            Changes ++;
            changed?.Invoke();
        }

        public void Dispose() => Disposals ++;
    }

    private static void SessionChecks( Action<string, Action> test )
    {
        // #648: a singleton bound to two documents delivered the first document's change to the second.
        // Check the final registrations, including host overrides, and keep the refusal localized.
        test( "Document participants require a scoped registration before any view opens",
            () =>
            {
                ( string Culture, string Message )[] diagnostics =
                [
                    ( "en", "Register each participant for 'Object' with a separate scope per document view." ),
                    ( "sr-Latn-RS", "Za svakog učesnika sesije „Object“ registrujte posebnu instancu po prikazu dokumenta." ),
                    ( "sr-Cyrl-RS", "За сваког учесника сесије „Object“ региструјте посебну инстанцу по приказу документа." )
                ];
                foreach ( var ( culture, message ) in diagnostics )
                {
                    InLanguage( culture,
                        () =>
                    {
                        var module = new TestModule( new( new( "probe" ) ), services =>
                            services.AddSingleton<ISessionParticipant<object>, SessionProbe>() );
                        Check( Throws<InvalidOperationException>( () => ModuleComposition.Build( new ServiceCollection(), [ module ] ), message ) );
                        Check( Throws<InvalidOperationException>( () => ModuleComposition.Build( new ServiceCollection(), [],
                            services => services.AddTransient<ISessionParticipant<object>, SessionProbe>() ), message ) );
                    } );
                }
            } );

        // #648: the language successor adopts the very same session. Closing the predecessor must
        // neither dispose the new contribution nor deliver its own queued work to the new view.
        test( "Two views of the same document own independent module participants",
            () =>
            {
                var module = new TestModule( new( new( "probe" ) ), services =>
                    services.AddScoped<ISessionParticipant<object>, SessionProbe>() );
                using var workspace = ModuleComposition.Build( new ServiceCollection(), [ module ] );
                var factory = workspace.GetRequiredService<IServiceScopeFactory>();
                var session = new object();
                using var first = new SessionScope<object>( factory, session );
                using var next = new SessionScope<object>( factory, session );
                var old = first.Find<SessionProbe>()!;
                var current = next.Find<SessionProbe>()!;
                Check( ReferenceEquals( old.Session, session ) && ReferenceEquals( current.Session, session ) );
                first.OnChanged();
                first.Dispose();
                first.Dispose();
                first.OnChanged();
                Check( old is { Changes: 1, Disposals: 1 } && first.Find<SessionProbe>() is null );
                Check( current is { Changes: 0, Disposals: 0 } );
                next.OnChanged();
                next.Dispose();
                Check( current is { Changes: 1, Disposals: 1 } );
            } );

        // #648 (c30f79b4). When a participant edits the document during delivery, the remaining
        // participants already saw the new state in the nested call. Never replay that state.
        test( "A nested edit supersedes the interrupted delivery only",
            () =>
            {
                var version = 1;
                List<int> observed = [];
                SessionScope<object>? view = null;
                var editor = new SessionProbe( changed: () =>
                {
                    if ( version != 1 )
                        return;
                    version = 2;
                    view!.OnChanged();
                } );
                var services = new ServiceCollection();
                services.AddScoped<ISessionParticipant<object>>( _ => editor );
                services.AddScoped<ISessionParticipant<object>>( _ => new SessionProbe( changed: () => observed.Add( version ) ) );
                using var workspace = ModuleComposition.Build( services, [] );
                using var scope = new SessionScope<object>( workspace.GetRequiredService<IServiceScopeFactory>(), new object() );
                view = scope;
                scope.OnChanged();
                version = 3;
                scope.OnChanged();
                Check( editor.Changes == 3 );
                Check( observed.SequenceEqual( [ 2, 3 ] ) );
            } );

        // #648: a disabled package contributes neither activation work nor a cleanup requirement.
        test( "A workspace without document participants can still open and refresh a session",
            () =>
            {
                using var workspace = ModuleComposition.Build( new ServiceCollection(), [] );
                using var scope = new SessionScope<object>( workspace.GetRequiredService<IServiceScopeFactory>(), new object() );
                scope.OnChanged();
                Check( scope.Find<SessionProbe>() is null );
            } );

        // #648: roll back the entire document scope on activation failure, leaving the workspace usable.
        test( "Participant activation failure releases all registrations and permits a new document",
            () =>
            {
                var fail = true;
                var first = new SessionProbe();
                var second = new SessionProbe( () => throw new InvalidOperationException( "activation" ) );
                var services = new ServiceCollection();
                services.AddScoped<ISessionParticipant<object>>( _ => fail ? first : new SessionProbe() );
                services.AddScoped<ISessionParticipant<object>>( _ => fail ? second : new SessionProbe() );
                using var workspace = ModuleComposition.Build( services, [] );
                var factory = workspace.GetRequiredService<IServiceScopeFactory>();
                Check( Throws<InvalidOperationException>( () => new SessionScope<object>( factory, new object() ).Dispose(), "activation" ) );
                Check( first.Disposals == 1 && second.Disposals == 1 );
                fail = false;
                using var retry = new SessionScope<object>( factory, new object() );
                retry.OnChanged();
                Check( first.Changes == 0 && second.Changes == 0 );
            } );
    }
}
