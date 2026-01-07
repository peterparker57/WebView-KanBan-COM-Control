# Task: Add "Previous Column" Option for WIP Limit Exceeded Automation

## Overview
Add a "Previous Column" option to the "Move to column" action dropdown in automation rules. When the "When WIP limit exceeded" trigger fires, selecting "Previous Column" will return the card to the column it was dragged from - immediately on drop (before card visually enters the column).

## Background
- The `on_wip_exceeded` trigger is defined in the code but **never actually called** - it needs to be wired up
- Source column (`oldColumnId`) is already tracked and passed to `executeAutomationRules()`
- All changes are in a single file: `wwwroot/controls/webkanbancom/app.js`

## Implementation Steps

### Step 1: Add "Previous Column" Option to Dropdown
**Location:** Lines ~2256-2259 (where `move_to_column` dropdown is populated)

Add a special "(Previous Column)" option with reserved ID `__previous__` at the top of the column list:

```javascript
} else if (e.value === 'move_to_column') {
    const columnOptions = [
        { id: '__previous__', text: '(Previous Column)' },
        ...boardState.columns
            .filter(c => c.id !== column.id)
            .map(c => ({ id: c.id, text: c.title }))
    ];
    valueField.option('items', columnOptions);
}
```

### Step 2: Handle "Previous Column" in Action Execution
**Location:** Lines ~2355-2361 (in `executeAutomationRules()` switch statement)

Modify the `move_to_column` case to resolve `__previous__` to `oldColumnId`:

```javascript
case 'move_to_column':
    let targetColumn = config.value;
    // Handle "Previous Column" special value
    if (targetColumn === '__previous__' && oldColumnId) {
        targetColumn = oldColumnId;
    }
    if (targetColumn && targetColumn !== card.column) {
        card.column = targetColumn;
        executeAutomationRules(card, 'on_enter', newColumnId, targetColumn);
    }
    break;
```

### Step 3: Wire Up WIP Exceeded Trigger in handleDrop()
**Location:** Lines ~559-580 in `handleDrop()` function

Insert WIP check **between state update (line ~562) and DOM move (line ~564)**. This ensures:
- Card state is updated so WIP count is accurate
- DOM hasn't moved yet, so card visually stays in source column if rejected

Insert this code after `card.order = newIndex;` and before the `if (afterElement)` block:

```javascript
// Check WIP limit BEFORE DOM move
if (prevColumnId !== targetColumnId) {
    const targetColumn = boardState.columns.find(c => c.id === targetColumnId);
    if (targetColumn && targetColumn.wipLimit > 0) {
        const currentCount = boardState.cards.filter(c => c.column === targetColumnId).length;
        if (currentCount > targetColumn.wipLimit) {
            // Execute WIP exceeded automation (may move card back)
            executeAutomationRules(card, 'on_wip_exceeded', prevColumnId, targetColumnId);

            // If automation moved card back, abort the visual move
            if (card.column !== targetColumnId) {
                // Card was rejected by automation - show notification
                DevExpress.ui.notify({
                    message: `Card returned to previous column: WIP limit exceeded in "${targetColumn.title}"`,
                    type: 'warning',
                    displayTime: 3000
                });

                updateColumnCounts();
                // No sendToCSharp needed - card never actually moved
                return; // Exit early - card stays in source column
            }
        }
    }
}
```

### Step 4: Handle Multi-Card Moves
**Location:** Lines ~820-849 in `moveMultipleCards()` function

Apply the same WIP exceeded check logic for bulk card movements. For each card being moved, check if adding it would exceed WIP limit and execute automation rules.

### Step 5: Update Rule Display Text
**Location:** Where rules are rendered in the automation rules list

When displaying rules, resolve `__previous__` to show "(Previous Column)" text instead of the raw ID.

## Testing Checklist
- [ ] Create a column with WIP limit of 2
- [ ] Add automation rule: Trigger="When WIP limit exceeded", Action="Move to column", Value="Previous Column"
- [ ] Add 2 cards to the column (at limit)
- [ ] Drag a 3rd card into the column
- [ ] Verify card is immediately returned to its source column (never visually enters target)
- [ ] Verify notification appears
- [ ] Test with multi-card selection
- [ ] Verify rule displays correctly as "(Previous Column)" in the rules list
