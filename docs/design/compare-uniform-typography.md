# Uniform typography in Compare

In Compare, open **Line-by-line reading** and turn on **Uniform typography**. The
two Design panes use a common font, size, line height and zoom. Each pane centers a
column that fits the narrower text viewport. The settings dialog sets the shared
font and point size and caps the column width. The status-bar zoom follows the
focused PDF or the shared Design zoom as appropriate.

Uniform typography starts at 12 pt. It uses left-aligned text and common metrics
through headings, emphasis, superscripts, notes, and captions. Links, list markers,
diff highlighting and other semantic structure remain in place. Turning the mode
off restores each source's paper, typography, reading preferences, and zoom.
The mode and its settings are saved in the BookProof project.

Matching text in matching structure can wrap at the same boundaries. Semantic
synchronization and change navigation can bring reliable matches back into view
after an insertion, deletion or structural difference shifts the following content.
Continuous vertical realignment across those gaps is tracked in
[#353](https://github.com/VasoliChatGPTOrg/BookProof/issues/353).

The GUI test exercises the real Compare ribbon and checks the measured line breaks
and geometry with differently styled original and revised XHTML. The
`compare-typography-captures` Actions artifact contains the production controls
rendered with the mode on and off.
