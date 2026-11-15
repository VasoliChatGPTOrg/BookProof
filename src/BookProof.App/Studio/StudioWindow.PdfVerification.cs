using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private PdfVerification? VerificationContext(int page)
    {
        var change=_liveChange;var comparison=_liveComparison;
        if(change==null||comparison==null||_livePdfIdentity==null||page<1||page>_livePdfCount||!ReferenceEquals(comparison.Before.Book,Session.Project.Before)||!ReferenceEquals(comparison.After.Book,Session.Project.After)||comparison.Options!=Session.Project.Options)return null;
        var marker=comparison.Before.PageAt(change.BeforeStart);var mapping=marker==null?null:Session.Project.PageMapping.Describe(marker,_liveBaselinePages);
        if(mapping?.PdfPage is {} resolved&&resolved!=page)return null;
        var signature=JsonSerializer.Serialize(new {marker?.Key,marker?.Label,marker?.Order,mapping?.Basis,Anchor=mapping?.Anchor,Session.Project.PageMapping.Offset},ValidationProfile.JsonOptions);
        var region=Session.Project.PdfRegions.LastOrDefault(r=>r.IsValid(_livePdfCount)&&r.SourceHash==_livePdfIdentity&&r.Page==page);
        return new(change.Fingerprint,_livePdfIdentity,page,change.BeforeStart,change.BeforeLength,change.AfterStart,change.AfterLength,
            comparison.Before.BlockAt(change.BeforeStart)?.Document,comparison.After.BlockAt(change.AfterStart)?.Document,signature,region,DateTimeOffset.UtcNow,comparison.Options.Scope);
    }
    internal PdfVerification? CurrentPdfVerification()
    {
        if(_liveChange==null)return null;
        return Session.Project.PdfVerifications.LastOrDefault(v=>v.Fingerprint==_liveChange.Fingerprint&&VerificationContext(v.Page) is {} context&&v.Matches(context));
    }
    private bool HasStalePdfVerification()
    {
        if(_liveChange==null||_liveComparison==null||CurrentPdfVerification()!=null)return false;
        var path=_liveComparison.Before.BlockAt(_liveChange.BeforeStart)?.Document;
        return Session.Project.PdfVerifications.Any(v=>v.Fingerprint==_liveChange.Fingerprint||v.Scope==_liveComparison.Options.Scope&&v.BeforeStart==_liveChange.BeforeStart&&v.BeforeLength==_liveChange.BeforeLength&&v.BeforePath==path);
    }
    private string? PdfVerificationUnavailable()
    {
        if(_liveChange==null)return "Select a committed change first.";
        if(CurrentPdfVerification()!=null)return null;
        if(PdfRegionUnavailable() is {} unavailable)return unavailable;
        if(Session.Buffers.Any(b=>b.Side==BookSide.Revision&&b.Modified))return "Apply or discard revision drafts before recording PDF verification.";
        return VerificationContext(Session.Project.PdfPage)==null?"Show the selected change's resolved physical PDF page, or calibrate its page anchor first.":null;
    }
    private void UpdatePdfVerificationControls()
    {
        var proof=CurrentPdfVerification();var label=proof==null?"Verify selected change against PDF":"Clear PDF verification";
        foreach(var control in Commands.GetValueOrDefault("verify-pdf")??[])
        {
            var reason=PdfVerificationUnavailable();control.IsEnabled=reason==null;
            if(control is Button button)button.Content=Row(Glyph("reviewed"),Text(label));
            AutomationProperties.SetName(control,label);ToolTip.SetTip(control,reason??(proof==null?"Explicitly record your manual comparison of this committed change with the visible scan page. This does not accept the revision.":$"Remove the manual verification against PDF page {proof.Page}."));
        }
    }
    private void TogglePdfVerification()
    {
        if(PdfVerificationUnavailable() is {} reason){GlobalStatus.Text=reason;return;}
        if(CurrentPdfVerification() is {} existing)
        {Session.Project.PdfVerifications.RemoveAll(v=>v.Fingerprint==existing.Fingerprint);Session.Touch();GlobalStatus.Text="PDF verification cleared";return;}
        var context=VerificationContext(Session.Project.PdfPage)!;
        Session.Project.PdfVerifications.RemoveAll(v=>v.Fingerprint==context.Fingerprint||v.Scope==context.Scope&&v.BeforeStart==context.BeforeStart&&v.BeforeLength==context.BeforeLength&&v.BeforePath==context.BeforePath);Session.Project.PdfVerifications.Add(context);Session.Touch();
        GlobalStatus.Text=$"Manual PDF verification recorded for change {_liveChange!.Number} · physical PDF page {context.Page}";
    }
}
