namespace BookProof.Core;

public sealed record SourceSearchInput(BookSide Side,string Path,string Source,bool ReadOnly)
{
    public bool RequireXhtml {get;init;}
}
public sealed record SourceSearchMatch(SourceSearchInput Document,int Offset,int Length,int Line,int Column,string Excerpt);
public sealed record SourceSearchResult(IReadOnlyList<SourceSearchMatch> Matches,bool Truncated)
{
    public int Unmapped {get;init;}
    public IReadOnlyList<string> SkippedResources {get;init;}=[];
}

public static partial class SourceSearch
{
    public static SourceSearchResult Find(IReadOnlyList<SourceSearchInput> documents,string query,int limit=1000,CancellationToken ct=default)
    {
        if(limit<1)throw new ArgumentOutOfRangeException(nameof(limit));
        var matches=new List<SourceSearchMatch>();if(query.Length==0)return new(matches,false);
        foreach(var document in documents)
        {
            ct.ThrowIfCancellationRequested();var source=document.Source;var starts=SearchLineStarts(source,ct);var position=0;
            while(position<=source.Length-query.Length)
            {
                ct.ThrowIfCancellationRequested();var offset=source.IndexOf(query,position,StringComparison.OrdinalIgnoreCase);if(offset<0)break;
                if(matches.Count==limit)return new(matches,true);
                var line=Array.BinarySearch(starts,offset);if(line<0)line=~line-1;
                var excerptStart=Math.Max(0,offset-30);var excerptLength=Math.Min(source.Length-excerptStart,100);
                var excerpt=new string(source.AsSpan(excerptStart,excerptLength).ToArray().Select(c=>char.IsControl(c)?' ':c).ToArray());
                matches.Add(new(document,offset,query.Length,line+1,offset-starts[line]+1,excerpt));position=offset+query.Length;
            }
        }
        return new(matches,false);
    }
    private static int[] SearchLineStarts(string source,CancellationToken ct)
    {
        var lines=new List<int>{0};for(var i=0;i<source.Length;i++)
        {
            if((i&4095)==0)ct.ThrowIfCancellationRequested();
            if(source[i]=='\r'){if(i+1<source.Length&&source[i+1]=='\n')i++;lines.Add(i+1);}else if(source[i]=='\n')lines.Add(i+1);
        }
        return lines.ToArray();
    }

}
