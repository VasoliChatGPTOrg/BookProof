using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Book? _validatedRevision,_validatedOriginal;
    private string? _validatedProfile,_validationFailure;
    private long _validatedVersion=-1;
    private InspectionRow[] _validationIssues=[];
    private ValidationReportSnapshot? _validationReport;

    private string ValidationProfileKey()=>JsonSerializer.Serialize(Session.Project.Profile,ValidationProfile.JsonOptions);

    private void CaptureValidation()
    {
        _validationFailure=null;_validationIssues=[];_validatedVersion=-1;_validationReport=null;
        var capturedVersion=Session.ChangeVersion;var validatedAt=DateTimeOffset.UtcNow;
        _validatedRevision=Session.Project.After;_validatedOriginal=Session.Project.Before;_validatedProfile=ValidationProfileKey();
        if(_validatedRevision!=null)
        {
            try
            {
                var issues=Inspector.Inspect(_validatedRevision,Session.Project.Profile).Where(i=>i.Category=="Issues");
                if(_validatedOriginal!=null)issues=issues.Concat(Inspector.CompareSemantics(_validatedOriginal,_validatedRevision).Where(i=>i.Severity!="Info"));
                _validationIssues=issues.ToArray();_validatedVersion=Session.ChangeVersion;
            }
            catch(Exception ex){_validationFailure=ex.Message;}
            _validationReport=ValidationReportSnapshot.Capture(_validatedRevision,_validatedOriginal,Session.Project.Profile,capturedVersion,_validationIssues,_validationFailure,validatedAt);
        }
        var problems=this.FindControl<ListBox>("StudioProblems")!;
        problems.ItemsSource=null;problems.Items.Clear();problems.ItemsSource=_validationIssues;
        _exportValidationBlocked=_validationFailure!=null||_validationIssues.Any(i=>i.Severity=="Error");
        UpdateValidationStatus();
    }

    private void UpdateValidationStatus()
    {
        UpdateSourceDiagnostics();
        var caption=this.FindControl<TextBlock>("StudioValidationScope")!;
        var summary=this.FindControl<TextBlock>("StudioInspectorValidation")!;
        string text,shortText;
        var stale=false;
        if(Session.Project.After==null){text="No revision validated.";shortText="Open a revision to validate it.";}
        else if(_validationFailure!=null){text="Validation failed · results unavailable · "+_validationFailure;shortText="Validation failed · results unavailable";stale=true;}
        else if(_validatedVersion<0){text="Revision not validated yet.";shortText="Validation pending";stale=true;}
        else
        {
            var errors=_validationIssues.Count(i=>i.Severity=="Error");var warnings=_validationIssues.Count(i=>i.Severity=="Warning");
            var scope=_validatedOriginal==null?"Committed revision":"Committed revision + original semantic audit";
            text=$"{scope} · project version {_validatedVersion} · {errors} errors · {warnings} warnings";
            shortText=$"{errors} errors · {warnings} warnings";
            var pending=Session.Buffers.Where(b=>b.Modified).ToArray();
            if(pending.Length>0)
            {
                var invalid=pending.Count(b=>b.Error!=null);
                text+=$" · Drafts not validated ({pending.Length} pending"+(invalid>0?$", {invalid} invalid":"")+")";
                shortText="Drafts not validated · last committed check: "+shortText;stale=true;
            }
            else if(!ReferenceEquals(_validatedRevision,Session.Project.After)||!ReferenceEquals(_validatedOriginal,Session.Project.Before)||_validatedProfile!=ValidationProfileKey())
            {text+=" · Stale results; run Validation";shortText="Stale results · run Validation";stale=true;}
        }
        if(Session.Project.After!=null)text+=" · BookProof internal checks · EPUBCheck not run";
        caption.Text=text;summary.Text=shortText;
        ToolTip.SetTip(caption,text);ToolTip.SetTip(summary,text);AutomationProperties.SetName(caption,text);AutomationProperties.SetName(summary,shortText);
        caption.Classes.Set("studio-validation-stale",stale);summary.Classes.Set("studio-validation-stale",stale);
        var global=Session.Project.After==null?"Validation: no revision":_validationFailure!=null?"Validation failed":_validatedVersion<0?"Validation pending":Session.HasDrafts?"Drafts unvalidated":stale?"Validation stale":shortText;
        _globalValidationText.Text=global;_globalValidationText.Classes.Set("studio-validation-stale",stale);
        var help=text+". Activate to validate committed content and open Validation. Pending drafts are retained and are not included in this check.";
        AutomationProperties.SetName(ValidationStatus,"Validation: "+global);AutomationProperties.SetHelpText(ValidationStatus,help);ToolTip.SetTip(ValidationStatus,help);
    }
}
