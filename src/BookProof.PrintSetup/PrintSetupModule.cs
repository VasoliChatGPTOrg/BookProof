using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.PrintSetup.Themes;

namespace Vipl.BookProof.PrintSetup;

/// <summary>The print controls, their captions and their layout are available with or without a print engine or workspace.</summary>
public sealed class PrintSetupModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "print-setup" ) );

    public ResourceManager Texts => PrintSetupText.Resources;

    public Styles CreateStyles() => new PrintSetupLayout();

    public void Register( IServiceCollection services )
    {
        // Each window creates its own controls on demand with the host's options, favorites and file picker.
    }
}
