using System.Text.Json;

namespace BookProof.Core;

public sealed record ValidationReportFinding(string Category,string Rule,string Severity,string Message,string Location,string Detail);
public sealed record ValidationReportDraft(string Path,int Revision,bool HasSyntaxError);
public sealed record ValidationReportState(long CurrentProjectVersion,bool ContentChanged,bool ProfileChanged,IReadOnlyList<ValidationReportDraft> UnvalidatedDrafts)
{
    public bool CommittedResultsStale=>ContentChanged||ProfileChanged;
    public bool HasUnvalidatedDrafts=>UnvalidatedDrafts.Count>0;
}
public sealed record ValidationReportDocument(int SchemaVersion,string ApplicationVersion,string Engine,bool EpubCheckRun,
    DateTimeOffset ValidatedAtUtc,DateTimeOffset GeneratedAtUtc,long CapturedProjectVersion,string Scope,string RevisionName,string? OriginalName,
    JsonElement Profile,bool ValidationCompleted,string? Failure,int Errors,int Warnings,ValidationReportState AtExport,IReadOnlyList<ValidationReportFinding> Findings);

/// <summary>Frozen semantic validation data, independent of controls and comparison decorations.</summary>
public sealed class ValidationReportSnapshot
{
    private readonly string _revision,_scope;
    private readonly string? _original,_failure;
    private readonly long _version;
    private readonly DateTimeOffset _validatedAt;
    private readonly JsonElement _profile;
    private readonly IReadOnlyList<ValidationReportFinding> _findings;
    private ValidationReportSnapshot(Book revision,Book? original,ValidationProfile profile,long version,IEnumerable<InspectionRow> findings,string? failure,DateTimeOffset validatedAt)
    {
        _revision=revision.Name;_original=original?.Name;_scope=original==null?"Committed revision":"Committed revision + original semantic audit";
        _version=version;_failure=failure;_validatedAt=validatedAt.ToUniversalTime();_profile=JsonSerializer.SerializeToElement(profile,ValidationProfile.JsonOptions);
        _findings=Array.AsReadOnly(findings.Where(row=>row.Category=="Issues"||row.Category=="Changes"&&row.Severity!="Info")
            .Select(row=>new ValidationReportFinding(row.Category,row.Name,row.Severity,row.Value,row.Location,row.Detail)).ToArray());
    }
    public static ValidationReportSnapshot Capture(Book revision,Book? original,ValidationProfile profile,long version,IEnumerable<InspectionRow> findings,string? failure=null,DateTimeOffset? validatedAt=null)
        =>new(revision,original,profile,version,findings,failure,validatedAt??DateTimeOffset.UtcNow);
    public ValidationReportDocument Export(string applicationVersion,long currentVersion,bool contentChanged,bool profileChanged,IEnumerable<SourceBuffer> buffers,DateTimeOffset? generatedAt=null)
    {
        var drafts=Array.AsReadOnly(buffers.Where(buffer=>buffer.Side==BookSide.Revision&&buffer.Modified).Select(buffer=>new ValidationReportDraft(buffer.Path,buffer.Revision,buffer.Error!=null)).ToArray());
        return new(1,applicationVersion,"BookProof internal checks",false,_validatedAt,(generatedAt??DateTimeOffset.UtcNow).ToUniversalTime(),_version,_scope,_revision,_original,_profile,_failure==null,_failure,
            _findings.Count(finding=>finding.Severity=="Error"),_findings.Count(finding=>finding.Severity=="Warning"),new(currentVersion,contentChanged,profileChanged,drafts),_findings);
    }
}

public static class ValidationReportExport
{
    private static readonly JsonSerializerOptions JsonOptions=new() {WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase};
    public static string ToJson(ValidationReportDocument report)=>JsonSerializer.Serialize(report,JsonOptions);
    public static string ValidateDestination(string destination,IEnumerable<string?> protectedPaths)
    {
        var path=Path.GetFullPath(destination);
        if(!Path.GetExtension(path).Equals(".json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Choose a .json destination for the validation report.");
        var comparison=OperatingSystem.IsWindows()||OperatingSystem.IsMacOS()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        var resolved=EpubExport.ResolveLinks(path);
        foreach(var input in protectedPaths.Where(input=>!string.IsNullOrWhiteSpace(input)))
            if(resolved.Equals(EpubExport.ResolveLinks(Path.GetFullPath(input!)),comparison))throw new InvalidOperationException("The report must use a different path from the original, revision, PDF, or project input.");
        return path;
    }
    public static async Task WriteAsync(ValidationReportDocument report,string destination,IEnumerable<string?> protectedPaths,CancellationToken ct=default)
    {
        var inputs=protectedPaths.ToArray();var path=ValidateDestination(destination,inputs);var bytes=JsonSerializer.SerializeToUtf8Bytes(report,JsonOptions);var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            await using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
            {await output.WriteAsync(bytes,ct);await output.FlushAsync(ct);}
            ct.ThrowIfCancellationRequested();ValidateDestination(path,inputs);File.Move(temporary,path,true);
        }
        finally {if(File.Exists(temporary))File.Delete(temporary);}
    }
}
