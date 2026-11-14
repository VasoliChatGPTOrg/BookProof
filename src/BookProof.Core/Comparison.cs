using System.Security.Cryptography;
using System.Text;
using AngleSharp.Dom;
using DiffPlex;

namespace BookProof.Core;

public sealed record TextChange(int Number, int BeforeStart, int BeforeLength, int AfterStart, int AfterLength,
    string BeforeText, string AfterText, string Fingerprint)
{
    public string Kind => BeforeLength == 0 ? "Added" : AfterLength == 0 ? "Removed" : "Changed";
    public string Summary => $"{Number:000} · {Kind} · " + Short(AfterText.Length > 0 ? AfterText : BeforeText);
    private static string Short(string value) => value.Replace('\n', ' ').Trim() is var t && t.Length > 68 ? t[..68] + "…" : t;
    public override string ToString() => Summary;
}
public sealed record TokenMatchRun(int BeforeIndex,int AfterIndex,int Count);
public sealed record Comparison(TextProjection Before, TextProjection After, List<TextChange> Changes)
{
    public IReadOnlyList<TokenMatchRun> Matches {get;init;}=[];
}

public static class ComparisonEngine
{
    public static Comparison Compare(Book before, Book after, CompareOptions options, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var left = TextProjection.Build(before, options);
        var right = TextProjection.Build(after, options);
        ct.ThrowIfCancellationRequested();
        var diffs = new Differ().CreateCustomDiffs(left.Text, right.Text, false,
            text => TextProjection.Tokenize(text, options).Select(x => x.Key).ToArray());
        var changes = new List<TextChange>();
        var matches=new List<TokenMatchRun>();var beforeIndex=0;var afterIndex=0;
        foreach (var block in diffs.DiffBlocks)
        {
            ct.ThrowIfCancellationRequested();
            var matched=block.DeleteStartA-beforeIndex;
            if(matched>0)matches.Add(new(beforeIndex,afterIndex,matched));
            beforeIndex=block.DeleteStartA+block.DeleteCountA;afterIndex=block.InsertStartB+block.InsertCountB;
            var (ls, ll) = Range(left, block.DeleteStartA, block.DeleteCountA);
            var (rs, rl) = Range(right, block.InsertStartB, block.InsertCountB);
            var oldText = left.Text.Substring(ls, ll);
            var newText = right.Text.Substring(rs, rl);
            var contextStart = Math.Max(0, ls - 80);
            var context = left.Text[contextStart..Math.Min(left.Text.Length, ls + ll + 80)];
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{options.Scope}|{ls}|{oldText}|{newText}|{context}")));
            changes.Add(new TextChange(changes.Count + 1, ls, ll, rs, rl, oldText, newText, fingerprint));
        }
        if(beforeIndex<left.Tokens.Count)matches.Add(new(beforeIndex,afterIndex,left.Tokens.Count-beforeIndex));
        return new Comparison(left, right, changes) {Matches=matches};
    }
    private static (int Start, int Length) Range(TextProjection p, int index, int count)
    {
        if (count == 0) return (index < p.Tokens.Count ? p.Tokens[index].Start : p.Text.Length, 0);
        var start = p.Tokens[index].Start;
        return (start, p.Tokens[index + count - 1].End - start);
    }
}

public static class TextEditor
{
    public static void Replace(TextProjection projection, int start, int length, string replacement)
    {
        if (start < 0 || length < 0 || start + length > projection.Text.Length) throw new ArgumentOutOfRangeException(nameof(start));
        var affected = projection.Segments.Where(x => x.Start < start + length && x.Start + x.Length > start).ToList();
        if (length == 0)
        {
            var anchor = projection.Segments.FirstOrDefault(x => x.Start <= start && x.Start + x.Length >= start)
                         ?? projection.Segments.FirstOrDefault(x => x.Start >= start) ?? projection.Segments.LastOrDefault();
            if (anchor == null)
            {
                var doc = projection.Book.Documents.First();
                var p = doc.Dom.CreateElement("p"); p.TextContent = replacement; doc.Dom.Body!.AppendChild(p); doc.Dirty = true; return;
            }
            var offset = Math.Clamp(start - anchor.Start, 0, anchor.Node.Data.Length);
            // Token-level insertions must retain a word boundary at the insertion point.
            if (replacement.Length > 0 && offset < anchor.Node.Data.Length && char.IsLetterOrDigit(replacement[^1]) && char.IsLetterOrDigit(anchor.Node.Data[offset])) replacement += " ";
            if (replacement.Length > 0 && offset > 0 && char.IsLetterOrDigit(replacement[0]) && char.IsLetterOrDigit(anchor.Node.Data[offset - 1])) replacement = " " + replacement;
            anchor.Node.Data = anchor.Node.Data.Insert(offset, replacement); anchor.Document.Dirty = true; return;
        }
        if (affected.Count == 0) throw new InvalidOperationException("This change only affects generated block separators. Edit the surrounding text instead.");
        if (affected.Select(x => x.Document).Distinct().Count() > 1) throw new InvalidOperationException("This change crosses XHTML document boundaries. Edit the affected documents separately.");
        var first = true;
        foreach (var segment in affected)
        {
            var a = Math.Max(0, start - segment.Start);
            var b = Math.Min(segment.Length, start + length - segment.Start);
            segment.Node.Data = segment.Node.Data[..a] + (first ? replacement : "") + segment.Node.Data[b..];
            segment.Document.Dirty = true;
            first = false;
        }
    }
}
