# Pending drafts and input replacement

Book file pickers complete before any draft decision. The candidate is loaded and
revision EPUB type is validated before asking Save/Discard/Cancel, so canceled
pickers and broken inputs cannot discard current work. Project opening already
validates its candidate first; it now also rejects a superseded live session.

The shared confirmation names its scope: Save includes all source drafts; Discard
discards all unapplied source drafts, including inactive files; Cancel changes
nothing. A changed session/version while the prompt is open cancels the operation.
Canceled Save pickers and failed Save keep the old input/session. Tab closing has
its narrower discard scope, and window closing uses the same guarded project
confirmation. Closing a floating tool only redocks its view.

PDF replacement validates bytes/page count/identity before its own decision.
Save project persists the old project first; Replace without saving retains every
book draft while replacing the scan and resetting its calibration/verification;
Cancel retains the old PDF. Adding a first PDF retains drafts without a replacement
prompt. Shared preparation avoids validating/hashing the same large scan twice.

Three new native tests cover canceled pickers, broken revision/PDF candidates,
changed confirmation context, canceled Save/Cancel/Discard and retained valid plus
invalid sibling drafts during PDF replacement. Existing project, tab and window
close tests cover the remaining entry points. **Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
