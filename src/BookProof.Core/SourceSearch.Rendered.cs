namespace BookProof.Core;

public static partial class SourceSearch
{
    public static SourceSearchResult FindRendered(IReadOnlyList<SourceSearchInput> documents,string query,IReadOnlyDictionary<BookSide,IReadOnlyDictionary<string,byte[]>> resources,int limit=1000,CancellationToken ct=default)
    {
        if(limit<1)throw new ArgumentOutOfRangeException(nameof(limit));var matches=new List<SourceSearchMatch>();var unmapped=0;var skipped=new List<string>();if(query.Length==0)return new(matches,false);
        foreach(var group in documents.GroupBy(d=>d.Side))
        {
            ct.ThrowIfCancellationRequested();var valid=new List<SourceSearchInput>();
            foreach(var document in group)
            {
                ct.ThrowIfCancellationRequested();try{if(document.RequireXhtml)SourceBuffer.ValidateXhtml(document.Source);valid.Add(document);}
                catch(Exception ex) when(ex is System.Xml.XmlException or InvalidDataException){skipped.Add(document.Path+": "+ex.Message);}
            }
            var byPath=valid.ToDictionary(d=>d.Path,StringComparer.Ordinal);var lines=valid.ToDictionary(d=>d.Path,d=>SearchLineStarts(d.Source,ct),StringComparer.Ordinal);var input=new NavigationInput("Rendered search",valid.Select(d=>new NavigationDocument(d.Path,d.Source,true)).ToArray(),resources.GetValueOrDefault(group.Key)??new Dictionary<string,byte[]>());
            using var map=new NavigationMap(group.Key==BookSide.Original?input:null,group.Key==BookSide.Revision?input:null,ct);var text=map.ProjectionText(group.Key)??"";var position=0;
            while(position<=text.Length-query.Length)
            {
                ct.ThrowIfCancellationRequested();var offset=text.IndexOf(query,position,StringComparison.OrdinalIgnoreCase);if(offset<0)break;
                if(matches.Count+unmapped==limit)return new(matches,true) {Unmapped=unmapped,SkippedResources=skipped};
                var range=map.RangeAt(group.Key,offset,query.Length);position=offset+query.Length;
                if(range is not {Truncated:false,Start.SourceOffset:{} start,End.SourceOffset:{} end}||!byPath.TryGetValue(range.Start.Path,out var document)||end<=start||end>document.Source.Length)
                {unmapped++;continue;}
                var starts=lines[document.Path];var line=Array.BinarySearch(starts,start);if(line<0)line=~line-1;
                var excerptStart=Math.Max(0,offset-30);var excerptLength=Math.Min(text.Length-excerptStart,query.Length+60);var excerpt=new string(text.AsSpan(excerptStart,excerptLength).ToArray().Select(c=>char.IsControl(c)?' ':c).ToArray());
                matches.Add(new(document,start,end-start,line+1,start-starts[line]+1,excerpt));
            }
        }
        return new(matches,false) {Unmapped=unmapped,SkippedResources=skipped};
    }
}
