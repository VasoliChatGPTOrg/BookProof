using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Each project view owns its scan commands and outstanding confirmations.</summary>
public sealed class PdfEvidenceModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "pdf-evidence" ) );

    public void Register( IServiceCollection services ) => services.AddScoped<ISessionParticipant<EditingSession>, PdfEvidenceSession>();
}
