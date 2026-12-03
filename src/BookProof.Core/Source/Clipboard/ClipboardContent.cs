namespace Vipl.BookProof.Core;

public sealed record ClipboardContent( string? Text, string? Html );

public enum PasteMode
{
    PlainText, SupportedFormatting, MatchTargetStyle
}

public sealed record SanitizedClipboard( string Text, string Xhtml, bool HasFormatting );
