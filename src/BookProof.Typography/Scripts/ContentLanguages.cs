namespace Vipl.BookProof.Typography;

public sealed record ContentLanguageUse( string Path, int Offset, int Length, string? Language, bool DeclaredOnElement );

/// <summary>Reads the language of author-text ranges independently of EPUB package metadata.</summary>
public static class ContentLanguages
{
    public static ImmutableArray<ContentLanguageUse> Read( string path, string source, CancellationToken ct = default )
    {
        var uses = ImmutableArray.CreateBuilder<ContentLanguageUse>();
        foreach ( var run in SourceTextRuns.Scan( source, ct ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( run.Ancestors.LastOrDefault() is not { InBody: true } element || source.AsSpan( run.Start, run.End - run.Start ).IsWhiteSpace() )
                continue;
            var language = element.Effective;
            uses.Add( new( path, run.Start, run.End - run.Start, language, element.XmlLanguage is not null || element.Language is not null ) );
        }
        return uses.ToImmutable();
    }
}
