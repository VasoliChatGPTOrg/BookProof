using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.References.Themes;

namespace Vipl.BookProof.References;

/// <summary>Provides the offline library, the OCR engine of scan capture and the styles for citation and coordinate editors.</summary>
public sealed class ReferencesModule : IBookProofModule, IStyledModule
{
    public static ModuleId Id { get; } = new( "references" );

    public ModuleDescriptor Descriptor { get; } = new( Id );

    public Styles CreateStyles() => new ReferencesLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<ILocalReferenceStore>( provider => new ReferencePreferenceFile(
            Path.GetDirectoryName( provider.GetRequiredService<IWorkspacePreferences>().SettingsPath )!,
            PreferenceFile.LockForUpdate, PreferenceFile.WriteJson ) );
        services.AddSingleton<LocalReferenceLibrary>();
        services.AddSingleton<IScanOcr>( _ => TesseractOcr.Installed() );
    }
}
