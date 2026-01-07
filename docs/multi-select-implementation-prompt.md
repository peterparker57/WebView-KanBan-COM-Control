# Implementation Prompt for New Session

Copy and paste the following into a new Claude Code session:

---

## Prompt

Implement the multi-select card functionality for the WebKanBanCOM Kanban board as specified in `docs/multi-select-implementation-spec.md`.

**Read the spec file first**, then implement the changes. The spec contains complete code snippets and exact line numbers for modifications.

### Implementation Strategy

Use **parallel subagents** where possible to speed up implementation:

1. **Phase 1 - Parallel file modifications**: Launch 3 subagents simultaneously:
   - **Agent 1**: Modify `wwwroot/controls/webkanbancom/app.js` with all JavaScript changes (state, selection logic, drag/drop, bulk actions, keyboard shortcuts, initialization)
   - **Agent 2**: Modify `wwwroot/controls/webkanbancom/index.html` to add the multi-select action bar HTML
   - **Agent 3**: Modify `wwwroot/css/kanban.css` with all new styles

2. **Phase 2 - Integration testing**: After all agents complete, verify the changes work together by reviewing the code for any integration issues.

### Key Files
- Spec: `docs/multi-select-implementation-spec.md`
- JavaScript: `wwwroot/controls/webkanbancom/app.js`
- HTML: `wwwroot/controls/webkanbancom/index.html`
- CSS: `wwwroot/css/kanban.css`

### Success Criteria
- Ctrl+Click toggles card selection
- Shift+Click selects range within column
- Dragging one selected card moves all selected
- Right-click shows context menu with bulk options
- Floating action bar appears for 2+ selections
- Column headers have "Select All" button
- Keyboard shortcuts work (Escape, Delete, Ctrl+A)
- Clicking outside cards clears selection

Run the subagents in parallel to maximize efficiency.
