# 0118. The editor's find box as the classic IDE's

- **Status:** accepted (2026-12-02; the maintainer's report that the box looked broken next to the classic IDE's, and their answers: every scope in the box, stepping through files quietly, Preserve case, history drop-downs, a resize grip and a clear button, everything shared with Find and Replace, a Find Next or Previous menu, Preserve case in Find and Replace too)
- **Date:** 2026-12-02
- **Deciders:** maintainer
- **Builds on:** M56's Quick Find (`FindWidget`: searches off the UI thread, at most 20,000 matches counted), #650 (Find in Files matches a file's whole text, `FindText`)

## Context

The find box (`Ctrl+F`, `Ctrl+H`) drew its controls straight over the code: it is a `Border` subclass, and Avalonia matches the `Border.overlay` style by type, so it never got the floating surfaces' background, border and shadow. Next to the classic IDE's box it looked broken, and it had less: no history, no scope but the document, no Preserve case, a fixed width. Its replacements were written as typed (no `$1`), and its regular expressions missed line breaks in files with Windows line endings.

## Decision

- **Layout** as the classic IDE's box: the replace toggle at the left; the find box holding the count, Clear and the recent searches' chevron, then Find Next, a menu that turns it into Find Previous, and Close; the replace box with its recent replacements, Replace Next and Replace All; then Match case, Match whole word, Use regular expressions, Preserve case (while replacing) and **Look in**. It is styled as the shell's floating surfaces (`StyleKeyOverride`), and its left edge resizes it.
- **One shared state** (`FindOptionsState`, on the shell): what to find, the replacement, the options, the scope, the file types and the histories are the same in every editor's box and in Find and Replace, as in the classic IDE. The histories, the options and the box's width are kept in the shell's state file. Until a scope is chosen, the box looks in the current document and Find and Replace in the solution (or its folder mode equivalent), so opening one doesn't widen the other.
- **Scopes**, narrowest first: Selection (the lines selected when the box opens, followed through edits by anchors), the current document, the open documents, then Find and Replace's scopes and folders. A scope of several files highlights and counts the document's matches as before; past its last match (first, going back) the box asks the shell for the next file of the scope with a match (Find in Files' files, read one at a time off the UI thread, wrapping around), opens it with the match selected and its box open, and comes back around the document when no other file has one. It doesn't fill Find Results. Replace All there is Find and Replace's, with its confirmation, and lists the changes in Find Results.
- **Matching** as Find in Files' (`FindText`): each `\r\n` is matched as `\n`, so `\n`, `\r\n`, `\r?\n`, `$` and `.` behave alike whatever the line endings, offsets mapped back to the document's. Replacements use a regular expression's groups and, with Preserve case, the match's case (all capitals, all small letters, or a capital first), in the document's line endings.

## Consequences

- The box and Find and Replace can't disagree about what is being searched; a scope chosen in one is the other's.
- Stepping into another file reads files until one matches: in a large solution with no other match, Find Next past the last match reads every file of the scope (off the UI thread) before coming back around.
- The Selection scope has no Find in Files equivalent: Find and Replace treats it as the current document.
- Scope names are localized in the box; Find and Replace's Look in still shows them in English (an editable list whose text is the scope).
