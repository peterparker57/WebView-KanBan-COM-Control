# Multi-Select Card Functionality - Implementation Specification

## Overview
Add multi-select functionality to the WebKanBanCOM Kanban board, allowing users to select multiple cards and perform bulk operations (move, delete).

## Requirements

### Selection Mechanism
- **Normal click**: Clear selection, select single card
- **Ctrl+Click**: Toggle individual card in/out of selection
- **Shift+Click**: Select range from last-clicked to current card (within same column)

### Bulk Actions UI
- **Floating action bar**: Appears when 2+ cards selected, shows "N cards selected" with Move dropdown, Delete button, Clear button
- **Right-click context menu**: Shows bulk options for multi-select, single-card options otherwise

### Bulk Drag
- Dragging any selected card moves ALL selected cards to the target column

### Select All
- Per-column "Select All" button in column header

### Keyboard Shortcuts
- **Escape**: Clear selection
- **Delete/Backspace**: Delete selected cards (with confirmation)
- **Ctrl+A**: Select all cards in last-clicked column

---

## Files to Modify

| File | Path |
|------|------|
| Main JavaScript | `wwwroot/controls/webkanbancom/app.js` |
| HTML Template | `wwwroot/controls/webkanbancom/index.html` |
| Kanban CSS | `wwwroot/css/kanban.css` |

---

## Implementation Details

### 1. State Management Changes (`app.js` lines 14-21)

**Current state:**
```javascript
let boardState = {
    columns: [],
    cards: [],
    swimlanes: [],
    swimlanesEnabled: false,
    selectedCardId: null,      // Single selection
    currentFilter: 'all'
};
```

**New state:**
```javascript
let boardState = {
    columns: [],
    cards: [],
    swimlanes: [],
    swimlanesEnabled: false,
    selectedCardIds: new Set(),      // Multi-selection
    lastClickedCardId: null,         // For Shift+Click range
    lastClickedColumnId: null,       // Track column for range
    currentFilter: 'all'
};
```

### 2. Selection Logic (`app.js` - replace lines 449-464)

Replace `selectCard(cardId, columnId)` with:

```javascript
function selectCard(cardId, columnId, event) {
    const isCtrlPressed = event && (event.ctrlKey || event.metaKey);
    const isShiftPressed = event && event.shiftKey;

    if (isCtrlPressed) {
        toggleCardSelection(cardId);
    } else if (isShiftPressed && boardState.lastClickedCardId !== null) {
        selectCardRange(boardState.lastClickedCardId, cardId, columnId);
    } else {
        clearSelection();
        boardState.selectedCardIds.add(cardId);
    }

    boardState.lastClickedCardId = cardId;
    boardState.lastClickedColumnId = columnId;

    updateSelectionVisuals();
    sendSelectionToHost();
}
```

**Add helper functions:**

```javascript
function toggleCardSelection(cardId) {
    if (boardState.selectedCardIds.has(cardId)) {
        boardState.selectedCardIds.delete(cardId);
    } else {
        boardState.selectedCardIds.add(cardId);
    }
}

function selectCardRange(startCardId, endCardId, columnId) {
    const columnCards = boardState.cards
        .filter(c => c.column === columnId)
        .sort((a, b) => a.order - b.order);

    const startIndex = columnCards.findIndex(c => c.id === startCardId);
    const endIndex = columnCards.findIndex(c => c.id === endCardId);

    if (startIndex === -1 || endIndex === -1) {
        boardState.selectedCardIds.add(endCardId);
        return;
    }

    const minIndex = Math.min(startIndex, endIndex);
    const maxIndex = Math.max(startIndex, endIndex);

    for (let i = minIndex; i <= maxIndex; i++) {
        boardState.selectedCardIds.add(columnCards[i].id);
    }
}

function clearSelection() {
    boardState.selectedCardIds.clear();
    boardState.lastClickedCardId = null;
    boardState.lastClickedColumnId = null;
    updateSelectionVisuals();
    hideMultiSelectUI();
}

function selectAllInColumn(columnId) {
    const columnCards = boardState.cards.filter(c => c.column === columnId);
    columnCards.forEach(card => boardState.selectedCardIds.add(card.id));
    updateSelectionVisuals();
    sendSelectionToHost();
}

function updateSelectionVisuals() {
    document.querySelectorAll('.kanban-card').forEach(cardEl => {
        const cardId = parseInt(cardEl.dataset.cardId);
        cardEl.classList.toggle('selected', boardState.selectedCardIds.has(cardId));
    });

    if (boardState.selectedCardIds.size > 1) {
        showMultiSelectUI();
    } else {
        hideMultiSelectUI();
    }
}

function sendSelectionToHost() {
    sendToCSharp('CardsSelected', {
        cardIds: Array.from(boardState.selectedCardIds),
        count: boardState.selectedCardIds.size
    });
}
```

### 3. Update Card Click Handler (`app.js` lines 282-285)

**Change from:**
```javascript
cardEl.onclick = (e) => {
    e.stopPropagation();
    selectCard(card.id, card.column);
};
```

**To:**
```javascript
cardEl.onclick = (e) => {
    e.stopPropagation();
    selectCard(card.id, card.column, e);
};
```

### 4. Update Card Selection Check (`app.js` lines 260-262)

**Change from:**
```javascript
if (card.id === boardState.selectedCardId) {
    cardEl.classList.add('selected');
}
```

**To:**
```javascript
if (boardState.selectedCardIds.has(card.id)) {
    cardEl.classList.add('selected');
}
```

### 5. Bulk Drag and Drop (`app.js` lines 337-413)

**Add variables at module scope:**
```javascript
let draggedCards = [];
let draggedCardIds = [];
```

**Replace `handleDragStart`:**
```javascript
function handleDragStart(e) {
    const cardId = parseInt(e.target.dataset.cardId);
    sourceColumnId = e.target.closest('.kanban-column-content').dataset.columnId;

    if (boardState.selectedCardIds.has(cardId) && boardState.selectedCardIds.size > 1) {
        draggedCardIds = Array.from(boardState.selectedCardIds);
        draggedCards = draggedCardIds.map(id =>
            document.querySelector(`.kanban-card[data-card-id="${id}"]`)
        ).filter(el => el !== null);
    } else {
        draggedCardIds = [cardId];
        draggedCards = [e.target];
    }

    draggedCards.forEach(card => card.classList.add('dragging'));

    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/plain', JSON.stringify(draggedCardIds));

    if (draggedCardIds.length > 1) {
        const dragImage = createMultiDragImage(draggedCardIds.length);
        e.dataTransfer.setDragImage(dragImage, 20, 20);
    }
}

function createMultiDragImage(count) {
    const div = document.createElement('div');
    div.className = 'multi-drag-image';
    div.textContent = `${count} cards`;
    div.style.cssText = `
        position: absolute; top: -1000px; padding: 8px 12px;
        background: #1976d2; color: white; border-radius: 4px; font-weight: bold;
    `;
    document.body.appendChild(div);
    setTimeout(() => div.remove(), 0);
    return div;
}
```

**Replace `handleDragEnd`:**
```javascript
function handleDragEnd(e) {
    draggedCards.forEach(card => {
        if (card) card.classList.remove('dragging');
    });
    document.querySelectorAll('.kanban-column-content').forEach(col => {
        col.classList.remove('drag-over');
    });
    draggedCards = [];
    draggedCardIds = [];
}
```

**Replace `handleDrop`:**
```javascript
function handleDrop(e) {
    e.preventDefault();
    e.currentTarget.classList.remove('drag-over');

    if (draggedCardIds.length === 0) return;

    const targetColumnId = e.currentTarget.dataset.columnId;
    const cards = Array.from(e.currentTarget.querySelectorAll('.kanban-card:not(.dragging)'));
    const afterElement = getDragAfterElement(e.currentTarget, e.clientY);
    let newIndex = afterElement ? cards.indexOf(afterElement) : cards.length;

    if (draggedCardIds.length === 1) {
        // Single card move (existing logic)
        const cardId = draggedCardIds[0];
        const card = boardState.cards.find(c => c.id === cardId);
        const cardEl = document.querySelector(`.kanban-card[data-card-id="${cardId}"]`);

        if (card && cardEl) {
            const prevColumnId = card.column;
            card.column = targetColumnId;
            card.order = newIndex;

            if (afterElement) {
                e.currentTarget.insertBefore(cardEl, afterElement);
            } else {
                e.currentTarget.appendChild(cardEl);
            }

            updateCardOrders(targetColumnId);
            sendToCSharp('CardMoved', {
                cardId, sourceColumnId: prevColumnId, targetColumnId, newIndex
            });
        }
    } else {
        // Bulk move
        moveMultipleCards(draggedCardIds, targetColumnId, newIndex);
    }

    updateColumnCounts();
}
```

**Add bulk move function:**
```javascript
function moveMultipleCards(cardIds, targetColumnId, startIndex) {
    const movedCards = [];

    cardIds.forEach((cardId, offset) => {
        const card = boardState.cards.find(c => c.id === cardId);
        if (card) {
            movedCards.push({
                cardId,
                sourceColumnId: card.column,
                targetColumnId,
                newIndex: startIndex + offset
            });
            card.column = targetColumnId;
            card.order = startIndex + offset;
        }
    });

    updateCardOrders(targetColumnId);
    renderBoard();

    sendToCSharp('CardsMoved', { cards: movedCards, count: movedCards.length });
    clearSelection();
}
```

### 6. Bulk Action Functions

**Add to `app.js`:**
```javascript
function moveSelectedCardsToColumn(targetColumnId) {
    const cardIds = Array.from(boardState.selectedCardIds);
    const columnCards = boardState.cards
        .filter(c => c.column === targetColumnId)
        .sort((a, b) => a.order - b.order);
    moveMultipleCards(cardIds, targetColumnId, columnCards.length);
}

function deleteSelectedCards() {
    const cardIds = Array.from(boardState.selectedCardIds);
    cardIds.forEach(cardId => {
        boardState.cards = boardState.cards.filter(c => c.id !== cardId);
    });
    clearSelection();
    renderBoard();
    sendToCSharp('CardsRemoved', { cardIds, count: cardIds.length });
}
```

### 7. Floating Action Bar (`index.html` - after line 47)

```html
<!-- Multi-Select Action Bar -->
<div id="multiSelectBar" class="multi-select-bar hidden">
    <span class="selection-count">0 cards selected</span>
    <div class="multi-select-actions">
        <div id="moveToDropdown"></div>
        <div id="deleteSelectedButton"></div>
        <div id="clearSelectionButton"></div>
    </div>
</div>
```

**Add initialization in `app.js`:**
```javascript
function initializeMultiSelectBar() {
    if (typeof DevExpress === 'undefined') return;

    $('#moveToDropdown').dxDropDownButton({
        text: 'Move to',
        icon: 'movetofolder',
        dropDownOptions: { width: 180 },
        items: boardState.columns.map(col => ({ id: col.id, text: col.title })),
        displayExpr: 'text',
        keyExpr: 'id',
        onItemClick: (e) => moveSelectedCardsToColumn(e.itemData.id)
    });

    $('#deleteSelectedButton').dxButton({
        text: 'Delete',
        icon: 'trash',
        type: 'danger',
        onClick: () => {
            if (confirm(`Delete ${boardState.selectedCardIds.size} selected cards?`)) {
                deleteSelectedCards();
            }
        }
    });

    $('#clearSelectionButton').dxButton({
        text: 'Clear',
        icon: 'close',
        onClick: clearSelection
    });
}

function showMultiSelectUI() {
    const bar = document.getElementById('multiSelectBar');
    if (bar) {
        bar.classList.remove('hidden');
        bar.querySelector('.selection-count').textContent =
            `${boardState.selectedCardIds.size} cards selected`;
    }
}

function hideMultiSelectUI() {
    const bar = document.getElementById('multiSelectBar');
    if (bar) bar.classList.add('hidden');
}
```

### 8. Context Menu (`app.js`)

```javascript
let contextMenu = null;
let contextMenuTargetCardId = null;

function initializeContextMenu() {
    if (typeof DevExpress === 'undefined') return;

    // Track right-click target
    document.addEventListener('contextmenu', (e) => {
        const cardEl = e.target.closest('.kanban-card');
        contextMenuTargetCardId = cardEl ? parseInt(cardEl.dataset.cardId) : null;
    });

    contextMenu = $('<div>').appendTo('body').dxContextMenu({
        dataSource: [],
        target: '.kanban-card',
        onShowing: (e) => e.component.option('dataSource', getContextMenuItems()),
        onItemClick: handleContextMenuClick
    }).dxContextMenu('instance');
}

function getContextMenuItems() {
    const count = boardState.selectedCardIds.size;

    if (count > 1) {
        return [
            {
                text: `Move ${count} cards to`,
                icon: 'movetofolder',
                items: boardState.columns.map(col => ({
                    text: col.title, action: 'moveTo', columnId: col.id
                }))
            },
            { text: `Delete ${count} cards`, icon: 'trash', action: 'deleteSelected' },
            { text: 'Clear selection', icon: 'close', action: 'clearSelection' }
        ];
    }

    return [
        { text: 'Edit', icon: 'edit', action: 'edit' },
        {
            text: 'Move to',
            icon: 'movetofolder',
            items: boardState.columns.map(col => ({
                text: col.title, action: 'moveTo', columnId: col.id
            }))
        },
        { text: 'Delete', icon: 'trash', action: 'delete' }
    ];
}

function handleContextMenuClick(e) {
    const { action, columnId } = e.itemData;

    switch (action) {
        case 'moveTo':
            if (boardState.selectedCardIds.size > 1) {
                moveSelectedCardsToColumn(columnId);
            } else if (contextMenuTargetCardId) {
                const card = boardState.cards.find(c => c.id === contextMenuTargetCardId);
                if (card) {
                    const prevCol = card.column;
                    card.column = columnId;
                    card.order = boardState.cards.filter(c => c.column === columnId).length;
                    updateCardOrders(columnId);
                    renderBoard();
                    sendToCSharp('CardMoved', {
                        cardId: contextMenuTargetCardId,
                        sourceColumnId: prevCol,
                        targetColumnId: columnId,
                        newIndex: card.order
                    });
                }
            }
            break;
        case 'deleteSelected':
            if (confirm(`Delete ${boardState.selectedCardIds.size} cards?`)) {
                deleteSelectedCards();
            }
            break;
        case 'delete':
            if (contextMenuTargetCardId && confirm('Delete this card?')) {
                removeCard(contextMenuTargetCardId);
            }
            break;
        case 'edit':
            if (contextMenuTargetCardId) {
                const card = boardState.cards.find(c => c.id === contextMenuTargetCardId);
                if (card) showEditCardDialog(card);
            }
            break;
        case 'clearSelection':
            clearSelection();
            break;
    }
}
```

### 9. Column Header Select All (`app.js` - modify `createColumnElement`)

**Change header creation (around line 226-231) from:**
```javascript
const headerEl = document.createElement('div');
headerEl.className = 'kanban-column-header';
headerEl.innerHTML = `
    <span>${column.title}</span>
    <span class="card-count">${columnCards.length}</span>
`;
```

**To:**
```javascript
const headerEl = document.createElement('div');
headerEl.className = 'kanban-column-header';
headerEl.innerHTML = `
    <span>${column.title}</span>
    <div class="column-header-actions">
        <span class="card-count">${columnCards.length}</span>
        <button class="select-all-btn" title="Select all cards in column">
            <svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor">
                <path d="M3 5h2V3c-1.1 0-2 .9-2 2zm0 8h2v-2H3v2zm4 8h2v-2H7v2zM3 9h2V7H3v2zm10-6h-2v2h2V3zm6 0v2h2c0-1.1-.9-2-2-2zM5 21v-2H3c0 1.1.9 2 2 2zm-2-4h2v-2H3v2zM9 3H7v2h2V3zm2 18h2v-2h-2v2zm8-8h2v-2h-2v2zm0 8c1.1 0 2-.9 2-2h-2v2zm0-12h2V7h-2v2zm0 8h2v-2h-2v2zm-4 4h2v-2h-2v2zm0-16h2V3h-2v2zM7 17h10V7H7v10zm2-8h6v6H9V9z"/>
            </svg>
        </button>
    </div>
`;

const selectAllBtn = headerEl.querySelector('.select-all-btn');
selectAllBtn.onclick = (e) => {
    e.stopPropagation();
    selectAllInColumn(column.id);
};
```

### 10. Keyboard Shortcuts (`app.js`)

```javascript
function initializeKeyboardShortcuts() {
    document.addEventListener('keydown', handleKeyboardShortcut);
}

function handleKeyboardShortcut(e) {
    if (isInputFocused()) return;

    if (e.key === 'Escape') {
        clearSelection();
        return;
    }

    if ((e.key === 'Delete' || e.key === 'Backspace') && boardState.selectedCardIds.size > 0) {
        e.preventDefault();
        if (confirm(`Delete ${boardState.selectedCardIds.size} selected card(s)?`)) {
            deleteSelectedCards();
        }
        return;
    }

    if ((e.ctrlKey || e.metaKey) && e.key === 'a') {
        e.preventDefault();
        if (boardState.lastClickedColumnId) {
            selectAllInColumn(boardState.lastClickedColumnId);
        }
        return;
    }
}

function isInputFocused() {
    const el = document.activeElement;
    return el && (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA' || el.isContentEditable);
}
```

### 11. Click-Away Handler (`app.js`)

```javascript
function initializeClickAwayHandler() {
    document.addEventListener('click', (e) => {
        if (!e.target.closest('.kanban-card') &&
            !e.target.closest('.multi-select-bar') &&
            !e.target.closest('.dx-context-menu') &&
            !e.target.closest('.select-all-btn')) {
            clearSelection();
        }
    });
}
```

### 12. Update `initializeControl()` (`app.js` - around line 33-55)

Add new initializations:
```javascript
function initializeControl() {
    try {
        if (CONFIG.debug) {
            console.log('Initializing ' + CONFIG.controlName + ' control');
        }

        initializePriorityFilter();
        initializeAddCardButton();
        initializeMultiSelectBar();      // NEW
        initializeContextMenu();          // NEW
        initializeKeyboardShortcuts();    // NEW
        initializeClickAwayHandler();     // NEW

        loadBoardFromHost();
        sendToCSharp('ControlReady', { controlName: CONFIG.controlName });

    } catch (error) {
        console.error('Error initializing control:', error);
        showError('Failed to initialize control: ' + error.message);
    }
}
```

### 13. CSS Updates (`kanban.css`)

**Add at end of file:**
```css
/* Multi-Select Visual Feedback */
.kanban-card.selected {
    box-shadow: 0 0 0 2px #1976d2;
    background-color: #e3f2fd;
}

/* Multi-Select Action Bar */
.multi-select-bar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    padding: 10px 15px;
    background-color: #1976d2;
    color: white;
    position: fixed;
    bottom: 0;
    left: 0;
    right: 0;
    z-index: 1000;
    box-shadow: 0 -2px 10px rgba(0, 0, 0, 0.2);
    animation: slideUp 0.2s ease-out;
}

@keyframes slideUp {
    from { transform: translateY(100%); opacity: 0; }
    to { transform: translateY(0); opacity: 1; }
}

.multi-select-bar.hidden {
    display: none;
}

.multi-select-bar .selection-count {
    font-weight: 600;
    font-size: 14px;
}

.multi-select-bar .multi-select-actions {
    display: flex;
    gap: 10px;
    align-items: center;
}

/* Column Header Actions */
.column-header-actions {
    display: flex;
    align-items: center;
    gap: 8px;
}

.select-all-btn {
    background: transparent;
    border: none;
    cursor: pointer;
    padding: 4px;
    border-radius: 4px;
    opacity: 0.6;
    transition: opacity 0.2s, background-color 0.2s;
    display: flex;
    align-items: center;
    justify-content: center;
    color: #5e6c84;
}

.select-all-btn:hover {
    opacity: 1;
    background-color: rgba(0, 0, 0, 0.1);
}
```

### 14. Update C# Message Handler (`app.js` - in `onCSharpMessage` switch)

Add cases:
```javascript
case 'SelectCards':
    if (data && data.cardIds) {
        boardState.selectedCardIds = new Set(data.cardIds);
        updateSelectionVisuals();
    }
    break;

case 'ClearSelection':
    clearSelection();
    break;
```

---

## Testing Checklist

- [ ] Single click selects one card, deselects others
- [ ] Ctrl+Click toggles individual cards in/out of selection
- [ ] Shift+Click selects range within same column
- [ ] Shift+Click across columns only selects target card
- [ ] Escape key clears selection
- [ ] Delete key removes selected cards with confirmation
- [ ] Ctrl+A selects all in last-clicked column
- [ ] Dragging selected card moves all selected cards
- [ ] Multi-drag shows "N cards" visual indicator
- [ ] Context menu shows bulk options for multi-select
- [ ] Context menu shows single-card options otherwise
- [ ] Floating action bar appears when 2+ cards selected
- [ ] Floating action bar hides when <2 cards selected
- [ ] "Select All" button selects all cards in that column
- [ ] Move dropdown moves all selected to target column
- [ ] Delete button removes all selected with confirmation
- [ ] Clear button deselects all
- [ ] Clicking outside cards clears selection
- [ ] Selection persists across re-renders
- [ ] C# receives CardsSelected, CardsMoved, CardsRemoved events
