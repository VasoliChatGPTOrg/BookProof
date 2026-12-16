namespace Vipl.BookProof.Typography;

/// <summary>The script classification shared by language detection and mixed-script diagnostics.</summary>
public static class CharacterScripts
{
    public enum Script
    {
        Other, Latin, Cyrillic, Greek
    }

    public static Script Of( char value ) => value switch
    {
        >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '\u00c0' and <= '\u024f' or >= '\u1e00' and <= '\u1eff' => Script.Latin,
        >= '\u0400' and <= '\u052f' or >= '\ua640' and <= '\ua69f' => Script.Cyrillic,
        >= '\u0370' and <= '\u03ff' or >= '\u1f00' and <= '\u1fff' => Script.Greek,
        _ => Script.Other
    };
}
