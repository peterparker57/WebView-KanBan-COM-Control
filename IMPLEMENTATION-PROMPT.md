# Implementation Prompt for Card CRUD & Multi-Edit Feature

Copy this prompt into a new Claude Code session:

---

## Prompt

Implement the card CRUD fixes and multi-select editing feature for WebKanBanCOM. Read the plan file first, then execute.

**Plan file:** `C:\Users\pscjo\.claude\plans\binary-swinging-hellman.md`

### Implementation Tasks

**Part A - Fix Existing Dialog Bugs (do these first):**
1. In `wwwroot/controls/webkanbancom/app.js`, fix `showAddCardDialog()` (line ~844) - add `.appendTo('body')` before `.dxPopup()`
2. Fix `showEditCardDialog()` (line ~945) - same fix

**Part B - Add Multi-Select Edit Feature:**
1. Add `<div id="editSelectedButton"></div>` to `index.html` in the multi-select-actions div (line ~54)
2. In `app.js`:
   - Add `MULTI_EDIT_MIXED` constant near top
   - Initialize Edit button in `initializeMultiSelectBar()`
   - Add "Edit X cards" menu item to `getContextMenuItems()` for multi-select case
   - Add `case 'editSelected':` handler in `handleContextMenuClick()`
   - Add three new functions after `showEditCardDialog()`:
     - `computeMultiEditValues()` - detect mixed values across selected cards
     - `showMultiEditDialog()` - dialog with Priority/Color/DueDate, dirty tracking
     - `applyMultiEditChanges()` - apply only changed fields to selected cards

### Execution Instructions

- Use subagents in parallel where tasks are independent
- Part A tasks can run in parallel (two separate file edits)
- Part B step 1 (HTML) can run in parallel with Part B step 2 (JS constant/button init)
- Test after Part A completes before starting Part B
- Reference the existing patterns in `showEditCardDialog()` and `showAddCardDialog()` for dialog structure

### Key Technical Details

- Mixed value sentinel: `const MULTI_EDIT_MIXED = '__MIXED__';`
- Dirty tracking: `{ priority: false, color: false, dueDate: false }` - set to true in `onValueChanged`
- Only update fields where `dirtyFields[field] === true && formData[field] !== MULTI_EDIT_MIXED`
- Send `CardsUpdated` event to C# after bulk update
- Clear selection after successful edit

---

## File Paths

- **Plan:** `C:\Users\pscjo\.claude\plans\binary-swinging-hellman.md`
- **Main JS:** `H:\DevLaptop\WebKanBanCOM\wwwroot\controls\webkanbancom\app.js`
- **HTML:** `H:\DevLaptop\WebKanBanCOM\wwwroot\controls\webkanbancom\index.html`
