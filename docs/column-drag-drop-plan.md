# Column Drag-and-Drop Reordering Implementation Plan

## Overview
Add the ability to drag and drop columns to reorder them in the Kanban board, similar to how cards are moved.

## Current State
- Card drag-and-drop uses native HTML5 Drag and Drop API (lines 447-590 in app.js)
- `ReorderColumns()` COM method exists (DispId 304)
- `window.reorderColumns()` JavaScript function exists (lines 1918-1930)
- Database persists `displayOrder` for columns
- **Missing**: Column drag UI, `ColumnReordered` event, message handler

---

## Files to Modify

| File | Location | Change |
|------|----------|--------|
| `IWebKanBanCOMControlEvents.cs` | Line ~152 | Add ColumnReordered event (DispId 24) |
| `WebKanBanCOMControl.cs` | Line ~95 | Add event delegate |
| `WebKanBanCOMControl.cs` | Line ~392 | Add message handler case |
| `WebKanBanCOMControl.cs` | New method | Add HandleColumnReordered method |
| `wwwroot/controls/webkanbancom/app.js` | Line ~25 | Add draggedColumnId state variable |
| `wwwroot/controls/webkanbancom/app.js` | Line ~311 | Add draggable to column header |
| `wwwroot/controls/webkanbancom/app.js` | Line ~590 | Add column drag handler functions |
| `wwwroot/css/kanban.css` | End of file | Add column drag styles |

---

## Implementation Details

### 1. Add `ColumnReordered` Event to COM Interface
**File:** `IWebKanBanCOMControlEvents.cs`

Add after line 150 (after WipLimitExceeded event):
```csharp
/// <summary>
/// Fired when columns are reordered via drag-and-drop.
/// </summary>
/// <param name="columnIdsJson">JSON array of column IDs in new order</param>
[DispId(24)]
void ColumnReordered(string columnIdsJson);
```

---

### 2. Add Message Handler and Event in C#
**File:** `WebKanBanCOMControl.cs`

**2a.** Add event delegate field (in Fields region ~line 95):
```csharp
public delegate void ColumnReorderedHandler(string columnIdsJson);
public event ColumnReorderedHandler ColumnReordered;
```

**2b.** Add case in `HandleWebMessage()` switch (after line 392, after ColumnCollapsed case):
```csharp
case "ColumnReordered":
    HandleColumnReordered(msg.data);
    break;
```

**2c.** Add handler method (add near other HandleColumn* methods):
```csharp
private void HandleColumnReordered(Dictionary<string, object> data)
{
    if (data == null || !data.ContainsKey("columnIds")) return;

    var columnIdsJson = data["columnIds"]?.ToString();
    if (string.IsNullOrEmpty(columnIdsJson)) return;

    var columnIds = JsonConvert.DeserializeObject<List<string>>(columnIdsJson);
    if (columnIds == null) return;

    // Update internal column order
    for (int i = 0; i < columnIds.Count; i++)
    {
        var column = _columns.Find(c => c.id == columnIds[i]);
        if (column != null) column.displayOrder = i;
    }
    _columns.Sort((a, b) => a.displayOrder.CompareTo(b.displayOrder));

    // Fire event to Clarion
    ColumnReordered?.Invoke(JsonConvert.SerializeObject(columnIds));
}
```

---

### 3. Implement Column Drag-and-Drop in JavaScript
**File:** `wwwroot/controls/webkanbancom/app.js`

**3a.** Add state variable (near line 25 with other state vars like `draggedCardIds`):
```javascript
let draggedColumnId = null;
```

**3b.** Update `createColumnElement()` function (line 271) - make header draggable.
After line 317 where `headerEl` styling is set, add:
```javascript
// Make column header draggable for reordering
headerEl.draggable = true;
headerEl.addEventListener('dragstart', handleColumnDragStart);
headerEl.addEventListener('dragend', handleColumnDragEnd);
```

Also add to columnEl (column as drop target), before `columnEl.appendChild(headerEl)`:
```javascript
// Column as drop target for reordering
columnEl.addEventListener('dragover', handleColumnDragOver);
columnEl.addEventListener('dragenter', handleColumnDragEnter);
columnEl.addEventListener('dragleave', handleColumnDragLeave);
columnEl.addEventListener('drop', handleColumnDrop);
```

**3c.** Add column drag handlers (add after card drag handlers around line 590):
```javascript
// ============================================
// Column Drag-and-Drop Handlers
// ============================================

function handleColumnDragStart(e) {
    // Only handle if not dragging a card
    if (e.target.closest('.kanban-card')) return;

    const columnEl = e.target.closest('.kanban-column');
    if (!columnEl) return;

    draggedColumnId = columnEl.dataset.columnId;
    columnEl.classList.add('column-dragging');
    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/column', draggedColumnId);
}

function handleColumnDragEnd(e) {
    draggedColumnId = null;
    document.querySelectorAll('.kanban-column').forEach(col => {
        col.classList.remove('column-dragging', 'column-drag-over');
    });
}

function handleColumnDragOver(e) {
    if (!draggedColumnId) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = 'move';
}

function handleColumnDragEnter(e) {
    if (!draggedColumnId) return;
    const columnEl = e.target.closest('.kanban-column');
    if (columnEl && columnEl.dataset.columnId !== draggedColumnId) {
        columnEl.classList.add('column-drag-over');
    }
}

function handleColumnDragLeave(e) {
    const columnEl = e.target.closest('.kanban-column');
    if (columnEl && !columnEl.contains(e.relatedTarget)) {
        columnEl.classList.remove('column-drag-over');
    }
}

function handleColumnDrop(e) {
    if (!draggedColumnId) return;
    e.preventDefault();

    const targetColumnEl = e.target.closest('.kanban-column');
    if (!targetColumnEl) return;

    const targetColumnId = targetColumnEl.dataset.columnId;
    if (targetColumnId === draggedColumnId) return;

    // Find positions
    const draggedIndex = boardState.columns.findIndex(c => c.id === draggedColumnId);
    const targetIndex = boardState.columns.findIndex(c => c.id === targetColumnId);

    if (draggedIndex === -1 || targetIndex === -1) return;

    // Reorder columns array
    const [movedColumn] = boardState.columns.splice(draggedIndex, 1);
    boardState.columns.splice(targetIndex, 0, movedColumn);

    // Update displayOrder
    boardState.columns.forEach((col, idx) => col.displayOrder = idx);

    // Re-render and notify C#
    renderBoard();

    const columnIds = boardState.columns.map(c => c.id);
    sendToCSharp('ColumnReordered', { columnIds: JSON.stringify(columnIds) });

    // Cleanup
    draggedColumnId = null;
}
```

---

### 4. Add CSS for Column Dragging
**File:** `wwwroot/css/kanban.css`

Add at end of file:
```css
/* ============================================
   Column Drag-and-Drop
   ============================================ */

.kanban-column-header {
    cursor: grab;
}

.kanban-column-header:active {
    cursor: grabbing;
}

.kanban-column.column-dragging {
    opacity: 0.5;
    transform: rotate(1deg);
}

.kanban-column.column-drag-over {
    border-left: 3px solid #1976d2;
    margin-left: -3px;
}
```

---

## Testing Checklist

- [ ] Drag column header to reorder columns
- [ ] Visual feedback shows during drag (opacity, rotation)
- [ ] Drop target shows left border indicator
- [ ] Column positions persist after page refresh (SaveDatabase/LoadDatabase)
- [ ] ColumnReordered event fires in Clarion with new order
- [ ] Card drag-and-drop still works correctly (no interference)
- [ ] Collapsed columns can be dragged
- [ ] Build succeeds with no errors
