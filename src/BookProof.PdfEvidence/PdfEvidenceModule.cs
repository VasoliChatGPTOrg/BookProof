using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.PdfEvidence.Themes;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Each project view owns its scan commands and outstanding confirmations.</summary>
public sealed class PdfEvidenceModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "pdf-evidence" ) );

    public ResourceManager Texts => PdfEvidenceText.Resources;

    public Styles CreateStyles() => new PdfEvidenceLayout();

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, PdfEvidenceSession>();
}
