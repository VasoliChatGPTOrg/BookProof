using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Modules;

public static class ModuleComposition
{
    /// <summary>Validates the enabled module graph and orders its registrations before touching the container.</summary>
    public static ImmutableArray<IBookProofModule> Order( IEnumerable<IBookProofModule> modules, IReadOnlySet<ModuleId>? disabled = null )
    {
        var all = new Dictionary<ModuleId, IBookProofModule>();
        foreach ( var module in modules )
        {
            var id = module.Descriptor.Id;
            if ( string.IsNullOrWhiteSpace( id.Value ) )
            {
                throw new InvalidOperationException( "A module ID is required." );
            }
            if ( !all.TryAdd( id, module ) )
            {
                throw new InvalidOperationException( $"Module '{id.Value}' is registered twice." );
            }
        }

        var enabled = all.Where( entry => disabled?.Contains( entry.Key ) != true ).ToDictionary();
        var completed = new HashSet<ModuleId>();
        var visiting = new HashSet<ModuleId>();
        var ordered = ImmutableArray.CreateBuilder<IBookProofModule>();
        foreach ( var id in enabled.Keys.OrderBy( id => id.Value, StringComparer.Ordinal ) )
        {
            Visit( id );
        }

        return ordered.ToImmutable();

        void Visit( ModuleId id )
        {
            if ( completed.Contains( id ) )
                return;
            if ( !visiting.Add( id ) )
            {
                throw new InvalidOperationException( $"Module dependency cycle involving '{id.Value}'." );
            }
            var module = enabled[ id ];
            var required = module.Descriptor.Required.IsDefault ? ImmutableArray<ModuleId>.Empty : module.Descriptor.Required;
            var optional = module.Descriptor.Optional.IsDefault ? ImmutableArray<ModuleId>.Empty : module.Descriptor.Optional;
            foreach ( var dependency in required )
            {
                if ( !enabled.ContainsKey( dependency ) )
                {
                    throw new InvalidOperationException( $"Module '{id.Value}' requires missing or disabled module '{dependency.Value}'." );
                }
            }
            foreach ( var dependency in required.Concat( optional.Where( enabled.ContainsKey ) ).OrderBy( dependency => dependency.Value, StringComparer.Ordinal ) )
            {
                Visit( dependency );
            }

            visiting.Remove( id );
            completed.Add( id );
            ordered.Add( module );
        }
    }

    /// <summary>Registers modules and starts their DI-owned services. The caller owns the resulting workspace container.</summary>
    public static ServiceProvider Build( IServiceCollection services, IEnumerable<IBookProofModule> modules,
        Action<IServiceCollection>? configure = null, IReadOnlySet<ModuleId>? disabled = null )
    {
        foreach ( var module in Order( modules, disabled ) )
        {
            module.Register( services );
        }
        configure?.Invoke( services );
        var provider = services.BuildServiceProvider( new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        } );
        try
        {
            foreach ( var startup in provider.GetServices<IModuleStartup>() )
            {
                startup.Start();
            }
            return provider;
        }
        catch
        {
            provider.Dispose();
            throw;
        }
    }
}
