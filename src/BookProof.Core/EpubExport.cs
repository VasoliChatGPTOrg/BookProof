namespace BookProof.Core;

/// <summary>Writes a reviewed EPUB copy without replacing a known input or project.</summary>
public static class EpubExport
{
    public static string ValidateDestination(Book revision,string destination,IEnumerable<string?> protectedPaths)
    {
        if(!revision.IsEpub)throw new InvalidOperationException("Export EPUB requires a revision EPUB.");
        var full=Path.GetFullPath(destination);
        if(!Path.GetExtension(full).Equals(".epub",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose an .epub destination for the reviewed copy.");
        var comparison=OperatingSystem.IsWindows()||OperatingSystem.IsMacOS()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        var resolved=ResolveLinks(full);
        foreach(var input in protectedPaths.Append(revision.SourcePath).Where(p=>!string.IsNullOrWhiteSpace(p)))
            if(resolved.Equals(ResolveLinks(Path.GetFullPath(input!)),comparison))
                throw new InvalidOperationException("Export must create a separate reviewed copy. Choose a different path from the original, revision, PDF, or project input.");
        return full;
    }

    public static async Task WriteCopyAsync(Book revision,string destination,IEnumerable<string?> protectedPaths,CancellationToken ct=default)
    {
        var inputs=protectedPaths.ToArray();
        var path=ValidateDestination(revision,destination,inputs);
        var bytes=await revision.ExportBytesAsync(ct);
        var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            await using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
            {await output.WriteAsync(bytes,ct);await output.FlushAsync(ct);}
            ct.ThrowIfCancellationRequested();
            ValidateDestination(revision,path,inputs);
            File.Move(temporary,path,true);
        }
        finally {if(File.Exists(temporary))File.Delete(temporary);}
    }

    internal static string ResolveLinks(string full)
    {
        var root=Path.GetPathRoot(full)!;var resolved=root;
        foreach(var part in Path.GetRelativePath(root,full).Split([Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar],StringSplitOptions.RemoveEmptyEntries))
        {
            var next=Path.Combine(resolved,part);
            FileSystemInfo info=Directory.Exists(next)?new DirectoryInfo(next):new FileInfo(next);
            resolved=info.LinkTarget==null?next:info.ResolveLinkTarget(true)?.FullName
                ??throw new IOException("Cannot resolve the export path: "+next);
        }
        return resolved;
    }
}
