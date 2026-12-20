namespace Vipl.BookProof.Proofing;

/// <summary>Installed lexicons and language coverage for one proofing scan.</summary>
public sealed class ProofingProviders( SpellingLexicons? lexicons )
{
    public SpellingLexicons? Lexicons { get; } = lexicons;
    public ISet<string> GrammarUnsupported { get; } = new SortedSet<string>( StringComparer.OrdinalIgnoreCase );
    public ISet<string> SpellingUnsupported { get; } = new SortedSet<string>( StringComparer.OrdinalIgnoreCase );
}
