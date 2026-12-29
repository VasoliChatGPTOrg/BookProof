using System.Collections.Immutable;
using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Modules;

/// <summary>Stable identity and provider requirements, independent of the host's presentation and keyboard model.</summary>
public interface ICommandDeclaration
{
    string Id { get; }

    string? MissingHandlerReason { get; }

    ContentCommandScope? RequiredContentScope { get; }

    /// <summary>Recheck availability after the active book, draft or selection changes.</summary>
    bool RefreshOnContentChange => false;
}

/// <summary>Only a cancellation may run alongside an active command. A picker waits for a choice, so another command may start meanwhile.</summary>
public enum CommandExecutionMode
{
    Exclusive, Picker, Cancellation
}

/// <summary>Routes a workspace's commands on the host thread. IDs are fixed at startup and localized reasons are read live.</summary>
public class CommandRegistry<TDefinition> where TDefinition : ICommandDeclaration
{
    private sealed record Binding( Func<string, Task> Execute, Func<string, string?>? Unavailable, CommandExecutionMode Mode = CommandExecutionMode.Exclusive );

    private readonly Func<string?> _unavailable;
    private readonly Func<IReadOnlyList<TDefinition>> _definitions;
    private readonly HashSet<string> _catalogIds = new( StringComparer.Ordinal );
    private readonly HashSet<string> _optional = new( StringComparer.Ordinal );
    private readonly OrderedDictionary<string, Binding> _handlers = new( StringComparer.Ordinal );
    private readonly List<( string Prefix, Binding Binding )> _prefixes = [];

    protected IReadOnlyList<TDefinition> Definitions => _definitions();

    /// <summary>IDs to refresh in declaration and registration order, including absent optional commands.</summary>
    public ImmutableArray<string> ContentChangeCommands { get; private set; }

    public bool IsExecuting { get; private set; }
    public string? CurrentId { get; private set; }
    public Task LastExecution { get; private set; } = Task.CompletedTask;

    public CommandRegistry( Func<string?> unavailable, Func<IReadOnlyList<TDefinition>> definitions )
    {
        _unavailable = unavailable;
        _definitions = definitions;
        var content = ImmutableArray.CreateBuilder<string>();
        foreach ( var definition in Definitions )
        {
            if ( !_catalogIds.Add( CommandCatalog.RequireId( definition.Id ) ) )
            {
                throw ModuleText.Invalid( ModuleText.DuplicateCommand, definition.Id );
            }
            if ( definition.MissingHandlerReason is not null )
            {
                _optional.Add( definition.Id );
            }
            if ( definition.RefreshOnContentChange )
            {
                content.Add( definition.Id );
            }
        }
        ContentChangeCommands = content.ToImmutable();
    }

    /// <summary>Subscribe a feature's exact bindings to content changes, including actions outside the catalog.</summary>
    public void RegisterContentGroup( Action register )
    {
        var added = RegisterGroup( register );
        ContentChangeCommands = [ .. ContentChangeCommands.Union( added, StringComparer.Ordinal ) ];
    }

    /// <summary>
    /// Returns the exact IDs bound by one feature at startup, including actions outside the search catalog.
    /// The host can refresh those controls together without copying the feature's list of commands.
    /// Dynamic namespaces have no fixed controls and do not contribute an ID.
    /// Failed registration undoes the whole group's bindings, including nested content subscriptions.
    /// </summary>
    public ImmutableArray<string> RegisterGroup( Action register )
    {
        var handlerCount = _handlers.Count;
        var prefixCount = _prefixes.Count;
        var subscriptions = ContentChangeCommands;
        try
        {
            register();
            return [ .. _handlers.Keys.Skip( handlerCount ) ];
        }
        catch
        {
            while ( _handlers.Count > handlerCount )
            {
                _handlers.RemoveAt( _handlers.Count - 1 );
            }
            _prefixes.RemoveRange( prefixCount, _prefixes.Count - prefixCount );
            ContentChangeCommands = subscriptions;
            throw;
        }
    }

    public void Register( string id, Action action, Func<string?>? availability = null ) =>
        Register( [ id ], _ => action(), ForEveryId( availability ) );

    public void Register( string id, Func<Task> action, Func<string?>? availability = null ) =>
        Register( [ id ], _ => action(), ForEveryId( availability ) );

    public void Register( string id, Action action, CommandExecutionMode mode, Func<string?>? availability = null ) =>
        Register( id, () =>
        {
            action();
            return Task.CompletedTask;
        }, mode, availability );

    public void Register( string id, Func<Task> action, CommandExecutionMode mode, Func<string?>? availability = null ) =>
        Bind( [ id ], new( _ => action(), ForEveryId( availability ), mode ) );

    public void Register( string[] ids, Action<string> action, Func<string, string?>? availability = null ) => Register( ids, id =>
    {
        action( id );
        return Task.CompletedTask;
    }, availability );

    public void Register( string[] ids, Func<string, Task> action, Func<string, string?>? availability = null ) =>
        Bind( ids, new( action, availability ) );

    private void Bind( string[] ids, Binding binding )
    {
        var seen = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var id in ids )
        {
            CommandCatalog.RequireId( id );
            if ( _handlers.ContainsKey( id ) || !seen.Add( id ) )
            {
                throw ModuleText.Invalid( ModuleText.DuplicateCommand, id );
            }
        }

        foreach ( var id in ids )
        {
            _handlers.Add( id, binding );
        }
    }

    /// <summary>Dynamic item namespaces must be disjoint so registration order never changes the selected handler.</summary>
    public void RegisterPrefix( string prefix, Func<string, Task> action, Func<string?>? availability = null )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace( prefix );
        var conflict = _prefixes.FindIndex( item => prefix.StartsWith( item.Prefix, StringComparison.Ordinal ) ||
            item.Prefix.StartsWith( prefix, StringComparison.Ordinal ) );
        if ( conflict >= 0 )
        {
            throw ModuleText.Invalid( ModuleText.CommandPrefixesOverlap, prefix, _prefixes[ conflict ].Prefix );
        }
        _prefixes.Add( ( prefix, new( action, ForEveryId( availability ) ) ) );
    }

    private static Func<string, string?>? ForEveryId( Func<string?>? availability ) => availability is null ? null : _ => availability();

    private Binding? Resolve( string id )
    {
        if ( _handlers.TryGetValue( id, out var exact ) || _catalogIds.Contains( id ) )
            return exact;
        foreach ( var ( prefix, binding ) in _prefixes )
        {
            if ( id.StartsWith( prefix, StringComparison.Ordinal ) && !id.AsSpan( prefix.Length ).IsWhiteSpace() )
                return binding;
        }
        return null;
    }

    /// <summary>Saved workspaces may place a declared command even when its optional handler is absent.</summary>
    public bool IsKnown( string id ) => _catalogIds.Contains( id ) || HasHandler( id );

    public bool HasHandler( string id ) => Resolve( id ) is not null;

    /// <summary>Checks required registrations and placed IDs, including dynamic items and explicitly pending placements.</summary>
    public void VerifyHandlers( IReadOnlyCollection<string> placements, IReadOnlyCollection<string> pending )
    {
        // A prefix may supply a dynamic placement, but cannot satisfy a catalog declaration (#632).
        var missing = Definitions
            .Select( definition => definition.Id )
            .Where( id => !_optional.Contains( id ) && !_handlers.ContainsKey( id ) )
            .Concat( placements.Except( pending ).Where( id => !_optional.Contains( id ) && !HasHandler( id ) ) )
            .Distinct( StringComparer.Ordinal )
            .ToArray();
        if ( missing.Length > 0 )
        {
            throw ModuleText.Invalid( ModuleText.CommandsLackHandlers, string.Join( ", ", missing ) );
        }

        var stale = pending.Where( id => HasHandler( id ) || !placements.Contains( id ) ).ToArray();
        if ( stale.Length > 0 )
        {
            throw ModuleText.Invalid( ModuleText.PendingCommandPlacementsAreStale, string.Join( ", ", stale ) );
        }
    }

    public string? Unavailable( string id ) => Unavailable( id, Resolve( id ) );

    private string? Unavailable( string id, Binding? binding )
    {
        if ( _unavailable() is { } reason )
            return reason;
        if ( binding is not null )
            return binding.Unavailable?.Invoke( id );
        return _optional.Contains( id ) ? Definitions.First( definition => definition.Id == id ).MissingHandlerReason : null;
    }

    public Task<string?> ExecuteAsync( string id )
    {
        var binding = Resolve( id );
        if ( IsExecuting && binding?.Mode != CommandExecutionMode.Cancellation )
            return Task.FromResult<string?>( null );
        // Never replace the operation that a cancel button interrupts or that a picker starts.
        if ( IsExecuting || binding?.Mode == CommandExecutionMode.Picker )
            return RunAsync( id, binding, false );
        var task = RunAsync( id, binding, true );
        LastExecution = task;
        return task;
    }

    private async Task<string?> RunAsync( string id, Binding? binding, bool exclusive )
    {
        if ( Unavailable( id, binding ) is { } reason )
            return reason;
        if ( binding is null )
            return null;
        if ( !exclusive )
        {
            await binding.Execute( id );
            return null;
        }
        IsExecuting = true;
        CurrentId = id;
        try
        {
            await binding.Execute( id );
            return null;
        }
        finally
        {
            IsExecuting = false;
            CurrentId = null;
        }
    }
}
