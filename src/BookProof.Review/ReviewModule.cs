using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Review.Themes;

namespace Vipl.BookProof.Review;

/// <summary>Review decisions and previews belong to the active book session.</summary>
public sealed class ReviewModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "review" ) );

    public ResourceManager Texts => ReviewText.Resources;

    public Styles CreateStyles() => new ReviewLayout();

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, ReviewSession>();
}
