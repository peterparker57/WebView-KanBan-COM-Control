# Prompt for New Session

Copy and paste this prompt to implement column drag-and-drop:

---

## Task: Implement Column Drag-and-Drop Reordering

I need you to implement column drag-and-drop reordering for the WebKanBanCOM control. The detailed implementation plan is in `docs/column-drag-drop-plan.md`.

**Project:** `H:\DevLaptop\WebKanBanCOM`

### Instructions

1. **Read the plan first:** `docs/column-drag-drop-plan.md`

2. **Use subagents in parallel** to implement the changes across all 4 files simultaneously:
   - **Agent 1 (C# Interface):** Add `ColumnReordered` event to `IWebKanBanCOMControlEvents.cs`
   - **Agent 2 (C# Handler):** Add message handler and event delegate to `WebKanBanCOMControl.cs`
   - **Agent 3 (JavaScript):** Add drag handlers to `wwwroot/controls/webkanbancom/app.js`
   - **Agent 4 (CSS):** Add drag styles to `wwwroot/css/kanban.css`

3. **After all changes are complete**, build the project using the WebView2 build skill:
   ```
   /ClarionCOM -> WebView2 COM -> Build existing project
   ```

4. **Verify** the build succeeds and report any errors.

### Key Implementation Points

- The column **header** should be draggable (not the entire column)
- Use the same HTML5 Drag and Drop API pattern as card dragging
- Send `ColumnReordered` message to C# after reordering
- C# should fire `ColumnReordered` event to notify Clarion
- Add visual feedback CSS (grab cursor, opacity during drag, border indicator on drop target)

### Files to Modify

| File | Change |
|------|--------|
| `IWebKanBanCOMControlEvents.cs` | Add ColumnReordered event (DispId 24) |
| `WebKanBanCOMControl.cs` | Add event delegate, message handler case, HandleColumnReordered method |
| `wwwroot/controls/webkanbancom/app.js` | Add draggedColumnId state, column drag event handlers |
| `wwwroot/css/kanban.css` | Add column drag styles |

Please proceed with the implementation using parallel subagents where possible.
