using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.SourceEditing.Themes;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Source commands follow the active document in one editor view.</summary>
public sealed class SourceEditingModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "source-editing" ) );

    public ResourceManager Texts => SourceEditingText.Resources;

    public Styles CreateStyles() => new SourceEditingLayout();

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, SourceEditingSession>();
        services.AddScoped<ISessionParticipant<EditingSession>, ReplacementSession>();
    }
}
