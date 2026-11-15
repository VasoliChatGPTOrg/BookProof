# Original PDF calibration

Open **Panels → PDF alignment** to manage the original book's printed markers
and physical PDF page indices. The panel expands for readable provenance and a
scrollable anchor list. It remains separate from the discreet document Sync menu.

Choose **From current original location / selected change**, or select a specific
original EPUB marker. A caret/paragraph in the original identifies its preceding
printed marker; a selected comparison change supplies its original page when the
revision is active. Marker choices show the literal printed label and complete
resource/fragment key. Choosing a marker or an existing anchor does not move any
source, including in Locked mode. It only selects the calibration target.

Choose the **Physical PDF page**, then **Set / update anchor**. Repeating this for
the same unique marker adjusts its existing anchor. Select an anchor row and use
**Remove anchor** to remove just that calibration; missing-marker records can also
be removed. **Reset anchors** removes all explicit calibrations and retains the
numeric fallback offset. Changes are saved in the project, never in EPUB markup
or PDF bytes. Drafts, book selections and live editor controls remain intact.

The effective mapping names its provenance:

- **Fallback offset:** numeric printed label plus the configured offset.
- **Direct calibrated anchor:** the selected marker has an explicit physical page.
- **Numeric continuation:** the difference between the current and anchor's numeric
  printed labels, relative to the nearest preceding calibrated marker.
- **Marker-order continuation:** ordinal distance from that anchor when either
  label is nonnumeric. This is an explicit mapping assumption, not OCR evidence.

The panel identifies the anchor label, key and physical page used by a continuation.
Nonnumeric labels before any calibration remain unresolved. Invalid or out-of-range
indices, missing markers and ambiguous identities are shown explicitly; no plausible
physical page is invented. Notes inherit a main-text marker at another projection
offset and do not create a new calibration identity. Genuine duplicate marker keys
remain ambiguous. The anchor list identifies missing/ambiguous markers and pages
outside the loaded PDF for repair/removal.

Calibration is independent of the chosen synchronization group and Locked/Manual
mode. A page anchor supplies no word or paragraph coordinates inside the scan and
never marks a change verified. Opening/replacing the PDF and verification workflows
have their own requirements in the active backlog.
