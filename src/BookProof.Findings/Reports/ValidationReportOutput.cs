namespace Vipl.BookProof.Findings;

/// <summary>Per-window services for a protected report export. The write gate is shared with project and EPUB saves.</summary>
public sealed record ValidationReportOutput(
    string ApplicationVersion,
    Func<string?> Unavailable,
    Func<string, Task<string?>> Choose,
    Func<string?[]> ProtectedInputs,
    Func<Func<Task>, Task> BeginWrite,
    Func<ValidationReportDocument, string, IEnumerable<string?>, Task> Write,
    Action<string> Status );
