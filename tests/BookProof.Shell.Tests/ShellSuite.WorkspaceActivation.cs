using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon.Workspaces;
using Vipl.BookProof.Shell.Docking;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    /// <summary>The activation of workspaces over a session whose window only records what it is asked to do.</summary>
    private sealed class ActivationCase : IDisposable
    {
        private readonly SessionScope<EditingSession> _scope;
        private ShellSession? _view;

        internal ActivationCase( IServiceScopeFactory factory )
        {
            _scope = new( factory, Session );
            _view = _scope.Find<ShellSession>();
            Layouts = new( () => Session,
                Prepare,
                () => new(),
                ( kind, _ ) => Record( "apply " + kind ),
                () => Actions.Add( "panes" ),
                kind => kind.ToString(),
                key => key );
            Activation = new( () => _view,
                () => Task.FromResult( true ),
                Layouts,
                () => StudioRibbonTab.Home,
                Change,
                editor => Record( editor.ToString() ),
                tab => Actions.Add( tab.ToString() ),
                Record,
                () => Actions.Add( "refresh" ),
                _ => Actions.Add( "custom" ) );
            return;

            static void Prepare()
            {
            }
        }

        internal EditingSession Session { get; } = new();

        internal LayoutController Layouts { get; }

        internal WorkspaceActivation Activation { get; }

        internal List<string> Actions { get; } = [];

        /// <summary>Lets the window switch to another session while it changes the layout.</summary>
        internal bool Retires { get; set; }

        /// <summary>What a step asked the window to do.</summary>
        internal async Task<string[]> DuringAsync( Func<Task> step )
        {
            Actions.Clear();
            await step();
            return [ .. Actions ];
        }

        private Task Change( string id )
        {
            if ( Retires )
            {
                _view = null;
            }
            return Record( id );
        }

        private Task Record( string action )
        {
            Actions.Add( action );
            return Task.CompletedTask;
        }

        public void Dispose() => _scope.Dispose();
    }

    // #643. A layout command may finish after the document window has switched to another session.
    [ AvaloniaFact ]
    public async Task RetiredWorkspaceCannotRedirectEditorOrToolFocus()
    {
        using ActivationCase window = new( Factory );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        window.Activation.Register( router, () => null, _ => "hidden" );
        Assert.Equal( "hidden", await router.ExecuteAsync( "layout-proofreading" ) );
        Assert.Empty( window.Actions );
        Assert.Equal( [ "layout-edit", "Design", "Epub", WorkspaceDockingState.ValidationPane, "refresh" ], await window.DuringAsync( () => router.ExecuteAsync( "layout-validation" ) ) );
        Assert.Equal( EditingArrangement.Validation, window.Session.Workspace.EditingArrangement );

        window.Retires = true;
        Assert.Equal( [ "layout-edit" ], await window.DuringAsync( () => router.ExecuteAsync( "layout-source" ) ) );
        Assert.Equal( EditingArrangement.Validation, window.Session.Workspace.EditingArrangement );
    }

    // #467 and #421: the approved mock-up shows a workspace with its own panes beside the text. They belong to its default layout, so the first
    // visit and a reset open them. Every other visit restores what the reader left (#412).
    [ AvaloniaFact( DisplayName = "A workspace opens its panes on the first visit and after a reset, and a later visit keeps what the reader left" ) ]
    public async Task FirstVisitOpensPanes()
    {
        using ActivationCase window = new( Factory );
        window.Session.SetBook( BookSide.Revision, await BookAsync() );
        var references = EditLayout with
        {
            Kind = WorkspaceKind.References,
            Panes = [ "notes" ]
        };
        Assert.Equal( [ "custom", "layout-edit", "Design", "refresh", "panes", "Home" ], await window.DuringAsync( () => window.Activation.SwitchAsync( WorkspaceKind.Edit, references ) ) );
        Assert.Equal( [ "custom", "apply Edit", "Home" ], await window.DuringAsync( () => window.Activation.SwitchAsync( WorkspaceKind.References, EditLayout ) ) );
        Assert.Equal( [ "custom", "apply Edit", "Home" ], await window.DuringAsync( () => window.Activation.SwitchAsync( WorkspaceKind.Edit, references ) ) );
        Assert.Equal( [ "apply Edit", "panes" ], await window.DuringAsync( () => window.Layouts.ChangeAsync( LayoutCommands.Reset ) ) );
        Assert.Equal( [ "apply Edit" ], await window.DuringAsync( () => window.Layouts.ChangeAsync( WorkspaceLayoutChoice.Edit ) ) );

        window.Retires = true;
        Assert.Equal( [ "custom", "layout-edit" ], await window.DuringAsync( () => window.Activation.SwitchAsync( WorkspaceKind.References, references with
        {
            Kind = WorkspaceKind.Styles
        } ) ) );
    }
}
