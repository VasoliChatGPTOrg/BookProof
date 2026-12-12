using System.Collections.Immutable;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Modules;

public static class ModuleComposition
{
    /// <summary>Validates the enabled module graph and orders its registrations before touching the container.</summary>
    public static ImmutableArray<IBookProofModule> Order( IEnumerable<IBookProofModule> modules, IReadOnlySet<ModuleId>? disabled = null )
    {
        var all = new Dictionary<ModuleId, ( IBookProofModule Module, ModuleDescriptor Descriptor )>();
        foreach ( var module in modules )
        {
            var descriptor = module.Descriptor;
            var id = descriptor.Id;
            if ( string.IsNullOrWhiteSpace( id.Value ) )
            {
                throw new InvalidOperationException( ModuleText.ModuleIdRequired );
            }
            if ( !all.TryAdd( id, ( module, descriptor ) ) )
            {
                throw InvalidDescriptor( ModuleText.ModuleIdDuplicate, id.Value );
            }
        }

        var enabled = all.Where( entry => disabled?.Contains( entry.Key ) != true ).ToDictionary();
        var completed = new HashSet<ModuleId>();
        var visiting = new Dictionary<ModuleId, int>();
        var path = new List<ModuleId>();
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
            if ( visiting.TryGetValue( id, out var cycleStart ) )
            {
                var cycle = path.Skip( cycleStart ).Select( dependency => dependency.Value ).Append( id.Value );
                throw InvalidDescriptor( ModuleText.ModuleDependencyCycle, string.Join( " -> ", cycle ) );
            }
            visiting.Add( id, path.Count );
            path.Add( id );
            var ( module, descriptor ) = enabled[ id ];
            var required = descriptor.Required.IsDefault ? ImmutableArray<ModuleId>.Empty : descriptor.Required;
            var optional = descriptor.Optional.IsDefault ? ImmutableArray<ModuleId>.Empty : descriptor.Optional;
            if ( !DistinctNames( required.Concat( optional ).Select( dependency => dependency.Value ) ) )
            {
                throw InvalidDescriptor( ModuleText.ModuleDependencyIdInvalid, id.Value );
            }
            if ( !descriptor.Capabilities.IsDefault && !DistinctNames( descriptor.Capabilities.Select( capability => capability.Value ) ) )
            {
                throw InvalidDescriptor( ModuleText.ModuleCapabilityIdInvalid, id.Value );
            }

            foreach ( var dependency in required.Concat( optional.Where( enabled.ContainsKey ) ).OrderBy( dependency => dependency.Value, StringComparer.Ordinal ) )
            {
                if ( !enabled.ContainsKey( dependency ) )
                {
                    var message = all.ContainsKey( dependency ) ? ModuleText.ModuleDependencyDisabled : ModuleText.ModuleDependencyMissing;
                    throw InvalidDescriptor( message, id.Value, dependency.Value );
                }

                Visit( dependency );
            }

            visiting.Remove( id );
            path.RemoveAt( path.Count - 1 );
            completed.Add( id );
            ordered.Add( module );
        }
    }

    private static InvalidOperationException InvalidDescriptor( string template, params object?[] arguments ) =>
        new( string.Format( CultureInfo.CurrentCulture, template, arguments ) );

    private static bool DistinctNames( IEnumerable<string> names )
    {
        var seen = new HashSet<string>( StringComparer.Ordinal );
        return names.All( name => !string.IsNullOrWhiteSpace( name ) && seen.Add( name ) );
    }

    /// <summary>
    /// Builds a workspace from the supplied base registrations and starts its DI-owned module services. The base registrations
    /// can be reused for another workspace or a retry. The caller owns the resulting container.
    /// </summary>
    public static ServiceProvider Build( IServiceCollection services, IEnumerable<IBookProofModule> modules,
        Action<IServiceCollection>? configure = null, IReadOnlySet<ModuleId>? disabled = null )
    {
        var ordered = Order( modules, disabled );
        IServiceCollection workspace = new ServiceCollection();
        foreach ( var service in services )
        {
            workspace.Add( service );
        }
        foreach ( var module in ordered )
        {
            module.Register( workspace );
        }
        configure?.Invoke( workspace );
        var provider = workspace.BuildServiceProvider( new ServiceProviderOptions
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
        catch ( Exception startupFailure )
        {
            try
            {
                provider.Dispose();
            }
            catch ( Exception disposalFailure )
            {
                throw new AggregateException( startupFailure, disposalFailure );
            }
            throw;
        }
    }
}
