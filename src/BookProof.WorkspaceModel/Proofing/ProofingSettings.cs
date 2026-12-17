namespace Vipl.BookProof.WorkspaceModel;

public enum ProofingScopeKind
{
    Book, Section, Selection
}

public enum OcrProofingProvider
{
    BuiltIn, Disabled
}

/// <summary>Project preferences for diagnostic runs, independent of author text and cleanup options.</summary>
public sealed record ProofingSettings( ProofingScopeKind DefaultScope = ProofingScopeKind.Book,
    OcrProofingProvider OcrProvider = OcrProofingProvider.BuiltIn, bool CheckOcr = true,
    bool CheckSpelling = true, bool CheckGrammar = true, bool CheckTypography = true, bool Live = false )
{
    internal static ProofingSettings Restore( ProofingSettings? saved ) => saved is null ? new() : saved with
    {
        DefaultScope = Enum.IsDefined( saved.DefaultScope ) ? saved.DefaultScope : ProofingScopeKind.Book,
        OcrProvider = Enum.IsDefined( saved.OcrProvider ) ? saved.OcrProvider : OcrProofingProvider.BuiltIn
    };
}
