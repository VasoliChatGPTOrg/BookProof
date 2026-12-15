using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.EpubStructure.Themes;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Each view binds its file operations to the revision that opened the naming dialog.</summary>
public sealed class EpubStructureModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "epub-structure" ) );

    public ResourceManager Texts => EpubStructureText.Resources;

    public Styles CreateStyles() => new EpubStructureLayout();

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, EpubStructureSession>();
}
