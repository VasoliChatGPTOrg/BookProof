using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Modules;

/// <summary>One provider's execution and optional refusal for a captured document. Delayed edits check isCurrent before committing.</summary>
public sealed record DocumentAction<TContext, TInput>( Func<TContext, TInput, Func<bool>, Task> Run,
    Func<TContext, string?>? Unavailable = null ) where TContext : class;

/// <summary>
/// Routes one operation by the focused document's capability. A context must include the session, document and
/// relevant selection identity. A missing document never uses the fallback. A provider's refusal is final.
/// </summary>
public sealed class DocumentCommand<TContext, TInput>( Func<TContext?> focused, Func<TContext, ModuleCapability> capability,
    Func<string> unsupported, DocumentAction<TContext, TInput>? fallback = null ) where TContext : class
{
    private readonly Dictionary<ModuleCapability, DocumentAction<TContext, TInput>> _handlers = [];

    public void Register( ModuleCapability key, DocumentAction<TContext, TInput> handler )
    {
        if ( string.IsNullOrWhiteSpace( key.Value ) )
        {
            throw new InvalidOperationException( ModuleText.DocumentCapabilityRequired );
        }
        if ( !_handlers.TryAdd( key, handler ) )
        {
            throw ModuleText.Invalid( ModuleText.DuplicateDocumentHandler, key.Value );
        }
    }

    public string? Unavailable()
    {
        var context = focused();
        return context is not null && Resolve( context ) is { } handler ? handler.Unavailable?.Invoke( context ) : unsupported();
    }

    /// <summary>Recaptures focus at execution, even if the same control checked availability earlier.</summary>
    public Task ExecuteAsync( TInput input )
    {
        var context = focused();
        if ( context is null || Resolve( context ) is not { } handler || handler.Unavailable?.Invoke( context ) is not null )
            return Task.CompletedTask;
        return handler.Run( context, input, () => Equals( context, focused() ) );
    }

    private DocumentAction<TContext, TInput>? Resolve( TContext context ) => _handlers.TryGetValue( capability( context ), out var handler ) ? handler : fallback;
}
