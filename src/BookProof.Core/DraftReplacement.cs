using System.Net;

namespace BookProof.Core;

public sealed record DraftReplacementEdit(string Path,string Before,string After,int Matches);

/// <summary>An immutable, source-bound preview; applying its inverse undoes the whole batch.</summary>
public sealed class DraftReplacementPlan
{
    internal EditingSession Owner {get;}
    internal Book Book {get;}
    public IReadOnlyList<DraftReplacementEdit> Edits {get;}
    public int Matches=>Edits.Sum(edit=>edit.Matches);
    internal DraftReplacementPlan(EditingSession owner,Book book,IEnumerable<DraftReplacementEdit> edits)
    {Owner=owner;Book=book;Edits=Array.AsReadOnly(edits.ToArray());}
}

public sealed partial class EditingSession
{
    public DraftReplacementPlan PreviewReplacement(IReadOnlyList<SourceSearchMatch> matches,string replacement)
    {
        var book=Project.After??throw new InvalidOperationException("Open an editable revision EPUB first.");
        if(matches.Count==0)throw new InvalidOperationException("Select a revision search result first.");
        var edits=new List<DraftReplacementEdit>();
        foreach(var group in matches.GroupBy(hit=>hit.Document.Path,StringComparer.Ordinal))
        {
            if(group.Any(hit=>hit.Document.ReadOnly||hit.Document.Side!=BookSide.Revision))throw new InvalidOperationException("Replacement is available only for editable revision content.");
            var buffer=Open(BookSide.Revision,group.Key);
            if(buffer.ReadOnly)throw new InvalidOperationException("This resource is read only: "+group.Key);
            if(group.Any(hit=>hit.Document.Source!=buffer.Draft))throw new InvalidOperationException("The source changed since search. Run Find again: "+group.Key);
            var source=buffer.Draft;var end=source.Length+1;var after=source;var seen=new HashSet<(int,int)>();
            foreach(var hit in group.OrderByDescending(hit=>hit.Offset))
            {
                if(hit.Offset<0||hit.Length<0||hit.Offset>source.Length-hit.Length||hit.Offset+hit.Length>end||!seen.Add((hit.Offset,hit.Length)))throw new InvalidOperationException("Overlapping or invalid replacement ranges in "+group.Key);
                var text=replacement;
                if(hit.Selection!=null)
                {
                    var selected=source.AsSpan(hit.Offset,hit.Length);
                    if(selected.Contains('<')||selected.Contains('>')||selected.Contains('&'))throw new InvalidOperationException("This rendered match crosses markup or entities. Structured inline replacement is required; use Code for an explicit source edit.");
                    text=WebUtility.HtmlEncode(replacement);
                }
                after=after.Remove(hit.Offset,hit.Length).Insert(hit.Offset,text);end=hit.Offset;
            }
            SourceBuffer.ValidateXhtml(after);
            edits.Add(new(group.Key,source,after,group.Count()));
        }
        return new(this,book,edits);
    }

    public DraftReplacementPlan ApplyReplacement(DraftReplacementPlan plan)
    {
        if(!ReferenceEquals(plan.Owner,this)||!ReferenceEquals(plan.Book,Project.After))throw new InvalidOperationException("The revision changed. Preview replacement again.");
        var buffers=plan.Edits.Select(edit=>(Edit:edit,Buffer:Open(BookSide.Revision,edit.Path))).ToArray();
        foreach(var (edit,buffer) in buffers)
        {
            if(buffer.ReadOnly||buffer.Draft!=edit.Before)throw new InvalidOperationException("The source changed. Nothing was replaced; preview again: "+edit.Path);
        }
        foreach(var (edit,buffer) in buffers)UpdateDraft(buffer,edit.After);
        return new(this,plan.Book,plan.Edits.Select(edit=>new DraftReplacementEdit(edit.Path,edit.After,edit.Before,edit.Matches)));
    }
}
