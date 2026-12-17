namespace Vipl.BookProof.WorkspaceModel;

public static class ProofingLanguages
{
    private static readonly string[] Variants = [ "en", "en-GB", "en-US", "sr", "sr-Cyrl", "sr-Latn" ];

    public static string[] Catalog( IEnumerable<string?> observed ) =>
        [ .. Restore( Variants.Concat( observed ) ).Order( StringComparer.OrdinalIgnoreCase ) ];

    public static List<string> Restore( IEnumerable<string?>? tags ) =>
        tags?.Select( LanguageTag.NormalizeOrNull ).OfType<string>().Distinct( StringComparer.OrdinalIgnoreCase ).ToList() ?? [];

    public static bool Excludes( IReadOnlyCollection<string> excluded, ProofingDiagnostic finding ) =>
        finding.Language is { } language && excluded.Contains( language, StringComparer.OrdinalIgnoreCase );
}
