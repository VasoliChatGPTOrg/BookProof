using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Vipl.BookProof.Findings.Themes;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings;

/// <summary>One registry and one comparison and validation worker for each composed workspace.</summary>
public sealed class FindingsModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "findings" ) );

    public ResourceManager Texts => FindingsText.Resources;

    public Styles CreateStyles() => new FindingsLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<FindingsRegistry>();
        services.AddScoped<ISessionParticipant<EditingSession>, DraftReviewMonitor>();
        services.TryAddSingleton( _ => new ReviewAnalysis() );
    }
}
