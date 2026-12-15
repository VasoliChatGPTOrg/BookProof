using System.Resources;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Each project view owns its scan commands and outstanding confirmations.</summary>
public sealed class PdfEvidenceModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "pdf-evidence" ) );

    public ResourceManager Texts => PdfEvidenceText.Resources;

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, PdfEvidenceSession>();
}
