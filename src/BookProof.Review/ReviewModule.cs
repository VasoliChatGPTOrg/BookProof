using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Review.Themes;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Review;

/// <summary>Review decisions and previews belong to the active book session.</summary>
public sealed class ReviewModule : IBookProofModule, ILocalizedModule, IStyledModule, IEditorCommandSource
{
    public ModuleDescriptor Descriptor { get; } = new( new( "review" ) );

    public IEnumerable<string> EditorContextCommands =>
    [
        .. ComparisonTools.Appearance.Select( entry => entry.Id )
    ];

    public ResourceManager Texts => ReviewText.Resources;

    public Styles CreateStyles() => new ReviewLayout();

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, ReviewSession>();
        services.AddSingleton( new StatusContribution( "StudioStatusReviewed", StatusPosition.BeforeMessage, 10, StudioClasses.StatusReviewed,
            context => context.Progress is { } counts ? ControlsText.Format( ReviewText.StatusReviewedOfTotal, counts.Reviewed, counts.Total ) : null ) );
    }
}
