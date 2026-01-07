// WebKanBanCOM Control JavaScript
// Feature-rich Kanban board with drag-and-drop, priorities, colors, due dates, swimlanes

(function() {
    'use strict';

    // Configuration
    const CONFIG = {
        controlName: 'WebKanBanCOM',
        debug: true
    };

    // Board state
    let boardState = {
        columns: [],
        cards: [],
        swimlanes: [],
        swimlanesEnabled: false,
        selectedCardIds: new Set(),      // Multi-selection
        lastClickedCardId: null,         // For Shift+Click range
        lastClickedColumnId: null,       // Track column for range
        currentFilter: 'all',
        currentLabelFilters: [],         // Multi-select label filters (array of label IDs)
        currentPastDueFilter: false,     // Past due filter on/off
        filterBehavior: 'greyout',       // 'greyout' or 'hide' non-matching cards
        columnSettingsPopup: null,       // Track the popup instance
        currentBoardId: null,
        currentBoardName: 'Default Board',
        boards: [],
        labels: [],                      // Board labels
        priorities: [],                  // Custom priorities
        searchQuery: '',                 // Current search query
        allSalespeople: [],              // All salespeople (for board settings)
        boardSalespeople: []             // Salespeople assigned to current board
    };

    // Multi-edit placeholder for mixed values
    const MULTI_EDIT_MIXED = '__MIXED__';

    // Default priorities (used when no custom priorities exist)
    const DEFAULT_PRIORITIES = [
        { id: 'high', name: 'High', color: '#c62828', bgColor: '#ffebee', order: 1 },
        { id: 'normal', name: 'Normal', color: '#ef6c00', bgColor: '#fff3e0', order: 2 },
        { id: 'low', name: 'Low', color: '#2e7d32', bgColor: '#e8f5e9', order: 3 }
    ];

    // Legacy priority configuration (kept for backwards compatibility)
    const PRIORITIES = {
        high: { label: 'High', color: '#c62828', bgColor: '#ffebee' },
        normal: { label: 'Normal', color: '#ef6c00', bgColor: '#fff3e0' },
        low: { label: 'Low', color: '#2e7d32', bgColor: '#e8f5e9' }
    };

    // Priority popover variables
    let priorityPopover = null;
    let priorityPopoverCardId = null;

    // Due date popover variables
    let dueDatePopover = null;
    let dueDatePopoverCardId = null;

    // Module-scope variables for multi-select
    let draggedCards = [];
    let draggedCardIds = [];
    let draggedColumnId = null;
    let contextMenu = null;
    let contextMenuTargetCardId = null;

    // Lasso selection state
    let lassoState = {
        active: false,
        rectElement: null,
        startX: 0,
        startY: 0,
        currentX: 0,
        currentY: 0,
        previewCardIds: new Set()
    };
    let lassoJustEnded = false;

    // Order sidebar state
    let orderSidebarState = {
        isOpen: false,
        currentCardId: null
    };

    /**
     * Seed default priorities if none exist
     */
    function seedDefaultPriorities() {
        if (boardState.priorities.length === 0) {
            boardState.priorities = JSON.parse(JSON.stringify(DEFAULT_PRIORITIES));
            if (CONFIG.debug) {
                console.log('Seeded default priorities');
            }
        }
    }

    /**
     * Lighten a color for background usage
     */
    function lightenColor(color, factor) {
        const hex = color.replace('#', '');
        const r = Math.round(parseInt(hex.slice(0, 2), 16) * (1 - factor) + 255 * factor);
        const g = Math.round(parseInt(hex.slice(2, 4), 16) * (1 - factor) + 255 * factor);
        const b = Math.round(parseInt(hex.slice(4, 6), 16) * (1 - factor) + 255 * factor);
        return `#${r.toString(16).padStart(2, '0')}${g.toString(16).padStart(2, '0')}${b.toString(16).padStart(2, '0')}`;
    }

    /**
     * Get priority configuration by ID
     */
    function getPriority(priorityId) {
        // Try to find in dynamic priorities
        const priority = boardState.priorities.find(p => p.id === priorityId);
        if (priority) {
            return {
                value: priority.id,
                label: priority.name,
                color: priority.color,
                bgColor: priority.bgColor || lightenColor(priority.color, 0.9)
            };
        }
        // Fallback to legacy PRIORITIES for backwards compatibility
        if (PRIORITIES[priorityId]) {
            return {
                value: priorityId,
                label: PRIORITIES[priorityId].label,
                color: PRIORITIES[priorityId].color,
                bgColor: PRIORITIES[priorityId].bgColor
            };
        }
        // Default to first priority or normal
        const defaultPriority = boardState.priorities[0] || DEFAULT_PRIORITIES[1];
        return {
            value: defaultPriority.id,
            label: defaultPriority.name,
            color: defaultPriority.color,
            bgColor: defaultPriority.bgColor
        };
    }

    /**
     * Update priority filter dropdown options
     */
    function updatePriorityFilterOptions() {
        const selectBox = $('#priorityFilter').dxSelectBox('instance');
        if (!selectBox) return;

        // Sort priorities by order before building filter items
        const sortedPriorities = [...boardState.priorities].sort((a, b) => (a.order || 0) - (b.order || 0));
        const filterItems = [{ id: 'all', text: 'All Priorities' }].concat(
            sortedPriorities.map(p => ({ id: p.id, text: p.name + ' Priority' }))
        );

        selectBox.option('items', filterItems);
    }

    /**
     * Handle lasso selection start
     */
    function handleLassoStart(e) {
        // Only trigger on left mouse button
        if (e.button !== 0) return;

        // Don't start lasso if clicking on a card
        if (e.target.closest('.kanban-card')) return;

        // Don't start lasso if clicking on column header
        if (e.target.closest('.kanban-column-header')) return;

        // Don't start lasso if clicking on buttons or interactive elements
        if (e.target.closest('button') || e.target.closest('.dx-widget')) return;

        // Don't start if already dragging cards
        if (draggedCards.length > 0) return;

        const board = document.getElementById('kanbanBoard');

        // Initialize lasso state
        lassoState = {
            active: true,
            rectElement: null,
            startX: e.clientX,
            startY: e.clientY,
            currentX: e.clientX,
            currentY: e.clientY,
            previewCardIds: new Set()
        };

        // Create lasso rectangle element
        const lassoRect = document.createElement('div');
        lassoRect.className = 'lasso-selection-rect';
        lassoRect.style.left = e.clientX + 'px';
        lassoRect.style.top = e.clientY + 'px';
        lassoRect.style.width = '0px';
        lassoRect.style.height = '0px';
        document.body.appendChild(lassoRect);
        lassoState.rectElement = lassoRect;

        // Add active class to board
        board.classList.add('lasso-active');

        // Prevent default to avoid text selection
        e.preventDefault();
    }

    /**
     * Handle lasso selection movement
     */
    function handleLassoMove(e) {
        if (!lassoState.active) return;

        const { startX, startY, rectElement } = lassoState;

        // Update current position
        lassoState.currentX = e.clientX;
        lassoState.currentY = e.clientY;

        // Calculate rectangle bounds (handle negative drag directions)
        const left = Math.min(startX, e.clientX);
        const top = Math.min(startY, e.clientY);
        const width = Math.abs(e.clientX - startX);
        const height = Math.abs(e.clientY - startY);

        // Update lasso rectangle position and size
        rectElement.style.left = left + 'px';
        rectElement.style.top = top + 'px';
        rectElement.style.width = width + 'px';
        rectElement.style.height = height + 'px';

        // Update preview selection
        updateLassoPreview(left, top, width, height);

        e.preventDefault();
    }

    /**
     * Update which cards are previewed during lasso
     */
    function updateLassoPreview(lassoLeft, lassoTop, lassoWidth, lassoHeight) {
        const { previewCardIds } = lassoState;

        // Get lasso bounds
        const lassoRight = lassoLeft + lassoWidth;
        const lassoBottom = lassoTop + lassoHeight;

        // Clear previous preview
        previewCardIds.forEach(cardId => {
            const cardEl = document.querySelector(`.kanban-card[data-card-id="${cardId}"]`);
            if (cardEl) cardEl.classList.remove('lasso-preview');
        });
        previewCardIds.clear();

        // Check intersection with each card
        const cards = document.querySelectorAll('.kanban-card');
        cards.forEach(cardEl => {
            // Skip filtered-out cards
            if (cardEl.classList.contains('filtered-out')) return;

            // Get card bounds (viewport coordinates)
            const cardRect = cardEl.getBoundingClientRect();

            // Check intersection (AABB collision)
            const intersects = !(
                lassoRight < cardRect.left ||
                lassoLeft > cardRect.right ||
                lassoBottom < cardRect.top ||
                lassoTop > cardRect.bottom
            );

            if (intersects) {
                const cardId = parseInt(cardEl.dataset.cardId);
                previewCardIds.add(cardId);
                cardEl.classList.add('lasso-preview');
            }
        });
    }

    /**
     * Handle lasso selection end
     */
    function handleLassoEnd(e) {
        if (!lassoState.active) return;

        const { previewCardIds, startX, startY, currentX, currentY } = lassoState;
        const isCtrlPressed = e.ctrlKey || e.metaKey;

        // Only select if we actually dragged (not just a click)
        const dragDistance = Math.abs(currentX - startX) + Math.abs(currentY - startY);

        if (dragDistance > 5 && previewCardIds.size > 0) {
            // Set flag to prevent click-away from clearing selection
            lassoJustEnded = true;
            setTimeout(() => { lassoJustEnded = false; }, 100);

            // Apply selection
            if (!isCtrlPressed) {
                // Replace selection
                clearSelection();
            }

            // Add lasso-selected cards to selection
            previewCardIds.forEach(cardId => {
                boardState.selectedCardIds.add(cardId);
            });

            // Update last clicked for potential shift-click range selection
            if (previewCardIds.size > 0) {
                const firstCard = boardState.cards.find(c => previewCardIds.has(c.id));
                if (firstCard) {
                    boardState.lastClickedColumnId = firstCard.column;
                    boardState.lastClickedCardId = firstCard.id;
                }
            }

            updateSelectionVisuals();
            sendSelectionToHost();
        }

        // Cleanup
        cleanupLasso();
    }

    /**
     * Cleanup lasso state and elements
     */
    function cleanupLasso() {
        const { rectElement } = lassoState;

        // Remove lasso rectangle
        if (rectElement && rectElement.parentNode) {
            rectElement.parentNode.removeChild(rectElement);
        }

        // Remove preview class from all cards
        document.querySelectorAll('.kanban-card.lasso-preview').forEach(card => {
            card.classList.remove('lasso-preview');
        });

        // Remove active class from board
        const board = document.getElementById('kanbanBoard');
        if (board) {
            board.classList.remove('lasso-active');
        }

        // Reset lasso state
        lassoState = {
            active: false,
            rectElement: null,
            startX: 0,
            startY: 0,
            currentX: 0,
            currentY: 0,
            previewCardIds: new Set()
        };
    }

    /**
     * Initialize the control
     */
    function initializeControl() {
        try {
            if (CONFIG.debug) {
                console.log('Initializing ' + CONFIG.controlName + ' control');
            }

            // Initialize filter button and popup
            initializeFilterButton();

            // Initialize search
            initializeSearch();

            // Initialize add button dropdown
            initializeAddButton();

            // Initialize custom fields button
            initializeCustomFieldsButton();

            // Load initial board data from C#
            loadBoardFromHost();

            // Initialize multi-select features
            initializeMultiSelectBar();
            initializeContextMenu();
            initializePriorityPopover();
            initializeDueDatePopover();
            initializeKeyboardShortcuts();
            initializeClickAwayHandler();

            // Initialize lasso selection
            const board = document.getElementById('kanbanBoard');
            if (board) {
                board.addEventListener('mousedown', handleLassoStart);
            }
            document.addEventListener('mousemove', handleLassoMove);
            document.addEventListener('mouseup', handleLassoEnd);

            // Notify C# that control is ready
            sendToCSharp('ControlReady', { controlName: CONFIG.controlName });

        } catch (error) {
            console.error('Error initializing control:', error);
            showError('Failed to initialize control: ' + error.message);
        }
    }

    /**
     * Initialize filter button in toolbar
     */
    function initializeFilterButton() {
        const filterBtn = document.getElementById('filterBtn');
        if (!filterBtn) return;

        // Ensure priorities are seeded
        seedDefaultPriorities();

        filterBtn.addEventListener('click', function(e) {
            e.stopPropagation();
            showFilterPopup(filterBtn);
        });

        // Initialize badge
        updateFilterBadge();
    }

    /**
     * Show filter popup anchored to filter button
     */
    function showFilterPopup(anchorElement) {
        if (typeof DevExpress === 'undefined') {
            console.warn('DevExtreme not loaded');
            return;
        }

        // Create popup container
        const popupContainer = document.createElement('div');
        popupContainer.id = 'filterPopup';

        // Sort priorities by order
        const sortedPriorities = [...boardState.priorities].sort((a, b) => (a.order || 0) - (b.order || 0));

        // Sort labels alphabetically
        const sortedLabels = [...boardState.labels].sort((a, b) =>
            a.name.localeCompare(b.name, undefined, { sensitivity: 'base' })
        );

        // Build popup content
        popupContainer.innerHTML = `
            <div class="filter-popup-content">
                <!-- Priority Section -->
                <div class="filter-popup-section">
                    <div class="filter-section-header">
                        <span class="filter-section-title">Priority</span>
                        <button class="filter-manage-btn" id="managePrioritiesBtn" title="Manage Priorities">
                            <i class="dx-icon dx-icon-edit"></i>
                        </button>
                    </div>
                    <div class="filter-priority-options" id="priorityOptions">
                        <label class="filter-radio-option">
                            <input type="radio" name="priorityFilter" value="all" ${boardState.currentFilter === 'all' ? 'checked' : ''}>
                            <span>All Priorities</span>
                        </label>
                        ${sortedPriorities.map(p => `
                            <label class="filter-radio-option">
                                <input type="radio" name="priorityFilter" value="${escapeHtml(p.id)}" ${boardState.currentFilter === p.id ? 'checked' : ''}>
                                <span class="priority-indicator" style="background-color: ${escapeHtml(p.color)}"></span>
                                <span>${escapeHtml(p.name)}</span>
                            </label>
                        `).join('')}
                    </div>
                </div>

                <!-- Labels Section -->
                <div class="filter-popup-section">
                    <div class="filter-section-header">
                        <span class="filter-section-title">Labels</span>
                        <button class="filter-manage-btn" id="manageLabelsBtn" title="Manage Labels">
                            <i class="dx-icon dx-icon-edit"></i>
                        </button>
                    </div>
                    <div class="filter-label-options" id="labelOptions">
                        ${sortedLabels.length === 0 ? '<span class="filter-no-items">No labels defined</span>' : ''}
                        ${sortedLabels.map(l => `
                            <label class="filter-checkbox-option">
                                <input type="checkbox" name="labelFilter" value="${escapeHtml(l.id)}" ${boardState.currentLabelFilters.includes(l.id) ? 'checked' : ''}>
                                <span class="label-color-box" style="background-color: ${escapeHtml(l.colorHex)}"></span>
                                <span>${escapeHtml(l.name)}</span>
                            </label>
                        `).join('')}
                    </div>
                </div>

                <!-- Past Due Section -->
                <div class="filter-popup-section">
                    <div class="filter-section-header">
                        <span class="filter-section-title">Due Date</span>
                    </div>
                    <label class="filter-checkbox-option">
                        <input type="checkbox" id="pastDueFilter" ${boardState.currentPastDueFilter ? 'checked' : ''}>
                        <span>Show only past due cards</span>
                    </label>
                </div>

                <!-- Filter Behavior Section -->
                <div class="filter-popup-section filter-behavior-section">
                    <div class="filter-section-header">
                        <span class="filter-section-title">Non-matching cards</span>
                    </div>
                    <div class="filter-behavior-options">
                        <label class="filter-radio-option">
                            <input type="radio" name="filterBehavior" value="greyout" ${boardState.filterBehavior === 'greyout' ? 'checked' : ''}>
                            <span>Grey out</span>
                        </label>
                        <label class="filter-radio-option">
                            <input type="radio" name="filterBehavior" value="hide" ${boardState.filterBehavior === 'hide' ? 'checked' : ''}>
                            <span>Hide</span>
                        </label>
                    </div>
                </div>

                <!-- Clear Filters Button -->
                <div class="filter-popup-actions">
                    <button id="clearAllFiltersBtn" class="filter-clear-btn">Clear All Filters</button>
                </div>
            </div>
        `;

        document.body.appendChild(popupContainer);

        // Create DevExtreme popup
        const popup = $('#filterPopup').dxPopup({
            title: 'Filters',
            showTitle: true,
            width: 280,
            height: 'auto',
            maxHeight: '80vh',
            showCloseButton: true,
            dragEnabled: false,
            shading: false,
            position: {
                my: 'top left',
                at: 'bottom left',
                of: anchorElement,
                offset: '0 5'
            },
            onShown: function(e) {
                // Attach event handlers after popup is fully rendered
                // DevExtreme moves content into its own container, so we must query from the popup's content element
                const contentEl = e.component.content().get(0);
                attachFilterEventHandlers(contentEl, e.component);
            },
            onHidden: function() {
                popupContainer.remove();
            }
        }).dxPopup('instance');

        popup.show();
    }

    /**
     * Attach event handlers to filter popup elements
     * Called from onShown to ensure elements are in their final DOM position
     */
    function attachFilterEventHandlers(contentElement, popupInstance) {
        // Priority radio buttons
        contentElement.querySelectorAll('input[name="priorityFilter"]').forEach(radio => {
            radio.addEventListener('change', function() {
                boardState.currentFilter = this.value;
                applyAllFilters();
                updateFilterBadge();
            });
        });

        // Label checkboxes
        contentElement.querySelectorAll('input[name="labelFilter"]').forEach(checkbox => {
            checkbox.addEventListener('change', function() {
                if (this.checked) {
                    if (!boardState.currentLabelFilters.includes(this.value)) {
                        boardState.currentLabelFilters.push(this.value);
                    }
                } else {
                    boardState.currentLabelFilters = boardState.currentLabelFilters.filter(id => id !== this.value);
                }
                applyAllFilters();
                updateFilterBadge();
            });
        });

        // Past due checkbox
        const pastDueCheckbox = contentElement.querySelector('#pastDueFilter');
        if (pastDueCheckbox) {
            pastDueCheckbox.addEventListener('change', function() {
                boardState.currentPastDueFilter = this.checked;
                applyAllFilters();
                updateFilterBadge();
            });
        }

        // Filter behavior radios
        contentElement.querySelectorAll('input[name="filterBehavior"]').forEach(radio => {
            radio.addEventListener('change', function() {
                boardState.filterBehavior = this.value;
                applyAllFilters();
            });
        });

        // Manage priorities button
        const managePrioritiesBtn = contentElement.querySelector('#managePrioritiesBtn');
        if (managePrioritiesBtn) {
            managePrioritiesBtn.addEventListener('click', function() {
                popupInstance.hide();
                showPriorityManagerDialog();
            });
        }

        // Manage labels button
        const manageLabelsBtn = contentElement.querySelector('#manageLabelsBtn');
        if (manageLabelsBtn) {
            manageLabelsBtn.addEventListener('click', function() {
                popupInstance.hide();
                showLabelManagerDialog();
            });
        }

        // Clear all filters button
        const clearBtn = contentElement.querySelector('#clearAllFiltersBtn');
        if (clearBtn) {
            clearBtn.addEventListener('click', function() {
                boardState.currentFilter = 'all';
                boardState.currentLabelFilters = [];
                boardState.currentPastDueFilter = false;
                // Don't reset filterBehavior - that's a preference

                // Update UI
                contentElement.querySelector('input[name="priorityFilter"][value="all"]').checked = true;
                contentElement.querySelectorAll('input[name="labelFilter"]').forEach(cb => cb.checked = false);
                if (pastDueCheckbox) pastDueCheckbox.checked = false;

                applyAllFilters();
                updateFilterBadge();
            });
        }
    }

    /**
     * Apply all filters (priority, labels, past due) with configurable behavior
     */
    function applyAllFilters() {
        const today = new Date();
        today.setHours(0, 0, 0, 0);

        document.querySelectorAll('.kanban-card').forEach(cardEl => {
            const cardId = parseInt(cardEl.dataset.cardId);
            const card = boardState.cards.find(c => c.id === cardId);

            if (!card) return;

            let matchesFilter = true;

            // Priority filter
            if (boardState.currentFilter !== 'all' && card.priority !== boardState.currentFilter) {
                matchesFilter = false;
            }

            // Label filter (multi-select - card must have ANY of selected labels)
            if (matchesFilter && boardState.currentLabelFilters.length > 0) {
                const cardLabels = card.labelIds || [];
                if (!boardState.currentLabelFilters.some(id => cardLabels.includes(id))) {
                    matchesFilter = false;
                }
            }

            // Past due filter
            if (matchesFilter && boardState.currentPastDueFilter) {
                if (!card.dueDate) {
                    matchesFilter = false; // No due date = not past due
                } else {
                    const dueDate = new Date(card.dueDate);
                    dueDate.setHours(0, 0, 0, 0);
                    if (dueDate >= today) {
                        matchesFilter = false; // Not past due
                    }
                }
            }

            // Apply filter behavior
            cardEl.classList.remove('filtered-out', 'filter-hidden');
            if (!matchesFilter) {
                if (boardState.filterBehavior === 'hide') {
                    cardEl.classList.add('filter-hidden');
                } else {
                    cardEl.classList.add('filtered-out');
                }
            }
        });

        updateFilterBadge();
    }

    /**
     * Update filter badge to show count of active filters
     */
    function updateFilterBadge() {
        const badge = document.getElementById('filterBadge');
        if (!badge) return;

        let count = 0;
        if (boardState.currentFilter !== 'all') count++;
        if (boardState.currentLabelFilters.length > 0) count++;
        if (boardState.currentPastDueFilter) count++;

        if (count > 0) {
            badge.textContent = count;
            badge.style.display = 'inline-flex';
        } else {
            badge.style.display = 'none';
        }
    }

    /**
     * Apply filter to a single card element (used during rendering)
     */
    function applyCardFilter(cardEl, card) {
        const today = new Date();
        today.setHours(0, 0, 0, 0);

        let matchesFilter = true;

        // Priority filter
        if (boardState.currentFilter !== 'all' && card.priority !== boardState.currentFilter) {
            matchesFilter = false;
        }

        // Label filter (multi-select - card must have ANY of selected labels)
        if (matchesFilter && boardState.currentLabelFilters.length > 0) {
            const cardLabels = card.labelIds || [];
            if (!boardState.currentLabelFilters.some(id => cardLabels.includes(id))) {
                matchesFilter = false;
            }
        }

        // Past due filter
        if (matchesFilter && boardState.currentPastDueFilter) {
            if (!card.dueDate) {
                matchesFilter = false; // No due date = not past due
            } else {
                const dueDate = new Date(card.dueDate);
                dueDate.setHours(0, 0, 0, 0);
                if (dueDate >= today) {
                    matchesFilter = false; // Not past due
                }
            }
        }

        // Apply filter behavior
        cardEl.classList.remove('filtered-out', 'filter-hidden');
        if (!matchesFilter) {
            if (boardState.filterBehavior === 'hide') {
                cardEl.classList.add('filter-hidden');
            } else {
                cardEl.classList.add('filtered-out');
            }
        }
    }

    /**
     * Initialize search functionality
     */
    function initializeSearch() {
        const searchInput = document.getElementById('searchInput');
        const clearButton = document.getElementById('clearSearch');

        if (!searchInput || !clearButton) {
            console.warn('Search elements not found');
            return;
        }

        // Debounce timer
        let searchDebounceTimer = null;

        // Search input handler with debouncing
        searchInput.addEventListener('input', function(e) {
            const query = e.target.value;

            // Show/hide clear button
            if (query) {
                clearButton.classList.add('visible');
            } else {
                clearButton.classList.remove('visible');
            }

            // Debounce search
            clearTimeout(searchDebounceTimer);
            searchDebounceTimer = setTimeout(function() {
                searchCards(query);
            }, 300);
        });

        // Clear button handler
        clearButton.addEventListener('click', function() {
            clearSearch();
        });

        // Allow Enter key to trigger immediate search
        searchInput.addEventListener('keydown', function(e) {
            if (e.key === 'Enter') {
                clearTimeout(searchDebounceTimer);
                searchCards(e.target.value);
            }
        });
    }

    /**
     * Search cards by title, description, and label names
     * @param {string} query - Search query string
     */
    function searchCards(query) {
        boardState.searchQuery = query.toLowerCase().trim();

        if (!boardState.searchQuery) {
            // Empty search - show all cards
            clearSearchHighlighting();
            return;
        }

        const cards = document.querySelectorAll('.kanban-card');
        cards.forEach(function(cardEl) {
            const cardId = cardEl.dataset.cardId;
            const card = boardState.cards.find(function(c) { return c.id == cardId; });

            if (!card) return;

            // Check if query matches card title, description, or labels
            const titleMatch = card.title && card.title.toLowerCase().includes(boardState.searchQuery);
            const descriptionMatch = card.description && card.description.toLowerCase().includes(boardState.searchQuery);

            // Check label names if card has labels
            let labelMatch = false;
            if (card.labelIds && card.labelIds.length > 0 && boardState.labels.length > 0) {
                labelMatch = card.labelIds.some(function(labelId) {
                    const label = boardState.labels.find(function(l) { return l.id === labelId; });
                    return label && label.name.toLowerCase().includes(boardState.searchQuery);
                });
            }

            // Apply search match classes
            if (titleMatch || descriptionMatch || labelMatch) {
                cardEl.classList.remove('search-no-match');
                cardEl.classList.add('search-match');
            } else {
                cardEl.classList.remove('search-match');
                cardEl.classList.add('search-no-match');
            }
        });
    }

    /**
     * Clear search and reset card visibility
     */
    function clearSearch() {
        const searchInput = document.getElementById('searchInput');
        const clearButton = document.getElementById('clearSearch');

        if (searchInput) {
            searchInput.value = '';
        }
        if (clearButton) {
            clearButton.classList.remove('visible');
        }

        boardState.searchQuery = '';
        clearSearchHighlighting();
    }

    /**
     * Clear search highlighting from all cards
     */
    function clearSearchHighlighting() {
        const cards = document.querySelectorAll('.kanban-card');
        cards.forEach(function(cardEl) {
            cardEl.classList.remove('search-match');
            cardEl.classList.remove('search-no-match');
        });
    }

    /**
     * Initialize add button dropdown
     */
    function initializeAddButton() {
        if (typeof DevExpress === 'undefined') {
            console.warn('DevExtreme not loaded');
            return;
        }

        $('#addCardButton').dxDropDownButton({
            icon: 'add',
            hint: 'Add new item',
            dropDownOptions: { width: 160 },
            items: [
                { id: 'card', text: 'Add Card', icon: 'card' },
                { id: 'column', text: 'Add Column', icon: 'columnfield' },
                { id: 'board', text: 'Add Board', icon: 'folder' },
                { id: 'label', text: 'Manage Labels', icon: 'tags' }
            ],
            displayExpr: 'text',
            keyExpr: 'id',
            onItemClick: function(e) {
                switch (e.itemData.id) {
                    case 'card':
                        showAddCardDialog();
                        break;
                    case 'column':
                        showAddColumnDialog();
                        break;
                    case 'board':
                        showAddBoardDialog();
                        break;
                    case 'label':
                        showLabelManagerDialog();
                        break;
                }
            }
        });
    }

    /**
     * Initialize custom fields button
     */
    function initializeCustomFieldsButton() {
        if (typeof DevExpress === 'undefined') {
            console.warn('DevExtreme not loaded');
            return;
        }

        // Add the button to toolbar if container exists, or create it
        const toolbar = document.querySelector('.kanban-toolbar');
        if (toolbar) {
            const btnContainer = document.createElement('div');
            btnContainer.id = 'customFieldsButton';
            btnContainer.style.marginLeft = 'auto';
            toolbar.appendChild(btnContainer);

            $('#customFieldsButton').dxButton({
                text: 'Custom Fields',
                icon: 'fields',
                type: 'normal',
                onClick: showCustomFieldsDialog
            });
        }
    }

    /**
     * Load board data from C# host
     */
    function loadBoardFromHost() {
        try {
            if (typeof chrome !== 'undefined' && chrome.webview && chrome.webview.hostObjects) {
                const hostData = chrome.webview.hostObjects.sync.bridge.GetBoardData();
                if (hostData) {
                    const data = JSON.parse(hostData);
                    boardState.columns = data.columns || [];
                    boardState.cards = data.cards || [];
                    boardState.swimlanes = data.swimlanes || [];
                    boardState.swimlanesEnabled = data.swimlanesEnabled || false;
                    boardState.labels = data.labels || [];
                    boardState.allSalespeople = data.allSalespeople || [];
                    boardState.boardSalespeople = data.boardSalespeople || [];

                    // Load board info
                    if (data.currentBoardId) {
                        boardState.currentBoardId = data.currentBoardId;
                    }
                    if (data.currentBoardName) {
                        boardState.currentBoardName = data.currentBoardName;
                    }
                    if (data.boards) {
                        boardState.boards = data.boards;
                    }

                    renderBoard();

                    // Initialize board selector after loading data
                    initializeBoardSelector();

                    // Initialize board settings button
                    initializeBoardSettingsButton();
                }
            } else {
                // Demo data for testing without C# host
                loadDemoData();
            }
        } catch (error) {
            console.error('Error loading board from host:', error);
            loadDemoData();
        }
    }

    /**
     * Load demo data for testing
     */
    function loadDemoData() {
        boardState.columns = [
            { id: 'todo', title: 'To Do', template: { defaultPriority: 'normal', defaultColor: '#1976d2' } },
            { id: 'inprogress', title: 'In Progress', template: { defaultPriority: 'normal', defaultColor: '#00796b' } },
            { id: 'done', title: 'Done', template: { defaultPriority: 'low', defaultColor: '#4caf50' } }
        ];

        boardState.cards = [
            { id: 1, title: 'Research new features', column: 'todo', priority: 'high', color: '#1976d2', dueDate: '2025-12-15', order: 0 },
            { id: 2, title: 'Design UI mockups', column: 'todo', priority: 'normal', color: '#7b1fa2', dueDate: '2025-12-20', order: 1 },
            { id: 3, title: 'Implement drag-and-drop', column: 'inprogress', priority: 'high', color: '#00796b', dueDate: '2025-12-10', order: 0 },
            { id: 4, title: 'Write documentation', column: 'done', priority: 'low', color: '#c2185b', dueDate: '', order: 0 }
        ];

        renderBoard();

        // Initialize board selector and settings button for demo mode
        initializeBoardSelector();
        initializeBoardSettingsButton();
    }

    /**
     * Render the Kanban board
     */
    function renderBoard() {
        const boardContainer = document.getElementById('kanbanBoard');
        boardContainer.innerHTML = '';

        if (boardState.swimlanesEnabled) {
            renderSwimlanedBoard(boardContainer);
        } else {
            renderSimpleBoard(boardContainer);
        }

        // Initialize drag-and-drop
        initializeDragAndDrop();

        // Reapply search filter if active
        if (boardState.searchQuery) {
            searchCards(boardState.searchQuery);
        }

        if (CONFIG.debug) {
            console.log('Board rendered with', boardState.columns.length, 'columns and', boardState.cards.length, 'cards');
        }
    }

    /**
     * Render simple board without swimlanes
     */
    function renderSimpleBoard(container) {
        boardState.columns.forEach(column => {
            const columnEl = createColumnElement(column);
            container.appendChild(columnEl);
        });
    }

    /**
     * Render board with swimlanes (vertical grid layout)
     * Uses boardSalespeople for rows - each salesperson gets a row
     */
    function renderSwimlanedBoard(container) {
        // Build rows from assigned salespeople with Unassigned always first
        const unassignedRow = { id: null, name: 'Unassigned', color: '#9e9e9e' };
        const allRows = [unassignedRow, ...boardState.boardSalespeople];

        // Create flex container for swimlane layout
        const grid = document.createElement('div');
        grid.className = 'kanban-swimlane-grid';

        // Create header row
        const headerRow = document.createElement('div');
        headerRow.className = 'kanban-swimlane-grid-header';

        // Corner cell (empty, above swimlane labels)
        const cornerCell = document.createElement('div');
        cornerCell.className = 'corner-cell';
        headerRow.appendChild(cornerCell);

        // Column headers (full-featured, matching regular board mode)
        boardState.columns.forEach(column => {
            const colHeader = document.createElement('div');
            colHeader.className = 'column-header';
            // Count cards in this column (across all rows)
            const cardCount = boardState.cards.filter(c => c.column === column.id).length;

            // Calculate WIP limit status
            const wipLimit = column.wipLimit || 0;
            let wipClass = '';
            let wipBadge = `${cardCount}`;
            if (wipLimit > 0) {
                wipBadge = `${cardCount}/${wipLimit}`;
                if (cardCount > wipLimit) {
                    wipClass = 'wip-exceeded';
                } else if (cardCount === wipLimit) {
                    wipClass = 'wip-warning';
                }
            }

            // Full-featured header HTML (matching regular board)
            colHeader.innerHTML = `
                <span class="column-title">${escapeHtml(column.title)}</span>
                <div class="column-header-actions">
                    <span class="card-count ${wipClass}" title="Click to toggle collapse">${wipBadge}</span>
                    ${column.description ? `<button class="column-info-btn" title="${escapeHtml(column.description)}"><i class="dx-icon dx-icon-info" style="font-size: 14px;"></i></button>` : ''}
                    <button class="column-settings-btn" title="Edit column settings">
                        <i class="dx-icon dx-icon-edit" style="font-size: 16px;"></i>
                    </button>
                    <button class="select-all-btn" title="Select all cards in column">
                        <svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor">
                            <path d="M3 5h2V3c-1.1 0-2 .9-2 2zm0 8h2v-2H3v2zm4 8h2v-2H7v2zM3 9h2V7H3v2zm10-6h-2v2h2V3zm6 0v2h2c0-1.1-.9-2-2-2zM5 21v-2H3c0 1.1.9 2 2 2zm-2-4h2v-2H3v2zM9 3H7v2h2V3zm2 18h2v-2h-2v2zm8-8h2v-2h-2v2zm0 8c1.1 0 2-.9 2-2h-2v2zm0-12h2V7h-2v2zm0 8h2v-2h-2v2zm-4 4h2v-2h-2v2zm0-16h2V3h-2v2zM7 17h10V7H7v10zm2-8h6v6H9V9z"/>
                        </svg>
                    </button>
                </div>
            `;

            if (column.headerColor) {
                colHeader.style.backgroundColor = column.headerColor;
                colHeader.style.color = column.headerTextColor || '#333';
            }

            // Add click handler for card count (collapse)
            const cardCountBadge = colHeader.querySelector('.card-count');
            if (cardCountBadge) {
                cardCountBadge.onclick = (e) => {
                    e.stopPropagation();
                    toggleColumnCollapse(column.id);
                };
                cardCountBadge.style.cursor = 'pointer';
            }

            // Add click handler for edit button
            const editBtn = colHeader.querySelector('.column-settings-btn');
            if (editBtn) {
                editBtn.onclick = (e) => {
                    e.stopPropagation();
                    showColumnSettingsDialog(column);
                };
            }

            // Add click handler for select-all button
            const selectAllBtn = colHeader.querySelector('.select-all-btn');
            if (selectAllBtn) {
                selectAllBtn.onclick = (e) => {
                    e.stopPropagation();
                    selectAllInColumn(column.id);
                };
            }

            headerRow.appendChild(colHeader);
        });

        grid.appendChild(headerRow);

        // Create salesperson rows (including Unassigned)
        allRows.forEach(person => {
            const row = document.createElement('div');
            row.className = 'kanban-swimlane-row';
            row.dataset.salespersonId = person.id !== null ? person.id : '';

            // Salesperson label (left sidebar)
            const label = document.createElement('div');
            label.className = 'kanban-swimlane-label';
            if (person.color) {
                label.style.backgroundColor = person.color;
                label.style.borderRightColor = person.color;
            }
            // For Unassigned (id === null), match cards with null/undefined salespersonId
            const rowCards = boardState.cards.filter(c =>
                person.id === null
                    ? (c.salespersonId === null || c.salespersonId === undefined)
                    : c.salespersonId === person.id
            );
            label.innerHTML = `
                <div class="swimlane-title">
                    <span><span class="swimlane-toggle">▼</span> ${person.name}</span>
                    <span class="card-count">${rowCards.length} cards</span>
                </div>
            `;
            label.onclick = () => row.classList.toggle('collapsed');
            row.appendChild(label);

            // Create cells for each column
            boardState.columns.forEach(column => {
                const cell = document.createElement('div');
                cell.className = 'kanban-swimlane-cell';
                cell.dataset.columnId = column.id;
                cell.dataset.salespersonId = person.id !== null ? person.id : '';

                // Get cards for this cell (handle Unassigned salesperson)
                const cellCards = boardState.cards
                    .filter(c => c.column === column.id &&
                        (person.id === null
                            ? (c.salespersonId === null || c.salespersonId === undefined)
                            : c.salespersonId === person.id))
                    .sort((a, b) => (a.order || 0) - (b.order || 0));

                // Render cards
                cellCards.forEach(card => {
                    const cardEl = createCardElement(card);
                    cell.appendChild(cardEl);
                });

                row.appendChild(cell);
            });

            grid.appendChild(row);
        });

        container.appendChild(grid);
    }

    /**
     * Create a column element
     */
    function createColumnElement(column, swimlaneId) {
        const columnEl = document.createElement('div');
        columnEl.className = 'kanban-column';
        columnEl.dataset.columnId = column.id;
        if (swimlaneId) columnEl.dataset.swimlaneId = swimlaneId;

        // Apply column header colors
        if (column.headerColor) {
            columnEl.style.setProperty('--column-header-bg', column.headerColor);
        }

        // Handle collapsed state
        if (column.isCollapsed) {
            columnEl.classList.add('collapsed');
        }

        // Get cards for this column (and swimlane if applicable)
        const columnCards = boardState.cards.filter(card => {
            const matchColumn = card.column === column.id;
            const matchSwimlane = !swimlaneId || card.swimlane === swimlaneId;
            return matchColumn && matchSwimlane;
        }).sort((a, b) => a.order - b.order);

        const cardCount = columnCards.length;
        const wipLimit = column.wipLimit || 0;

        // Determine WIP status
        let wipClass = '';
        let wipBadge = `${cardCount}`;
        if (wipLimit > 0) {
            wipBadge = `${cardCount}/${wipLimit}`;
            if (cardCount > wipLimit) {
                wipClass = 'wip-exceeded';
            } else if (cardCount === wipLimit) {
                wipClass = 'wip-warning';
            }
        }

        // Header
        const headerEl = document.createElement('div');
        headerEl.className = 'kanban-column-header' + (wipClass ? ' ' + wipClass : '');
        if (column.headerColor) {
            headerEl.style.backgroundColor = column.headerColor;
        }
        if (column.headerTextColor) {
            headerEl.style.color = column.headerTextColor;
        }

        headerEl.innerHTML = `
            <span class="column-title">${escapeHtml(column.title)}</span>
            <div class="column-header-actions">
                <span class="card-count ${wipClass}" title="Click to toggle collapse">${wipBadge}</span>
                ${column.description ? '<button class="column-info-btn" title="' + escapeHtml(column.description) + '"><svg width="14" height="14" viewBox="0 0 24 24" fill="currentColor"><path d="M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-6h2v6zm0-8h-2V7h2v2z"/></svg></button>' : ''}
                <button class="column-settings-btn" title="Edit column settings">
                    <i class="dx-icon dx-icon-edit" style="font-size: 16px;"></i>
                </button>
                <button class="select-all-btn" title="Select all cards in column">
                    <svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor">
                        <path d="M3 5h2V3c-1.1 0-2 .9-2 2zm0 8h2v-2H3v2zm4 8h2v-2H7v2zM3 9h2V7H3v2zm10-6h-2v2h2V3zm6 0v2h2c0-1.1-.9-2-2-2zM5 21v-2H3c0 1.1.9 2 2 2zm-2-4h2v-2H3v2zM9 3H7v2h2V3zm2 18h2v-2h-2v2zm8-8h2v-2h-2v2zm0 8c1.1 0 2-.9 2-2h-2v2zm0-12h2V7h-2v2zm0 8h2v-2h-2v2zm-4 4h2v-2h-2v2zm0-16h2V3h-2v2zM7 17h10V7H7v10zm2-8h6v6H9V9z"/>
                    </svg>
                </button>
            </div>
        `;

        // Click handlers
        const settingsBtn = headerEl.querySelector('.column-settings-btn');
        settingsBtn.onclick = (e) => {
            e.stopPropagation();
            showColumnSettingsDialog(column);
        };

        const selectAllBtn = headerEl.querySelector('.select-all-btn');
        selectAllBtn.onclick = (e) => {
            e.stopPropagation();
            selectAllInColumn(column.id);
        };

        const cardCountBadge = headerEl.querySelector('.card-count');
        cardCountBadge.onclick = (e) => {
            e.stopPropagation();
            toggleColumnCollapse(column.id);
        };
        cardCountBadge.style.cursor = 'pointer';

        // Make column header draggable for reordering
        headerEl.draggable = true;
        headerEl.addEventListener('dragstart', handleColumnDragStart);
        headerEl.addEventListener('dragend', handleColumnDragEnd);

        // Column as drop target for reordering
        columnEl.addEventListener('dragover', handleColumnDragOver);
        columnEl.addEventListener('dragenter', handleColumnDragEnter);
        columnEl.addEventListener('dragleave', handleColumnDragLeave);
        columnEl.addEventListener('drop', handleColumnDrop);

        columnEl.appendChild(headerEl);

        // Content (cards container)
        const contentEl = document.createElement('div');
        contentEl.className = 'kanban-column-content';
        contentEl.dataset.columnId = column.id;
        if (swimlaneId) contentEl.dataset.swimlaneId = swimlaneId;

        columnCards.forEach(card => {
            const cardEl = createCardElement(card);
            contentEl.appendChild(cardEl);
        });

        columnEl.appendChild(contentEl);

        return columnEl;
    }

    /**
     * Create a card element
     */
    function createCardElement(card) {
        const cardEl = document.createElement('div');
        cardEl.className = 'kanban-card';
        cardEl.dataset.cardId = card.id;
        cardEl.draggable = true;
        cardEl.style.borderLeftColor = card.color || '#1976d2';

        if (boardState.selectedCardIds.has(card.id)) {
            cardEl.classList.add('selected');
        }

        // Apply all filters (priority, labels, past due, behavior)
        applyCardFilter(cardEl, card);

        // Apply due date warning classes
        if (card.dueDate) {
            const [year, month, day] = card.dueDate.split('-').map(Number);
            const dueDate = new Date(year, month - 1, day);
            const today = new Date();
            today.setHours(0, 0, 0, 0);
            const diffDays = Math.floor((dueDate - today) / (1000 * 60 * 60 * 24));

            if (diffDays < 0) {
                cardEl.classList.add('due-date-overdue');
            } else if (diffDays <= 3) {
                cardEl.classList.add('due-date-warning');
            } else {
                cardEl.classList.add('due-date-ok');
            }
        }

        // Card content
        const priority = getPriority(card.priority);
        const dueDateHtml = card.dueDate ? formatDueDate(card.dueDate) : formatNoDueDate();
        const descriptionHtml = card.description ? `<div class="card-description">${escapeHtml(card.description)}</div>` : '';

        // Render labels
        const labelsHtml = renderCardLabels(card);

        cardEl.innerHTML = `
            <div class="card-actions">
                <button class="card-action-btn card-view-btn" title="View Order Details">
                    <i class="dx-icon dx-icon-eyeopen"></i>
                </button>
                <button class="card-action-btn card-labels-btn" title="Manage Labels">
                    <i class="dx-icon dx-icon-tags"></i>
                </button>
                <button class="card-action-btn card-edit-btn" title="Edit Card">
                    <i class="dx-icon dx-icon-edit"></i>
                </button>
            </div>
            <div class="kanban-card-title">${escapeHtml(card.title)}</div>
            ${labelsHtml}
            ${descriptionHtml}
            <div class="kanban-card-footer">
                <span class="kanban-card-priority ${card.priority}">${priority.label}</span>
                ${dueDateHtml}
            </div>
        `;

        // Priority badge click handler
        const priorityBadge = cardEl.querySelector('.kanban-card-priority');
        priorityBadge.addEventListener('click', (e) => {
            e.stopPropagation();
            priorityPopoverCardId = card.id;
            priorityPopover.option('target', e.target);
            priorityPopover.show();
        });

        // Due date click handler
        const dueDateEl = cardEl.querySelector('.kanban-card-due-date, .kanban-card-due-date-placeholder');
        if (dueDateEl) {
            dueDateEl.addEventListener('click', (e) => {
                e.stopPropagation();
                dueDatePopoverCardId = card.id;
                dueDatePopover.option('target', e.target);
                dueDatePopover.show();
            });
        }

        // Label manager button click handler
        const labelsBtn = cardEl.querySelector('.card-labels-btn');
        if (labelsBtn) {
            labelsBtn.addEventListener('click', (e) => {
                e.stopPropagation();
                e.preventDefault();
                showCardLabelManagerDialog(card);
            });
            // Prevent dragging when clicking button
            labelsBtn.addEventListener('mousedown', (e) => e.stopPropagation());
        }

        // Label pill click handler - open label manager when clicking on any label
        const labelPills = cardEl.querySelectorAll('.label-pill');
        labelPills.forEach(pill => {
            pill.addEventListener('click', (e) => {
                e.stopPropagation();
                e.preventDefault();
                showCardLabelManagerDialog(card);
            });
            pill.addEventListener('mousedown', (e) => e.stopPropagation());
        });

        // Edit button click handler
        const editBtn = cardEl.querySelector('.card-edit-btn');
        if (editBtn) {
            editBtn.addEventListener('click', (e) => {
                e.stopPropagation();
                e.preventDefault();
                showEditCardDialog(card);
            });
            // Prevent dragging when clicking button
            editBtn.addEventListener('mousedown', (e) => e.stopPropagation());
        }

        // View button click handler
        const viewBtn = cardEl.querySelector('.card-view-btn');
        if (viewBtn) {
            viewBtn.addEventListener('click', (e) => {
                e.stopPropagation();
                showOrderDetailsSidebar(card.id);
            });
            // Prevent dragging when clicking button
            viewBtn.addEventListener('mousedown', (e) => e.stopPropagation());
        }

        // Event handlers
        cardEl.onclick = (e) => {
            e.stopPropagation();
            selectCard(card.id, card.column, e);
        };

        cardEl.ondblclick = (e) => {
            e.stopPropagation();
            sendToCSharp('CardDoubleClick', { cardId: card.id });
            showEditCardDialog(card);
        };

        return cardEl;
    }

    /**
     * Format due date with status indicator
     */
    function formatDueDate(dateStr) {
        // Parse as local date to avoid timezone shift (ISO strings parsed as UTC cause off-by-one)
        const [year, month, day] = dateStr.split('-').map(Number);
        const dueDate = new Date(year, month - 1, day);  // Local midnight

        const today = new Date();
        today.setHours(0, 0, 0, 0);  // Local midnight

        const diffDays = Math.floor((dueDate - today) / (1000 * 60 * 60 * 24));

        let className = '';
        if (diffDays < 0) {
            className = 'overdue';
        } else if (diffDays <= 3) {
            className = 'due-soon';
        }

        const formattedDate = dueDate.toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
        return `<span class="kanban-card-due-date ${className}">📅 ${formattedDate}</span>`;
    }

    /**
     * Format placeholder for cards without due date
     */
    function formatNoDueDate() {
        return `<span class="kanban-card-due-date-placeholder">📅 Add date</span>`;
    }

    /**
     * Initialize drag-and-drop functionality
     */
    function initializeDragAndDrop() {
        const cards = document.querySelectorAll('.kanban-card');
        const columns = document.querySelectorAll('.kanban-column-content');
        const swimlaneCells = document.querySelectorAll('.kanban-swimlane-cell');

        cards.forEach(card => {
            card.addEventListener('dragstart', handleDragStart);
            card.addEventListener('dragend', handleDragEnd);
        });

        columns.forEach(column => {
            column.addEventListener('dragover', handleDragOver);
            column.addEventListener('dragenter', handleDragEnter);
            column.addEventListener('dragleave', handleDragLeave);
            column.addEventListener('drop', handleDrop);
        });

        // Add drop handlers for swimlane grid cells
        swimlaneCells.forEach(cell => {
            cell.addEventListener('dragover', handleDragOver);
            cell.addEventListener('dragenter', handleDragEnter);
            cell.addEventListener('dragleave', handleDragLeave);
            cell.addEventListener('drop', handleDrop);
        });
    }

    let sourceColumnId = null;

    function handleDragStart(e) {
        const cardId = parseInt(e.target.dataset.cardId);
        // Support both regular columns and swimlane grid cells
        const dropZone = e.target.closest('.kanban-column-content') || e.target.closest('.kanban-swimlane-cell');
        sourceColumnId = dropZone ? dropZone.dataset.columnId : null;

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

    function handleDragEnd(e) {
        draggedCards.forEach(card => {
            if (card) card.classList.remove('dragging');
        });
        // Clear drag-over class from both regular columns and swimlane cells
        document.querySelectorAll('.kanban-column-content, .kanban-swimlane-cell').forEach(col => {
            col.classList.remove('drag-over');
        });
        draggedCards = [];
        draggedCardIds = [];
    }

    function handleDragOver(e) {
        e.preventDefault();
        e.dataTransfer.dropEffect = 'move';
    }

    function handleDragEnter(e) {
        e.preventDefault();
        e.currentTarget.classList.add('drag-over');
    }

    function handleDragLeave(e) {
        if (!e.currentTarget.contains(e.relatedTarget)) {
            e.currentTarget.classList.remove('drag-over');
        }
    }

    function handleDrop(e) {
        e.preventDefault();
        e.currentTarget.classList.remove('drag-over');

        if (draggedCardIds.length === 0) return;

        const targetColumnId = e.currentTarget.dataset.columnId;
        const targetSwimlaneId = e.currentTarget.dataset.swimlaneId || '';
        const targetSalespersonId = e.currentTarget.dataset.salespersonId;
        const cards = Array.from(e.currentTarget.querySelectorAll('.kanban-card:not(.dragging)'));
        const afterElement = getDragAfterElement(e.currentTarget, e.clientY);
        let newIndex = afterElement ? cards.indexOf(afterElement) : cards.length;

        if (draggedCardIds.length === 1) {
            const cardId = draggedCardIds[0];
            const card = boardState.cards.find(c => c.id === cardId);
            const cardEl = document.querySelector(`.kanban-card[data-card-id="${cardId}"]`);

            if (card && cardEl) {
                const prevColumnId = card.column;
                const prevSwimlaneId = card.swimlane || '';
                card.column = targetColumnId;
                card.swimlane = targetSwimlaneId;
                card.salespersonId = targetSalespersonId ? parseInt(targetSalespersonId) : null;
                card.order = newIndex;

                // Check WIP limit BEFORE DOM move
                if (prevColumnId !== targetColumnId) {
                    const targetCol = boardState.columns.find(c => c.id === targetColumnId);
                    if (targetCol && targetCol.wipLimit > 0) {
                        const currentCount = boardState.cards.filter(c => c.column === targetColumnId).length;
                        if (currentCount > targetCol.wipLimit) {
                            // Execute WIP exceeded automation (may move card back)
                            executeAutomationRules(card, 'on_wip_exceeded', prevColumnId, targetColumnId);

                            // If automation moved card back, abort the visual move
                            if (card.column !== targetColumnId) {
                                // Card was rejected by automation - show notification
                                DevExpress.ui.notify({
                                    message: `Card returned to previous column: WIP limit exceeded in "${targetCol.title}"`,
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

                if (afterElement) {
                    e.currentTarget.insertBefore(cardEl, afterElement);
                } else {
                    e.currentTarget.appendChild(cardEl);
                }

                updateCardOrders(targetColumnId);

                // Execute automation rules for entering the target column
                if (prevColumnId !== targetColumnId) {
                    executeAutomationRules(card, 'on_exit', prevColumnId, targetColumnId);
                    executeAutomationRules(card, 'on_enter', prevColumnId, targetColumnId);
                }

                // CRITICAL: Use card.column (actual final column after automation rules),
                // NOT targetColumnId (original drop target which may have been changed by automation)
                const finalColumnId = card.column;
                const finalIndex = card.order;

                // Recalculate order for the final column if automation moved the card
                if (finalColumnId !== targetColumnId) {
                    updateCardOrders(finalColumnId);
                }

                sendToCSharp('CardMoved', {
                    cardId,
                    sourceColumnId: prevColumnId,
                    targetColumnId: finalColumnId,
                    newIndex: finalIndex,
                    swimlane: card.swimlane || '',
                    salespersonId: card.salespersonId
                });
            }
        } else {
            const targetSalespersonIdForMulti = e.currentTarget.dataset.salespersonId;
            moveMultipleCards(draggedCardIds, targetColumnId, newIndex, targetSwimlaneId,
                targetSalespersonIdForMulti ? parseInt(targetSalespersonIdForMulti) : null);
        }

        updateColumnCounts();
    }

    function getDragAfterElement(container, y) {
        const cards = Array.from(container.querySelectorAll('.kanban-card:not(.dragging)'));

        return cards.reduce((closest, card) => {
            const box = card.getBoundingClientRect();
            const offset = y - box.top - box.height / 2;

            if (offset < 0 && offset > closest.offset) {
                return { offset: offset, element: card };
            } else {
                return closest;
            }
        }, { offset: Number.NEGATIVE_INFINITY }).element;
    }

    function updateCardOrders(columnId) {
        const columnCards = boardState.cards
            .filter(c => c.column === columnId)
            .sort((a, b) => a.order - b.order);

        columnCards.forEach((card, index) => {
            card.order = index;
        });
    }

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

    function updateColumnCounts() {
        document.querySelectorAll('.kanban-column').forEach(col => {
            const columnId = col.dataset.columnId;
            const column = boardState.columns.find(c => c.id === columnId);
            if (!column) return;

            const count = boardState.cards.filter(c => c.column === columnId).length;
            const wipLimit = column.wipLimit || 0;
            const headerEl = col.querySelector('.kanban-column-header');
            const countEl = col.querySelector('.card-count');

            // Determine WIP status
            let wipClass = '';
            let wipBadge = `${count}`;
            if (wipLimit > 0) {
                wipBadge = `${count}/${wipLimit}`;
                if (count > wipLimit) {
                    wipClass = 'wip-exceeded';
                } else if (count === wipLimit) {
                    wipClass = 'wip-warning';
                }
            }

            // Update badge text and classes
            if (countEl) {
                countEl.textContent = wipBadge;
                countEl.classList.remove('wip-exceeded', 'wip-warning');
                if (wipClass) countEl.classList.add(wipClass);
            }

            // Update header classes
            if (headerEl) {
                headerEl.classList.remove('wip-exceeded', 'wip-warning');
                if (wipClass) headerEl.classList.add(wipClass);
            }
        });
    }

    /**
     * Select a card with multi-select support
     */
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

    /**
     * Bulk action functions
     */
    function moveMultipleCards(cardIds, targetColumnId, startIndex, targetSwimlaneId = '', targetSalespersonId = null) {
        const movedCards = [];
        const rejectedCards = [];
        const targetCol = boardState.columns.find(c => c.id === targetColumnId);

        cardIds.forEach((cardId, offset) => {
            const card = boardState.cards.find(c => c.id === cardId);
            if (card) {
                const prevColumnId = card.column;
                const prevOrder = card.order;  // Capture original position
                card.column = targetColumnId;
                card.swimlane = targetSwimlaneId;
                card.salespersonId = targetSalespersonId;
                card.order = startIndex + offset;

                // Check WIP limit after each card move
                let wasRejected = false;
                if (prevColumnId !== targetColumnId && targetCol && targetCol.wipLimit > 0) {
                    const currentCount = boardState.cards.filter(c => c.column === targetColumnId).length;
                    if (currentCount > targetCol.wipLimit) {
                        // Execute WIP exceeded automation (may move card back)
                        executeAutomationRules(card, 'on_wip_exceeded', prevColumnId, targetColumnId);

                        // If automation moved card back, mark as rejected
                        if (card.column !== targetColumnId) {
                            wasRejected = true;
                            card.order = prevOrder;  // Restore original position
                            rejectedCards.push(card);
                        }
                    }
                }

                if (!wasRejected) {
                    // Execute automation rules FIRST before capturing final state
                    if (prevColumnId !== targetColumnId) {
                        executeAutomationRules(card, 'on_exit', prevColumnId, targetColumnId);
                        executeAutomationRules(card, 'on_enter', prevColumnId, targetColumnId);
                    }

                    // THEN capture the actual final column (may have been modified by automation)
                    movedCards.push({
                        cardId,
                        sourceColumnId: prevColumnId,
                        targetColumnId: card.column,  // Use actual final column
                        newIndex: card.order,         // Use actual final order
                        swimlane: card.swimlane || '', // Include swimlane
                        salespersonId: card.salespersonId
                    });
                }
            }
        });

        // Show notification if any cards were rejected
        if (rejectedCards.length > 0 && targetCol) {
            DevExpress.ui.notify({
                message: `${rejectedCards.length} card(s) returned to previous column: WIP limit exceeded in "${targetCol.title}"`,
                type: 'warning',
                displayTime: 3000
            });

            // Update order in source columns for rejected cards
            const sourceColumns = [...new Set(rejectedCards.map(c => c.column))];
            sourceColumns.forEach(colId => updateCardOrders(colId));
        }

        updateCardOrders(targetColumnId);
        renderBoard();

        if (movedCards.length > 0) {
            sendToCSharp('CardsMoved', { cards: movedCards, count: movedCards.length });
        }
        clearSelection();
    }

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

    function assignSelectedCardsToSalesperson(salespersonId) {
        const cardIds = Array.from(boardState.selectedCardIds);

        // Update cards in memory
        cardIds.forEach(cardId => {
            const card = boardState.cards.find(c => c.id === cardId);
            if (card) {
                card.salespersonId = salespersonId;
            }
        });

        // Clear selection and re-render (cards may move swimlanes)
        clearSelection();
        renderBoard();

        // Send to C# for persistence
        sendToCSharp('BulkAssignSalesperson', {
            cardIds: cardIds,
            salespersonId: salespersonId
        });
    }

    /**
     * Multi-select UI functions
     */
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

        if (boardState.swimlanesEnabled) {
            const assignItems = [
                { id: null, name: '(Unassigned)' },
                ...boardState.boardSalespeople
            ];
            $('#assignToDropdown').dxDropDownButton({
                text: 'Assign to',
                icon: 'user',
                dropDownOptions: { width: 200 },
                items: assignItems,
                displayExpr: 'name',
                keyExpr: 'id',
                onItemClick: (e) => assignSelectedCardsToSalesperson(e.itemData.id)
            });
        }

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

        $('#editSelectedButton').dxButton({
            text: 'Edit',
            icon: 'edit',
            type: 'default',
            onClick: showMultiEditDialog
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

        const assignDropdown = document.getElementById('assignToDropdown');
        if (assignDropdown) {
            assignDropdown.style.display = boardState.swimlanesEnabled ? '' : 'none';
        }
    }

    function hideMultiSelectUI() {
        const bar = document.getElementById('multiSelectBar');
        if (bar) bar.classList.add('hidden');
    }

    /**
     * Context menu functions
     */
    function initializeContextMenu() {
        if (typeof DevExpress === 'undefined') return;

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
                { text: `Edit ${count} cards`, icon: 'edit', action: 'editSelected' },
                {
                    text: `Move ${count} cards to`,
                    icon: 'movetofolder',
                    items: boardState.columns.map(col => ({
                        text: col.title, action: 'moveTo', columnId: col.id
                    }))
                },
                boardState.swimlanesEnabled ? {
                    text: `Assign ${count} cards to`,
                    icon: 'user',
                    items: [
                        { text: '(Unassigned)', action: 'assignTo', salespersonId: null },
                        ...boardState.boardSalespeople.map(sp => ({
                            text: sp.name, action: 'assignTo', salespersonId: sp.id
                        }))
                    ]
                } : null,
                { text: `Delete ${count} cards`, icon: 'trash', action: 'deleteSelected' },
                { text: 'Clear selection', icon: 'close', action: 'clearSelection' }
            ].filter(item => item !== null);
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

                        // Execute automation rules for column change
                        if (prevCol !== columnId) {
                            executeAutomationRules(card, 'on_exit', prevCol, columnId);
                            executeAutomationRules(card, 'on_enter', prevCol, columnId);
                        }

                        // Use final column state after automation (may have been modified)
                        const finalColumnId = card.column;
                        const finalOrder = card.order;

                        if (finalColumnId !== columnId) {
                            updateCardOrders(finalColumnId);
                        }
                        updateCardOrders(columnId);
                        renderBoard();

                        sendToCSharp('CardMoved', {
                            cardId: contextMenuTargetCardId,
                            sourceColumnId: prevCol,
                            targetColumnId: finalColumnId,
                            newIndex: finalOrder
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
            case 'editSelected':
                showMultiEditDialog();
                break;
            case 'assignTo':
                if (boardState.selectedCardIds.size > 1) {
                    assignSelectedCardsToSalesperson(e.itemData.salespersonId);
                }
                break;
        }
    }

    /**
     * Priority popover for quick priority changes
     */
    function initializePriorityPopover() {
        const popoverContainer = document.createElement('div');
        popoverContainer.id = 'priorityPopover';
        document.body.appendChild(popoverContainer);

        // Ensure priorities are seeded
        seedDefaultPriorities();

        priorityPopover = $('#priorityPopover').dxPopover({
            width: 120,
            showTitle: false,
            shading: false,
            contentTemplate: function(contentElement) {
                // Build items from dynamic priorities (sorted by order)
                const sortedPriorities = [...boardState.priorities].sort((a, b) => (a.order || 0) - (b.order || 0));
                const priorityItems = sortedPriorities.map(p => ({ id: p.id, text: p.name }));

                $('<div>').appendTo(contentElement).dxList({
                    items: priorityItems,
                    keyExpr: 'id',
                    displayExpr: 'text',
                    selectionMode: 'single',
                    onItemClick: function(e) {
                        handlePriorityChange(priorityPopoverCardId, e.itemData.id);
                        priorityPopover.hide();
                    }
                });
            }
        }).dxPopover('instance');
    }

    function handlePriorityChange(cardId, newPriority) {
        const card = boardState.cards.find(c => c.id === cardId);
        if (card && card.priority !== newPriority) {
            card.priority = newPriority;
            updateCard(card);
        }
    }

    /**
     * Due date popover for quick date changes
     */
    function initializeDueDatePopover() {
        const popoverContainer = document.createElement('div');
        popoverContainer.id = 'dueDatePopover';
        document.body.appendChild(popoverContainer);

        dueDatePopover = $('#dueDatePopover').dxPopover({
            width: 'auto',
            showTitle: true,
            title: 'Due Date',
            shading: false,
            contentTemplate: function(contentElement) {
                const container = $('<div>').appendTo(contentElement);

                // Calendar widget - compact size
                $('<div>').appendTo(container).dxCalendar({
                    value: null,
                    onCellClick: function(e) {
                        // onCellClick only fires on actual user clicks, not programmatic changes
                        if (e.value) {
                            handleDueDateChange(dueDatePopoverCardId, e.value);
                            dueDatePopover.hide();
                        }
                    }
                });

                // Clear date button
                $('<div>')
                    .css({ marginTop: '10px', textAlign: 'center' })
                    .appendTo(container)
                    .dxButton({
                        text: 'Clear Date',
                        type: 'normal',
                        stylingMode: 'text',
                        onClick: function() {
                            handleDueDateChange(dueDatePopoverCardId, null);
                            dueDatePopover.hide();
                        }
                    });
            },
            onShowing: function() {
                // Set calendar to current due date when showing
                const card = boardState.cards.find(c => c.id === dueDatePopoverCardId);
                const calendar = $('#dueDatePopover').find('.dx-calendar').dxCalendar('instance');
                if (calendar && card) {
                    calendar.option('value', card.dueDate ? parseDateFromStorage(card.dueDate) : null);
                }
            }
        }).dxPopover('instance');
    }

    function handleDueDateChange(cardId, newDate) {
        const card = boardState.cards.find(c => c.id === cardId);
        if (card) {
            const formattedDate = newDate ? formatDateForStorage(newDate) : '';
            if (card.dueDate !== formattedDate) {
                card.dueDate = formattedDate;
                updateCard(card);
            }
        }
    }

    /**
     * Keyboard shortcuts
     */
    function initializeKeyboardShortcuts() {
        document.addEventListener('keydown', handleKeyboardShortcut);
    }

    function handleKeyboardShortcut(e) {
        if (isInputFocused()) return;

        // Cancel lasso on Escape
        if (e.key === 'Escape' && lassoState.active) {
            cleanupLasso();
            e.preventDefault();
            return;
        }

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

    /**
     * Click-away handler
     */
    function initializeClickAwayHandler() {
        document.addEventListener('click', (e) => {
            // Don't clear selection if lasso just ended
            if (lassoJustEnded) return;

            if (!e.target.closest('.kanban-card') &&
                !e.target.closest('.multi-select-bar') &&
                !e.target.closest('.dx-context-menu') &&
                !e.target.closest('.select-all-btn')) {
                clearSelection();
            }
        });
    }

    /**
     * Show add card dialog
     */
    function showAddCardDialog(preselectedColumnId) {
        if (typeof DevExpress === 'undefined') {
            const title = prompt('Enter card title:');
            if (title) {
                const column = preselectedColumnId || boardState.columns[0]?.id || 'todo';
                addCard({ title: title, column: column, priority: 'normal', color: '#1976d2' });
            }
            return;
        }

        const columnId = preselectedColumnId || (boardState.columns[0]?.id || 'todo');
        const column = boardState.columns.find(c => c.id === columnId);
        const template = column?.template || {};

        // Calculate default due date if template specifies days from now
        let defaultDueDate = null;
        if (template.defaultDueDaysFromNow && template.defaultDueDaysFromNow > 0) {
            const dueDate = new Date();
            dueDate.setDate(dueDate.getDate() + template.defaultDueDaysFromNow);
            defaultDueDate = dueDate;
        }

        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Add New Card',
            width: 400,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: true,
            contentTemplate: function(container) {
                const form = $('<div>').appendTo(container);

                form.dxForm({
                    formData: {
                        title: '',
                        column: columnId,
                        priority: template.defaultPriority || 'normal',
                        color: template.defaultColor || '#1976d2',
                        dueDate: defaultDueDate,
                        description: '',
                        labelIds: []
                    },
                    items: [
                        {
                            dataField: 'title',
                            label: { text: 'Title' },
                            validationRules: [{ type: 'required' }]
                        },
                        {
                            dataField: 'description',
                            label: { text: 'Description' },
                            editorType: 'dxTextArea',
                            editorOptions: {
                                height: 80,
                                placeholder: 'Add detailed notes...'
                            }
                        },
                        {
                            dataField: 'column',
                            label: { text: 'Column' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: boardState.columns,
                                displayExpr: 'title',
                                valueExpr: 'id',
                                onValueChanged: function(e) {
                                    const selectedColumn = boardState.columns.find(c => c.id === e.value);
                                    const tmpl = selectedColumn?.template || {};
                                    const formInstance = form.dxForm('instance');

                                    // Update fields with template values
                                    formInstance.updateData('priority', tmpl.defaultPriority || 'normal');
                                    formInstance.updateData('color', tmpl.defaultColor || '#1976d2');

                                    if (tmpl.defaultDueDaysFromNow && tmpl.defaultDueDaysFromNow > 0) {
                                        const dueDate = new Date();
                                        dueDate.setDate(dueDate.getDate() + tmpl.defaultDueDaysFromNow);
                                        formInstance.updateData('dueDate', dueDate);
                                    } else {
                                        formInstance.updateData('dueDate', null);
                                    }
                                }
                            }
                        },
                        {
                            dataField: 'priority',
                            label: { text: 'Priority' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: [
                                    { id: 'high', text: 'High' },
                                    { id: 'normal', text: 'Normal' },
                                    { id: 'low', text: 'Low' }
                                ],
                                displayExpr: 'text',
                                valueExpr: 'id'
                            }
                        },
                        {
                            dataField: 'color',
                            label: { text: 'Color' },
                            editorType: 'dxColorBox'
                        },
                        {
                            dataField: 'dueDate',
                            label: { text: 'Due Date' },
                            editorType: 'dxDateBox',
                            editorOptions: {
                                type: 'date'
                            }
                        },
                        {
                            itemType: 'group',
                            caption: 'Labels',
                            colSpan: 2,
                            template: function(data, itemElement) {
                                const formInstance = form.dxForm('instance');
                                const formData = formInstance.option('formData');
                                if (!formData.labelIds) formData.labelIds = [];
                                renderLabelSelector(itemElement, formData.labelIds);
                            }
                        }
                    ]
                });

                $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                    $('<div>').dxButton({
                        text: 'Add',
                        type: 'success',
                        onClick: function() {
                            const formData = form.dxForm('instance').option('formData');
                            if (formData.title) {
                                addCard(formData);
                                popup.dxPopup('instance').hide();
                            }
                        }
                    }),
                    $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                        text: 'Cancel',
                        onClick: function() {
                            popup.dxPopup('instance').hide();
                        }
                    })
                ).appendTo(container);
            }
        });
    }

    /**
     * Initialize board settings gear button
     */
    function initializeBoardSettingsButton() {
        const btn = document.getElementById('boardSettingsBtn');
        if (btn) {
            btn.onclick = function() {
                showBoardSettingsDialog();
            };
        }
    }

    /**
     * Show board settings dialog
     */
    function showBoardSettingsDialog() {
        const currentBoard = boardState.boards.find(b => b.id === boardState.currentBoardId);
        if (!currentBoard) {
            DevExpress.ui.notify('No board selected', 'warning');
            return;
        }

        let formInstance;
        // Get current salesperson IDs assigned to this board
        const currentSalespersonIds = boardState.boardSalespeople.map(sp => sp.id);

        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Board Settings',
            width: 450,
            height: 'auto',
            showCloseButton: true,
            dragEnabled: true,
            shading: true,
            contentTemplate: function(contentElement) {
                formInstance = $('<div>').appendTo(contentElement).dxForm({
                    formData: {
                        name: currentBoard.name,
                        backgroundColor: currentBoard.backgroundColorHex || '#ffffff',
                        swimlanesEnabled: currentBoard.swimlanesEnabled || false,
                        salespersonIds: currentSalespersonIds
                    },
                    labelLocation: 'top',
                    items: [
                        {
                            dataField: 'name',
                            label: { text: 'Board Name' },
                            editorType: 'dxTextBox',
                            validationRules: [{ type: 'required', message: 'Board name is required' }]
                        },
                        {
                            dataField: 'backgroundColor',
                            label: { text: 'Background Color' },
                            editorType: 'dxColorBox'
                        },
                        {
                            dataField: 'swimlanesEnabled',
                            label: { text: 'Enable Swimlanes' },
                            editorType: 'dxSwitch',
                            editorOptions: {
                                switchedOnText: 'ON',
                                switchedOffText: 'OFF',
                                onValueChanged: function(e) {
                                    // Show/hide salespeople selector when toggle changes
                                    const salespeopleField = formInstance.getEditor('salespersonIds');
                                    if (salespeopleField) {
                                        salespeopleField.option('visible', e.value);
                                    }
                                }
                            }
                        },
                        {
                            dataField: 'salespersonIds',
                            label: { text: 'Assigned Salespeople' },
                            editorType: 'dxTagBox',
                            visible: currentBoard.swimlanesEnabled || false,
                            editorOptions: {
                                items: boardState.allSalespeople,
                                displayExpr: 'name',
                                valueExpr: 'id',
                                showSelectionControls: true,
                                searchEnabled: true,
                                placeholder: 'Select salespeople for this board...'
                            }
                        }
                    ]
                }).dxForm('instance');

                const buttonsContainer = $('<div>').addClass('board-settings-buttons').appendTo(contentElement);

                $('<div>').appendTo(buttonsContainer).dxButton({
                    text: 'Save',
                    type: 'success',
                    onClick: function() {
                        const result = formInstance.validate();
                        if (result.isValid) {
                            const formData = formInstance.option('formData');

                            // Update board settings
                            sendToCSharp('UpdateBoardSettings', {
                                boardId: currentBoard.id,
                                name: formData.name,
                                backgroundColor: formData.backgroundColor,
                                swimlanesEnabled: formData.swimlanesEnabled
                            });

                            // Save board salespeople assignment
                            sendToCSharp('SaveBoardSalespeople', {
                                boardId: currentBoard.id,
                                salespersonIds: formData.salespersonIds || []
                            });

                            // Update local state
                            currentBoard.name = formData.name;
                            currentBoard.backgroundColorHex = formData.backgroundColor;
                            currentBoard.swimlanesEnabled = formData.swimlanesEnabled;
                            boardState.currentBoardName = formData.name;
                            boardState.swimlanesEnabled = formData.swimlanesEnabled;

                            // Update local boardSalespeople from allSalespeople based on selected IDs
                            const selectedIds = formData.salespersonIds || [];
                            boardState.boardSalespeople = boardState.allSalespeople.filter(sp => selectedIds.includes(sp.id));

                            updateBoardSelectorText();
                            renderBoard(); // Re-render to show/hide swimlanes
                            popup.hide();
                            DevExpress.ui.notify('Board updated', 'success');
                        }
                    }
                });

                $('<div>').appendTo(buttonsContainer).dxButton({
                    text: 'Delete Board',
                    type: 'danger',
                    onClick: function() {
                        if (boardState.boards.length <= 1) {
                            DevExpress.ui.notify('Cannot delete the last board', 'warning');
                            return;
                        }
                        DevExpress.ui.dialog.confirm(
                            'Delete this board and all its columns and cards? This cannot be undone.',
                            'Confirm Delete'
                        ).done(function(confirmed) {
                            if (confirmed) {
                                sendToCSharp('DeleteBoard', { boardId: currentBoard.id });
                                popup.hide();
                            }
                        });
                    }
                });
            },
            onHidden: function() {
                popup.remove();
            }
        }).dxPopup('instance');

        popup.show();
    }

    /**
     * Show add column dialog
     */
    function showAddColumnDialog() {
        let formInstance;
        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Add Column',
            width: 350,
            height: 'auto',
            showCloseButton: true,
            dragEnabled: true,
            shading: true,
            contentTemplate: function(contentElement) {
                formInstance = $('<div>').appendTo(contentElement).dxForm({
                    formData: {
                        title: ''
                    },
                    labelLocation: 'top',
                    items: [
                        {
                            dataField: 'title',
                            label: { text: 'Column Title' },
                            editorType: 'dxTextBox',
                            validationRules: [{ type: 'required', message: 'Column title is required' }]
                        }
                    ]
                }).dxForm('instance');

                const buttonsContainer = $('<div>').addClass('board-settings-buttons').appendTo(contentElement);

                $('<div>').appendTo(buttonsContainer).dxButton({
                    text: 'Add Column',
                    type: 'success',
                    onClick: function() {
                        const result = formInstance.validate();
                        if (result.isValid) {
                            const formData = formInstance.option('formData');
                            const columnId = 'col_' + Date.now();
                            sendToCSharp('ColumnAdded', {
                                id: columnId,
                                title: formData.title,
                                insertIndex: -1  // Append at end
                            });
                            popup.hide();
                            DevExpress.ui.notify('Column added', 'success');
                        }
                    }
                });
            },
            onHidden: function() {
                popup.remove();
            }
        }).dxPopup('instance');

        popup.show();
    }

    /**
     * Show add board dialog
     */
    function showAddBoardDialog() {
        let formInstance;
        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Add Board',
            width: 350,
            height: 'auto',
            showCloseButton: true,
            dragEnabled: true,
            shading: true,
            contentTemplate: function(contentElement) {
                formInstance = $('<div>').appendTo(contentElement).dxForm({
                    formData: {
                        name: '',
                        backgroundColor: '#ffffff'
                    },
                    labelLocation: 'top',
                    items: [
                        {
                            dataField: 'name',
                            label: { text: 'Board Name' },
                            editorType: 'dxTextBox',
                            validationRules: [{ type: 'required', message: 'Board name is required' }]
                        },
                        {
                            dataField: 'backgroundColor',
                            label: { text: 'Background Color' },
                            editorType: 'dxColorBox'
                        }
                    ]
                }).dxForm('instance');

                const buttonsContainer = $('<div>').addClass('board-settings-buttons').appendTo(contentElement);

                $('<div>').appendTo(buttonsContainer).dxButton({
                    text: 'Create Board',
                    type: 'success',
                    onClick: function() {
                        const result = formInstance.validate();
                        if (result.isValid) {
                            const formData = formInstance.option('formData');
                            sendToCSharp('CreateBoard', {
                                name: formData.name,
                                backgroundColor: formData.backgroundColor
                            });
                            popup.hide();
                            DevExpress.ui.notify('Board created', 'success');
                        }
                    }
                });
            },
            onHidden: function() {
                popup.remove();
            }
        }).dxPopup('instance');

        popup.show();
    }

    /**
     * Show edit card dialog
     */
    function showEditCardDialog(card) {
        if (typeof DevExpress === 'undefined') {
            const title = prompt('Edit card title:', card.title);
            if (title) {
                card.title = title;
                updateCard(card);
            }
            return;
        }

        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Edit Card',
            width: 400,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: true,
            contentTemplate: function(container) {
                const form = $('<div>').appendTo(container);

                form.dxForm({
                    formData: { ...card },
                    items: [
                        {
                            dataField: 'title',
                            label: { text: 'Title' },
                            validationRules: [{ type: 'required' }]
                        },
                        {
                            dataField: 'description',
                            label: { text: 'Description' },
                            editorType: 'dxTextArea',
                            editorOptions: {
                                height: 80,
                                placeholder: 'Add detailed notes...'
                            }
                        },
                        {
                            dataField: 'priority',
                            label: { text: 'Priority' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: [
                                    { id: 'high', text: 'High' },
                                    { id: 'normal', text: 'Normal' },
                                    { id: 'low', text: 'Low' }
                                ],
                                displayExpr: 'text',
                                valueExpr: 'id'
                            }
                        },
                        {
                            dataField: 'color',
                            label: { text: 'Color' },
                            editorType: 'dxColorBox'
                        },
                        {
                            dataField: 'dueDate',
                            label: { text: 'Due Date' },
                            editorType: 'dxDateBox',
                            editorOptions: {
                                type: 'date',
                                value: card.dueDate ? new Date(card.dueDate) : null
                            }
                        },
                        {
                            dataField: 'salespersonId',
                            label: { text: 'Assigned To' },
                            editorType: 'dxSelectBox',
                            visible: boardState.swimlanesEnabled,
                            editorOptions: {
                                items: [
                                    { id: null, name: '(Unassigned)' },
                                    ...boardState.boardSalespeople
                                ],
                                displayExpr: 'name',
                                valueExpr: 'id',
                                placeholder: 'Select person...'
                            }
                        },
                        {
                            itemType: 'group',
                            caption: 'Labels',
                            colSpan: 2,
                            template: function(data, itemElement) {
                                const formInstance = form.dxForm('instance');
                                const formData = formInstance.option('formData');
                                if (!formData.labelIds) formData.labelIds = card.labelIds ? [...card.labelIds] : [];
                                renderLabelSelector(itemElement, formData.labelIds);
                            }
                        }
                    ]
                });

                // After the form is created, add custom fields
                renderCustomFieldsInCardDialog(container, card);

                $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                    $('<div>').dxButton({
                        text: 'Save',
                        type: 'success',
                        onClick: function() {
                            const formData = form.dxForm('instance').option('formData');
                            Object.assign(card, formData);
                            updateCard(card);
                            popup.dxPopup('instance').hide();
                        }
                    }),
                    $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                        text: 'Delete',
                        type: 'danger',
                        onClick: function() {
                            if (confirm('Delete this card?')) {
                                removeCard(card.id);
                                popup.dxPopup('instance').hide();
                            }
                        }
                    }),
                    $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                        text: 'Cancel',
                        onClick: function() {
                            popup.dxPopup('instance').hide();
                        }
                    })
                ).appendTo(container);
            }
        });
    }

    /**
     * Compute common values for multi-edit dialog
     * Returns actual value if all cards match, or MULTI_EDIT_MIXED if values differ
     */
    function computeMultiEditValues() {
        const cardIds = Array.from(boardState.selectedCardIds);
        const cards = cardIds.map(id => boardState.cards.find(c => c.id === id)).filter(Boolean);

        if (cards.length === 0) return null;

        const first = cards[0];
        return {
            cardIds: cardIds,
            count: cards.length,
            priority: cards.every(c => c.priority === first.priority) ? first.priority : MULTI_EDIT_MIXED,
            color: cards.every(c => c.color === first.color) ? first.color : MULTI_EDIT_MIXED,
            dueDate: cards.every(c => c.dueDate === first.dueDate) ? first.dueDate : MULTI_EDIT_MIXED
        };
    }

    /**
     * Show multi-edit dialog for selected cards
     */
    function showMultiEditDialog() {
        const values = computeMultiEditValues();
        if (!values || values.count === 0) return;

        // If only one card selected, use normal edit dialog
        if (values.count === 1) {
            const card = boardState.cards.find(c => c.id === values.cardIds[0]);
            if (card) showEditCardDialog(card);
            return;
        }

        // Track which fields the user has changed
        const dirtyFields = { priority: false, color: false, dueDate: false };

        // Build priority items - include "Mixed" option if values differ
        const priorityItems = [
            { id: 'high', text: 'High' },
            { id: 'normal', text: 'Normal' },
            { id: 'low', text: 'Low' }
        ];
        if (values.priority === MULTI_EDIT_MIXED) {
            priorityItems.unshift({ id: MULTI_EDIT_MIXED, text: 'Mixed - keep original' });
        }

        const popup = $('<div>').appendTo('body').dxPopup({
            title: `Edit ${values.count} Cards`,
            width: 450,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: true,
            contentTemplate: function(container) {
                // Info banner
                $('<div>').css({
                    padding: '10px 15px',
                    marginBottom: '15px',
                    backgroundColor: '#e3f2fd',
                    borderRadius: '4px',
                    color: '#1565c0',
                    fontSize: '13px'
                }).html(`<strong>Editing ${values.count} cards.</strong> Only fields you change will be updated.`).appendTo(container);

                const form = $('<div>').appendTo(container);

                form.dxForm({
                    formData: {
                        priority: values.priority,
                        color: values.color === MULTI_EDIT_MIXED ? null : values.color,
                        dueDate: values.dueDate === MULTI_EDIT_MIXED ? null : (values.dueDate ? new Date(values.dueDate) : null)
                    },
                    items: [
                        {
                            dataField: 'priority',
                            label: { text: 'Priority' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: priorityItems,
                                displayExpr: 'text',
                                valueExpr: 'id',
                                onValueChanged: () => { dirtyFields.priority = true; }
                            }
                        },
                        {
                            dataField: 'color',
                            label: { text: 'Color' },
                            editorType: 'dxColorBox',
                            editorOptions: {
                                placeholder: values.color === MULTI_EDIT_MIXED ? 'Mixed - click to set all' : '',
                                onValueChanged: () => { dirtyFields.color = true; }
                            }
                        },
                        {
                            dataField: 'dueDate',
                            label: { text: 'Due Date' },
                            editorType: 'dxDateBox',
                            editorOptions: {
                                type: 'date',
                                placeholder: values.dueDate === MULTI_EDIT_MIXED ? 'Mixed - click to set all' : '',
                                onValueChanged: () => { dirtyFields.dueDate = true; }
                            }
                        }
                    ]
                });

                // Button row
                $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                    $('<div>').css({ display: 'inline-block' }).dxButton({
                        text: 'Apply Changes',
                        type: 'success',
                        onClick: function() {
                            const formData = form.dxForm('instance').option('formData');
                            applyMultiEditChanges(values.cardIds, formData, dirtyFields);
                            popup.dxPopup('instance').hide();
                        }
                    }),
                    $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                        text: 'Cancel',
                        onClick: function() {
                            popup.dxPopup('instance').hide();
                        }
                    })
                ).appendTo(container);
            },
            onHidden: function() {
                popup.remove();
            }
        });
    }

    /**
     * Apply multi-edit changes to selected cards
     * Only updates fields that the user actually changed
     */
    function applyMultiEditChanges(cardIds, formData, dirtyFields) {
        const changedFields = [];

        cardIds.forEach(cardId => {
            const card = boardState.cards.find(c => c.id === cardId);
            if (!card) return;

            if (dirtyFields.priority && formData.priority !== MULTI_EDIT_MIXED) {
                card.priority = formData.priority;
                if (!changedFields.includes('priority')) changedFields.push('priority');
            }

            if (dirtyFields.color && formData.color) {
                card.color = formData.color;
                if (!changedFields.includes('color')) changedFields.push('color');
            }

            if (dirtyFields.dueDate) {
                card.dueDate = formData.dueDate ? formatDateForStorage(formData.dueDate) : '';
                if (!changedFields.includes('due date')) changedFields.push('due date');
            }
        });

        // Re-render and notify
        renderBoard();
        clearSelection();

        // Send update to C#
        sendToCSharp('CardsUpdated', {
            cardIds: cardIds,
            changedFields: changedFields
        });

        // Show success notification
        if (changedFields.length > 0) {
            DevExpress.ui.notify({
                message: `Updated ${changedFields.join(', ')} for ${cardIds.length} cards`,
                type: 'success',
                displayTime: 3000
            });
        }
    }

    /**
     * Show column settings dialog
     */
    function showColumnSettingsDialog(column) {
        if (typeof DevExpress === 'undefined') {
            alert('DevExtreme not loaded');
            return;
        }

        // Close any existing popup
        if (boardState.columnSettingsPopup) {
            boardState.columnSettingsPopup.dispose();
        }

        const popup = $('<div>').appendTo('body').dxPopup({
            title: `Column Settings: ${column.title}`,
            width: 500,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: false,
            showCloseButton: true,
            contentTemplate: function(container) {
                const form = $('<div>').appendTo(container);

                form.dxForm({
                    formData: {
                        title: column.title || '',
                        wipLimit: column.wipLimit || 0,
                        headerColor: column.headerColor || '#ebecf0',
                        headerTextColor: column.headerTextColor || '#172b4d',
                        description: column.description || '',
                        // Template fields
                        defaultPriority: column.template?.defaultPriority || 'normal',
                        defaultColor: column.template?.defaultColor || '#1976d2',
                        defaultDueDaysFromNow: column.template?.defaultDueDaysFromNow || null,
                        defaultSwimlane: column.template?.defaultSwimlane || ''
                    },
                    labelLocation: 'top',
                    items: [
                        {
                            itemType: 'tabbed',
                            tabs: [
                                {
                                    title: 'Basic Settings',
                                    items: [
                                        {
                                            dataField: 'title',
                                            label: { text: 'Column Title' },
                                            validationRules: [{ type: 'required', message: 'Title is required' }]
                                        },
                                        {
                                            dataField: 'wipLimit',
                                            label: { text: 'WIP Limit (0 = unlimited)' },
                                            editorType: 'dxNumberBox',
                                            editorOptions: {
                                                min: 0,
                                                showSpinButtons: true
                                            }
                                        },
                                        {
                                            dataField: 'description',
                                            label: { text: 'Description' },
                                            editorType: 'dxTextArea',
                                            editorOptions: {
                                                height: 80
                                            }
                                        },
                                        {
                                            dataField: 'headerColor',
                                            label: { text: 'Header Background Color' },
                                            editorType: 'dxColorBox'
                                        },
                                        {
                                            dataField: 'headerTextColor',
                                            label: { text: 'Header Text Color' },
                                            editorType: 'dxColorBox'
                                        }
                                    ]
                                },
                                {
                                    title: 'Card Template',
                                    items: [
                                        {
                                            template: function() {
                                                return $('<div>').css({ marginBottom: '15px', color: '#666', fontSize: '13px' })
                                                    .text('New cards created in this column will use these default values.');
                                            }
                                        },
                                        {
                                            dataField: 'defaultPriority',
                                            label: { text: 'Default Priority' },
                                            editorType: 'dxSelectBox',
                                            editorOptions: {
                                                items: [
                                                    { id: 'high', text: 'High' },
                                                    { id: 'normal', text: 'Normal' },
                                                    { id: 'low', text: 'Low' }
                                                ],
                                                displayExpr: 'text',
                                                valueExpr: 'id'
                                            }
                                        },
                                        {
                                            dataField: 'defaultColor',
                                            label: { text: 'Default Card Color' },
                                            editorType: 'dxColorBox'
                                        },
                                        {
                                            dataField: 'defaultDueDaysFromNow',
                                            label: { text: 'Default Due Date (days from creation)' },
                                            editorType: 'dxNumberBox',
                                            editorOptions: {
                                                min: 0,
                                                showSpinButtons: true,
                                                placeholder: 'No default'
                                            }
                                        },
                                        {
                                            dataField: 'defaultSwimlane',
                                            label: { text: 'Default Swimlane' },
                                            editorType: 'dxSelectBox',
                                            editorOptions: {
                                                items: boardState.swimlanes.length > 0
                                                    ? [{ id: '', title: 'None' }, ...boardState.swimlanes]
                                                    : [{ id: '', title: 'None' }],
                                                displayExpr: 'title',
                                                valueExpr: 'id'
                                            }
                                        }
                                    ]
                                },
                                {
                                    title: 'Automation',
                                    items: [
                                        {
                                            template: function(data, itemElement) {
                                                const rulesContainer = $('<div>').appendTo(itemElement);

                                                // Info text
                                                $('<div>').css({ marginBottom: '15px', color: '#666', fontSize: '13px' })
                                                    .text('Automation rules execute when cards enter, exit, or exceed WIP limit in this column.')
                                                    .appendTo(rulesContainer);

                                                // Rules list
                                                const rulesList = $('<div id="columnRulesList">').appendTo(rulesContainer);
                                                renderAutomationRules(rulesList, column);

                                                // Add rule button
                                                $('<div>').css({ marginTop: '15px' }).dxButton({
                                                    text: 'Add Rule',
                                                    icon: 'add',
                                                    type: 'default',
                                                    onClick: function() {
                                                        showAddRuleDialog(column, function() {
                                                            renderAutomationRules(rulesList, column);
                                                        });
                                                    }
                                                }).appendTo(rulesContainer);
                                            }
                                        }
                                    ]
                                }
                            ]
                        }
                    ]
                });

                // Button row
                const buttonContainer = $('<div>').css({ marginTop: '20px', display: 'flex', justifyContent: 'space-between' }).appendTo(container);

                // Left side - Delete button
                const leftButtons = $('<div>').appendTo(buttonContainer);
                $('<div>').dxButton({
                    text: 'Delete Column',
                    icon: 'trash',
                    type: 'danger',
                    onClick: function() {
                        const cardCount = boardState.cards.filter(c => c.column === column.id).length;
                        if (cardCount > 0) {
                            DevExpress.ui.notify({
                                message: `Cannot delete column: ${cardCount} cards exist. Move or delete cards first.`,
                                type: 'error',
                                displayTime: 4000
                            });
                            return;
                        }

                        if (confirm(`Delete column "${column.title}"?`)) {
                            removeColumn(column.id);
                            popup.dxPopup('instance').hide();
                        }
                    }
                }).appendTo(leftButtons);

                // Right side - Save and Cancel
                const rightButtons = $('<div>').css({ display: 'flex', gap: '10px' }).appendTo(buttonContainer);
                $('<div>').dxButton({
                    text: 'Save',
                    type: 'success',
                    onClick: function() {
                        const formInstance = form.dxForm('instance');
                        const validationResult = formInstance.validate();
                        if (validationResult.isValid) {
                            const formData = formInstance.option('formData');
                            updateColumnSettings(column.id, formData);
                            popup.dxPopup('instance').hide();
                        }
                    }
                }).appendTo(rightButtons);
                $('<div>').dxButton({
                    text: 'Cancel',
                    onClick: function() {
                        popup.dxPopup('instance').hide();
                    }
                }).appendTo(rightButtons);
            },
            onHidden: function() {
                boardState.columnSettingsPopup = null;
                popup.remove();
            }
        });

        boardState.columnSettingsPopup = popup.dxPopup('instance');
    }

    /**
     * Update column settings
     */
    function updateColumnSettings(columnId, settings) {
        const column = boardState.columns.find(c => c.id === columnId);
        if (!column) return;

        // Update basic settings
        column.title = settings.title;
        column.wipLimit = settings.wipLimit;
        column.headerColor = settings.headerColor;
        column.headerTextColor = settings.headerTextColor;
        column.description = settings.description;

        // Update template
        column.template = {
            defaultPriority: settings.defaultPriority,
            defaultColor: settings.defaultColor,
            defaultDueDaysFromNow: settings.defaultDueDaysFromNow || null,
            defaultSwimlane: settings.defaultSwimlane || ''
        };

        // Re-render board
        renderBoard();

        // Notify C#
        sendToCSharp('ColumnUpdated', {
            columnId: columnId,
            settings: settings,
            template: column.template
        });

        DevExpress.ui.notify({
            message: 'Column settings saved',
            type: 'success',
            displayTime: 2000
        });
    }

    /**
     * Toggle column collapse
     */
    function toggleColumnCollapse(columnId) {
        const column = boardState.columns.find(c => c.id === columnId);
        if (!column) return;

        column.isCollapsed = !column.isCollapsed;
        renderBoard();

        sendToCSharp('ColumnCollapsed', {
            columnId: columnId,
            isCollapsed: column.isCollapsed
        });
    }

    /**
     * Remove a column
     */
    function removeColumn(columnId) {
        boardState.columns = boardState.columns.filter(c => c.id !== columnId);
        renderBoard();
        sendToCSharp('ColumnRemoved', { columnId: columnId });
    }

    /**
     * Add a new column
     */
    function addNewColumn() {
        const newId = 'col_' + Date.now();
        const newColumn = {
            id: newId,
            title: 'New Column',
            displayOrder: boardState.columns.length,
            wipLimit: 0,
            headerColor: '#ebecf0',
            headerTextColor: '#172b4d',
            isCollapsed: false,
            description: '',
            template: { defaultPriority: 'normal', defaultColor: '#1976d2' }
        };

        boardState.columns.push(newColumn);
        renderBoard();

        // Show settings dialog for the new column
        showColumnSettingsDialog(newColumn);

        sendToCSharp('ColumnAdded', {
            columnId: newId,
            column: newColumn
        });
    }

    /**
     * Add a new card
     */
    function addCard(cardData) {
        const newId = Math.max(0, ...boardState.cards.map(c => c.id)) + 1;
        const columnCards = boardState.cards.filter(c => c.column === cardData.column);

        const newCard = {
            id: newId,
            title: cardData.title,
            column: cardData.column,
            priority: cardData.priority || 'normal',
            color: cardData.color || '#1976d2',
            dueDate: cardData.dueDate ? formatDateForStorage(cardData.dueDate) : '',
            description: cardData.description || '',
            labelIds: cardData.labelIds || [],
            swimlane: '',
            order: columnCards.length
        };

        boardState.cards.push(newCard);
        renderBoard();

        sendToCSharp('CardAdded', { cardId: newId, columnId: cardData.column });
    }

    /**
     * Update an existing card
     */
    function updateCard(card) {
        if (card.dueDate && typeof card.dueDate !== 'string') {
            card.dueDate = formatDateForStorage(card.dueDate);
        }

        renderBoard();
        sendToCSharp('CardUpdated', { cardId: card.id, card: card });
    }

    /**
     * Remove a card
     */
    function removeCard(cardId) {
        boardState.cards = boardState.cards.filter(c => c.id !== cardId);
        renderBoard();
        sendToCSharp('CardRemoved', { cardId: cardId });
    }

    /**
     * Filter cards by priority (legacy - now uses applyAllFilters)
     */
    function filterByPriority(priority) {
        boardState.currentFilter = priority;
        applyAllFilters();
    }

    /**
     * Clear all filters
     */
    function clearFilters() {
        boardState.currentFilter = 'all';
        boardState.currentLabelFilters = [];
        boardState.currentPastDueFilter = false;
        document.querySelectorAll('.kanban-card.filtered-out, .kanban-card.filter-hidden').forEach(el => {
            el.classList.remove('filtered-out', 'filter-hidden');
        });
    }

    /**
     * Initialize board selector dropdown
     */
    function initializeBoardSelector() {
        if (typeof DevExpress === 'undefined' || !$('#boardSelector').length) {
            return;
        }

        const selectorInstance = $('#boardSelector').dxDropDownButton({
            text: boardState.currentBoardName || 'Select Board',
            icon: 'folder',
            displayExpr: 'name',
            keyExpr: 'id',
            items: boardState.boards,
            dropDownOptions: {
                width: 250
            },
            onItemClick: function(e) {
                if (e.itemData && e.itemData.id !== boardState.currentBoardId) {
                    switchBoard(e.itemData.id);
                }
            }
        }).dxDropDownButton('instance');

        // Store reference for updates
        window.boardSelectorInstance = selectorInstance;
    }

    /**
     * Switch to a different board
     */
    function switchBoard(boardId) {
        boardState.currentBoardId = boardId;
        const board = boardState.boards.find(b => b.id === boardId);
        if (board) {
            boardState.currentBoardName = board.name;
            updateBoardSelectorText();
        }
        sendToCSharp('BoardSwitched', { boardId: boardId });
    }

    /**
     * Update board selector button text
     */
    function updateBoardSelectorText() {
        if (window.boardSelectorInstance) {
            window.boardSelectorInstance.option('text', boardState.currentBoardName || 'Select Board');
            window.boardSelectorInstance.option('items', boardState.boards);
        }
    }

    /**
     * Toggle swimlane collapsed state
     */
    function toggleSwimlane(swimlaneEl) {
        swimlaneEl.classList.toggle('collapsed');
        const header = swimlaneEl.querySelector('.kanban-swimlane-header');
        header.classList.toggle('collapsed');
    }

    /**
     * Handle messages from C#
     */
    window.onCSharpMessage = function(action, data) {
        if (CONFIG.debug) {
            console.log('Handling action:', action, data);
        }

        try {
            switch (action) {
                case 'LoadBoard':
                    if (data) {
                        boardState.columns = data.columns || boardState.columns;
                        boardState.cards = data.cards || boardState.cards;
                        boardState.swimlanes = data.swimlanes || boardState.swimlanes;
                        boardState.swimlanesEnabled = data.swimlanesEnabled || false;
                    }
                    renderBoard();
                    break;

                case 'AddCard':
                    addCard(data);
                    break;

                case 'RemoveCard':
                    removeCard(data.cardId);
                    break;

                case 'UpdateCard':
                    const card = boardState.cards.find(c => c.id === data.id);
                    if (card) {
                        Object.assign(card, data);
                        renderBoard();
                    }
                    break;

                case 'MoveCard':
                    const cardToMove = boardState.cards.find(c => c.id === data.cardId);
                    if (cardToMove) {
                        cardToMove.column = data.targetColumnId;
                        cardToMove.order = data.targetIndex;
                        renderBoard();
                    }
                    break;

                case 'FilterByPriority':
                    filterByPriority(data.priority);
                    break;

                case 'ClearFilters':
                    clearFilters();
                    break;

                case 'SelectCards':
                    if (data && data.cardIds) {
                        boardState.selectedCardIds = new Set(data.cardIds);
                        updateSelectionVisuals();
                    }
                    break;

                case 'ClearSelection':
                    clearSelection();
                    break;

                case 'BoardDataUpdated':
                    // Re-render board with new data
                    if (data.columns) boardState.columns = data.columns;
                    if (data.cards) boardState.cards = data.cards;
                    if (data.currentBoardId) boardState.currentBoardId = data.currentBoardId;
                    if (data.currentBoardName) boardState.currentBoardName = data.currentBoardName;
                    if (data.boards) boardState.boards = data.boards;
                    renderBoard();
                    updateBoardSelectorText();
                    break;

                case 'Search':
                    // Search cards from C# COM interface
                    if (data && data.query !== undefined) {
                        const searchInput = document.getElementById('searchInput');
                        if (searchInput) {
                            searchInput.value = data.query;
                            const clearButton = document.getElementById('clearSearch');
                            if (clearButton) {
                                clearButton.classList.toggle('visible', data.query.length > 0);
                            }
                        }
                        searchCards(data.query);
                    }
                    break;

                case 'ClearSearch':
                    // Clear search from C# COM interface
                    clearSearch();
                    break;

                case 'OrderDetailsLoaded':
                    renderOrderSidebar(data);
                    break;

                default:
                    console.warn('Unknown action:', action);
            }
        } catch (error) {
            console.error('Error handling action ' + action + ':', error);
            sendToCSharp('Error', { action: action, error: error.message });
        }
    };

    // Global functions for C# to call
    window.loadKanbanBoard = function(data) {
        if (data) {
            boardState.columns = data.columns || boardState.columns;
            boardState.cards = data.cards || boardState.cards;
            boardState.swimlanes = data.swimlanes || boardState.swimlanes;
            boardState.swimlanesEnabled = data.swimlanesEnabled || false;
            boardState.labels = data.labels || boardState.labels;
            boardState.priorities = data.priorities || boardState.priorities;
            boardState.allSalespeople = data.allSalespeople || [];
            boardState.boardSalespeople = data.boardSalespeople || [];
        }
        updateLabelFilterOptions();
        updatePriorityFilterOptions();
        seedDefaultPriorities();
        renderBoard();
    };

    window.addCard = function(cardData) {
        addCard(cardData);
    };

    window.removeCard = function(cardId) {
        removeCard(cardId);
    };

    window.updateCard = function(cardData) {
        const card = boardState.cards.find(c => c.id === cardData.id);
        if (card) {
            Object.assign(card, cardData);
            renderBoard();
        }
    };

    window.moveCard = function(cardId, targetColumnId, targetIndex) {
        const card = boardState.cards.find(c => c.id === cardId);
        if (card) {
            card.column = targetColumnId;
            card.order = targetIndex;
            renderBoard();
        }
    };

    window.filterByPriority = function(priority) {
        filterByPriority(priority);
    };

    window.clearFilters = function() {
        clearFilters();
    };

    window.applyAllFilters = function() {
        applyAllFilters();
    };

    window.updateFilterBadge = function() {
        updateFilterBadge();
    };

    window.setCardSwimlane = function(cardId, swimlaneId) {
        const card = boardState.cards.find(c => c.id === cardId);
        if (card) {
            card.swimlane = swimlaneId;
            renderBoard();
        }
    };

    // Column management global functions for C# to call
    window.addColumn = function(columnData, insertIndex) {
        if (insertIndex >= 0 && insertIndex < boardState.columns.length) {
            boardState.columns.splice(insertIndex, 0, columnData);
            // Update display order
            boardState.columns.forEach((col, idx) => { col.displayOrder = idx; });
        } else {
            boardState.columns.push(columnData);
        }
        renderBoard();
    };

    window.updateColumn = function(columnData) {
        const index = boardState.columns.findIndex(c => c.id === columnData.id);
        if (index >= 0) {
            boardState.columns[index] = columnData;
            renderBoard();
        }
    };

    window.removeColumn = function(columnId) {
        boardState.columns = boardState.columns.filter(c => c.id !== columnId);
        renderBoard();
    };

    window.reorderColumns = function(columnIdsJson) {
        const columnIds = typeof columnIdsJson === 'string' ? JSON.parse(columnIdsJson) : columnIdsJson;
        const reordered = [];
        columnIds.forEach((id, idx) => {
            const col = boardState.columns.find(c => c.id === id);
            if (col) {
                col.displayOrder = idx;
                reordered.push(col);
            }
        });
        boardState.columns = reordered;
        renderBoard();
    };

    window.setColumnWipLimit = function(columnId, limit) {
        const column = boardState.columns.find(c => c.id === columnId);
        if (column) {
            column.wipLimit = limit;
            renderBoard();
        }
    };

    window.toggleColumnCollapse = function(columnId) {
        const column = boardState.columns.find(c => c.id === columnId);
        if (column) {
            column.isCollapsed = !column.isCollapsed;
            renderBoard();
        }
    };

    /**
     * Send message to C# host
     * Uses host object bridge for reliable communication in COM environments
     */
    function sendToCSharp(action, data) {
        const message = JSON.stringify({ action: action, data: data });

        try {
            // Primary: Host object bridge (reliable for COM)
            if (typeof chrome !== 'undefined' &&
                chrome.webview &&
                chrome.webview.hostObjects &&
                chrome.webview.hostObjects.sync &&
                chrome.webview.hostObjects.sync.bridge) {

                chrome.webview.hostObjects.sync.bridge.ReceiveMessage(message);
                if (CONFIG.debug) {
                    console.log('Sent to C# via bridge:', action, data);
                }
                return;
            }

            // Fallback: postMessage with stringified JSON
            if (typeof chrome !== 'undefined' && chrome.webview) {
                chrome.webview.postMessage(message);
                if (CONFIG.debug) {
                    console.log('Sent to C# via postMessage:', action, data);
                }
                return;
            }

            console.warn('C# communication unavailable. Action:', action);
        } catch (error) {
            console.error('Error sending to C#:', action, error);
        }
    }

    // Helper functions
    function escapeHtml(text) {
        const div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }

    function formatDateForStorage(date) {
        if (!date) return '';
        const d = new Date(date);
        // Use UTC methods - DevExtreme calendar returns UTC midnight dates
        const year = d.getUTCFullYear();
        const month = String(d.getUTCMonth() + 1).padStart(2, '0');
        const day = String(d.getUTCDate()).padStart(2, '0');
        return `${year}-${month}-${day}`;
    }

    function parseDateFromStorage(dateStr) {
        if (!dateStr) return null;
        const [year, month, day] = dateStr.split('-').map(Number);
        // Create UTC date to match DevExtreme calendar's expectation
        return new Date(Date.UTC(year, month - 1, day));
    }

    function showError(message) {
        console.error(message);
        const container = document.getElementById('container');
        const errorDiv = document.createElement('div');
        errorDiv.className = 'error-message';
        errorDiv.textContent = message;
        container.insertBefore(errorDiv, container.firstChild);
    }

    /**
     * Render automation rules for a column
     */
    function renderAutomationRules(container, column) {
        container.empty();

        const rules = column.automationRules || [];

        if (rules.length === 0) {
            $('<div>').css({ padding: '20px', textAlign: 'center', color: '#999' })
                .text('No automation rules configured')
                .appendTo(container);
            return;
        }

        rules.forEach((rule, index) => {
            const ruleEl = $('<div>').css({
                padding: '10px 12px',
                marginBottom: '8px',
                backgroundColor: '#f5f7fa',
                borderRadius: '4px',
                borderLeft: `3px solid ${rule.isEnabled ? '#4caf50' : '#bdbdbd'}`,
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center'
            }).appendTo(container);

            // Rule info
            const infoDiv = $('<div>').appendTo(ruleEl);
            $('<div>').css({ fontWeight: '500', marginBottom: '4px' }).text(rule.ruleName).appendTo(infoDiv);
            const actionValue = formatActionValue(rule.actionType, rule.actionConfig);
            const actionText = actionValue ? `${formatActionType(rule.actionType)}: ${actionValue}` : formatActionType(rule.actionType);
            $('<div>').css({ fontSize: '12px', color: '#666' })
                .text(`${formatTriggerType(rule.triggerType)} → ${actionText}`)
                .appendTo(infoDiv);

            // Actions
            const actionsDiv = $('<div>').css({ display: 'flex', gap: '8px' }).appendTo(ruleEl);

            // Toggle enable/disable
            $('<div>').dxButton({
                icon: rule.isEnabled ? 'check' : 'close',
                hint: rule.isEnabled ? 'Disable' : 'Enable',
                stylingMode: 'text',
                onClick: function() {
                    rule.isEnabled = !rule.isEnabled;
                    renderAutomationRules(container, column);
                    sendToCSharp('RuleUpdated', { columnId: column.id, rule: rule });
                }
            }).appendTo(actionsDiv);

            // Delete
            $('<div>').dxButton({
                icon: 'trash',
                hint: 'Delete rule',
                stylingMode: 'text',
                onClick: function() {
                    if (confirm(`Delete rule "${rule.ruleName}"?`)) {
                        column.automationRules.splice(index, 1);
                        renderAutomationRules(container, column);
                        sendToCSharp('RuleDeleted', { columnId: column.id, ruleId: rule.id });
                    }
                }
            }).appendTo(actionsDiv);
        });
    }

    function formatTriggerType(type) {
        const types = {
            'on_enter': 'When card enters',
            'on_exit': 'When card exits',
            'on_wip_exceeded': 'When WIP exceeded'
        };
        return types[type] || type;
    }

    function formatActionType(type) {
        const types = {
            'set_priority': 'Set priority',
            'set_color': 'Set color',
            'move_to_column': 'Move to column'
        };
        return types[type] || type;
    }

    function formatActionValue(actionType, actionConfig) {
        try {
            const config = JSON.parse(actionConfig);
            if (actionType === 'move_to_column') {
                if (config.value === '__previous__') {
                    return '(Previous Column)';
                }
                const column = boardState.columns.find(c => c.id === config.value);
                return column ? column.title : config.value;
            }
            return config.value || '';
        } catch (e) {
            return '';
        }
    }

    /**
     * Show dialog to add a new automation rule
     */
    function showAddRuleDialog(column, onSave) {
        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Add Automation Rule',
            width: 450,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: false,
            showCloseButton: true,
            contentTemplate: function(container) {
                const form = $('<div>').appendTo(container);

                form.dxForm({
                    formData: {
                        ruleName: '',
                        triggerType: 'on_enter',
                        actionType: 'set_priority',
                        actionValue: 'high'
                    },
                    labelLocation: 'top',
                    items: [
                        {
                            dataField: 'ruleName',
                            label: { text: 'Rule Name' },
                            validationRules: [{ type: 'required', message: 'Rule name is required' }]
                        },
                        {
                            dataField: 'triggerType',
                            label: { text: 'Trigger' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: [
                                    { id: 'on_enter', text: 'When card enters column' },
                                    { id: 'on_exit', text: 'When card exits column' },
                                    { id: 'on_wip_exceeded', text: 'When WIP limit exceeded' }
                                ],
                                displayExpr: 'text',
                                valueExpr: 'id'
                            }
                        },
                        {
                            dataField: 'actionType',
                            label: { text: 'Action' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: [
                                    { id: 'set_priority', text: 'Set card priority' },
                                    { id: 'set_color', text: 'Set card color' },
                                    { id: 'move_to_column', text: 'Move to column' }
                                ],
                                displayExpr: 'text',
                                valueExpr: 'id',
                                onValueChanged: function(e) {
                                    // Update value field based on action type
                                    const valueField = form.dxForm('instance').getEditor('actionValue');
                                    if (e.value === 'set_priority') {
                                        valueField.option('items', [
                                            { id: 'high', text: 'High' },
                                            { id: 'normal', text: 'Normal' },
                                            { id: 'low', text: 'Low' }
                                        ]);
                                    } else if (e.value === 'move_to_column') {
                                        const columnOptions = [
                                            { id: '__previous__', text: '(Previous Column)' },
                                            ...boardState.columns
                                                .filter(c => c.id !== column.id)
                                                .map(c => ({ id: c.id, text: c.title }))
                                        ];
                                        valueField.option('items', columnOptions);
                                    }
                                }
                            }
                        },
                        {
                            dataField: 'actionValue',
                            label: { text: 'Value' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: [
                                    { id: 'high', text: 'High' },
                                    { id: 'normal', text: 'Normal' },
                                    { id: 'low', text: 'Low' }
                                ],
                                displayExpr: 'text',
                                valueExpr: 'id'
                            }
                        }
                    ]
                });

                // Buttons
                $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                    $('<div>').css({ display: 'inline-block' }).dxButton({
                        text: 'Add Rule',
                        type: 'success',
                        onClick: function() {
                            const formInstance = form.dxForm('instance');
                            if (formInstance.validate().isValid) {
                                const data = formInstance.option('formData');
                                const newRule = {
                                    id: Date.now(),
                                    ruleName: data.ruleName,
                                    triggerType: data.triggerType,
                                    actionType: data.actionType,
                                    actionConfig: JSON.stringify({ value: data.actionValue }),
                                    isEnabled: true,
                                    displayOrder: (column.automationRules || []).length
                                };

                                if (!column.automationRules) {
                                    column.automationRules = [];
                                }
                                column.automationRules.push(newRule);

                                sendToCSharp('RuleAdded', { columnId: column.id, rule: newRule });
                                popup.dxPopup('instance').hide();
                                if (onSave) onSave();
                            }
                        }
                    }),
                    $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                        text: 'Cancel',
                        onClick: function() {
                            popup.dxPopup('instance').hide();
                        }
                    })
                ).appendTo(container);
            },
            onHidden: function() {
                popup.remove();
            }
        });
    }

    /**
     * Execute automation rules for a card
     */
    function executeAutomationRules(card, triggerType, oldColumnId, newColumnId) {
        let column = null;
        let rules = [];

        if (triggerType === 'on_enter' && newColumnId) {
            column = boardState.columns.find(c => c.id === newColumnId);
        } else if (triggerType === 'on_exit' && oldColumnId) {
            column = boardState.columns.find(c => c.id === oldColumnId);
        } else if (triggerType === 'on_wip_exceeded' && newColumnId) {
            column = boardState.columns.find(c => c.id === newColumnId);
        }

        if (!column || !column.automationRules) return;

        rules = column.automationRules.filter(r => r.isEnabled && r.triggerType === triggerType);

        rules.forEach(rule => {
            try {
                const config = JSON.parse(rule.actionConfig);

                switch (rule.actionType) {
                    case 'set_priority':
                        card.priority = config.value;
                        break;
                    case 'set_color':
                        card.color = config.value;
                        break;
                    case 'move_to_column':
                        let targetColumn = config.value;
                        // Handle "Previous Column" special value
                        if (targetColumn === '__previous__' && oldColumnId) {
                            targetColumn = oldColumnId;
                        }
                        if (targetColumn && targetColumn !== card.column) {
                            card.column = targetColumn;
                            // Recursively execute on_enter rules for the new column
                            executeAutomationRules(card, 'on_enter', newColumnId, targetColumn);
                        }
                        break;
                }
            } catch (e) {
                console.error('Error executing rule:', rule.ruleName, e);
            }
        });
    }

    // Custom Fields state
    let customFields = [];

    /**
     * Show custom fields management dialog
     */
    function showCustomFieldsDialog() {
        if (typeof DevExpress === 'undefined') {
            alert('DevExtreme not loaded');
            return;
        }

        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Manage Custom Fields',
            width: 600,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: false,
            showCloseButton: true,
            contentTemplate: function(container) {
                // Info text
                $('<div>').css({ marginBottom: '15px', color: '#666', fontSize: '13px' })
                    .text('Define custom fields that can be added to cards for additional tracking.')
                    .appendTo(container);

                // Fields list
                const fieldsList = $('<div id="customFieldsList">').appendTo(container);
                renderCustomFieldsList(fieldsList);

                // Add field button
                $('<div>').css({ marginTop: '15px' }).dxButton({
                    text: 'Add Custom Field',
                    icon: 'add',
                    type: 'default',
                    onClick: function() {
                        showAddCustomFieldDialog(function() {
                            renderCustomFieldsList(fieldsList);
                        });
                    }
                }).appendTo(container);

                // Close button
                $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                    $('<div>').dxButton({
                        text: 'Close',
                        onClick: function() {
                            popup.dxPopup('instance').hide();
                        }
                    })
                ).appendTo(container);
            },
            onHidden: function() {
                popup.remove();
            }
        });
    }

    /**
     * Render custom fields list
     */
    function renderCustomFieldsList(container) {
        container.empty();

        if (customFields.length === 0) {
            $('<div>').css({ padding: '30px', textAlign: 'center', color: '#999' })
                .text('No custom fields defined yet')
                .appendTo(container);
            return;
        }

        customFields.forEach((field, index) => {
            const fieldEl = $('<div>').css({
                padding: '12px 15px',
                marginBottom: '8px',
                backgroundColor: '#f5f7fa',
                borderRadius: '4px',
                borderLeft: '3px solid #1976d2',
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center'
            }).appendTo(container);

            // Field info
            const infoDiv = $('<div>').appendTo(fieldEl);
            $('<div>').css({ fontWeight: '500', marginBottom: '4px' }).text(field.fieldLabel).appendTo(infoDiv);
            $('<div>').css({ fontSize: '12px', color: '#666' })
                .text(`Type: ${formatFieldType(field.fieldType)}${field.isRequired ? ' (Required)' : ''}`)
                .appendTo(infoDiv);

            // Actions
            const actionsDiv = $('<div>').css({ display: 'flex', gap: '8px' }).appendTo(fieldEl);

            // Edit
            $('<div>').dxButton({
                icon: 'edit',
                hint: 'Edit field',
                stylingMode: 'text',
                onClick: function() {
                    showEditCustomFieldDialog(field, function() {
                        renderCustomFieldsList(container);
                    });
                }
            }).appendTo(actionsDiv);

            // Delete
            $('<div>').dxButton({
                icon: 'trash',
                hint: 'Delete field',
                stylingMode: 'text',
                onClick: function() {
                    if (confirm(`Delete custom field "${field.fieldLabel}"?`)) {
                        customFields.splice(index, 1);
                        renderCustomFieldsList(container);
                        sendToCSharp('CustomFieldDeleted', { fieldId: field.id });
                    }
                }
            }).appendTo(actionsDiv);
        });
    }

    function formatFieldType(type) {
        const types = {
            'text': 'Text',
            'number': 'Number',
            'date': 'Date',
            'dropdown': 'Dropdown',
            'checkbox': 'Checkbox'
        };
        return types[type] || type;
    }

    /**
     * Show dialog to add a custom field
     */
    function showAddCustomFieldDialog(onSave) {
        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Add Custom Field',
            width: 450,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: false,
            showCloseButton: true,
            contentTemplate: function(container) {
                const form = $('<div>').appendTo(container);

                form.dxForm({
                    formData: {
                        fieldName: '',
                        fieldLabel: '',
                        fieldType: 'text',
                        fieldOptions: '',
                        isRequired: false
                    },
                    labelLocation: 'top',
                    items: [
                        {
                            dataField: 'fieldLabel',
                            label: { text: 'Field Label' },
                            validationRules: [{ type: 'required', message: 'Label is required' }]
                        },
                        {
                            dataField: 'fieldName',
                            label: { text: 'Field Name (internal)' },
                            validationRules: [
                                { type: 'required', message: 'Name is required' },
                                { type: 'pattern', pattern: /^[a-zA-Z][a-zA-Z0-9_]*$/, message: 'Must start with letter, only letters/numbers/underscore' }
                            ]
                        },
                        {
                            dataField: 'fieldType',
                            label: { text: 'Field Type' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: [
                                    { id: 'text', text: 'Text' },
                                    { id: 'number', text: 'Number' },
                                    { id: 'date', text: 'Date' },
                                    { id: 'dropdown', text: 'Dropdown' },
                                    { id: 'checkbox', text: 'Checkbox' }
                                ],
                                displayExpr: 'text',
                                valueExpr: 'id',
                                onValueChanged: function(e) {
                                    const optionsField = form.dxForm('instance').itemOption('fieldOptions');
                                    if (e.value === 'dropdown') {
                                        form.dxForm('instance').itemOption('fieldOptions', 'visible', true);
                                    } else {
                                        form.dxForm('instance').itemOption('fieldOptions', 'visible', false);
                                    }
                                }
                            }
                        },
                        {
                            dataField: 'fieldOptions',
                            label: { text: 'Dropdown Options (comma-separated)' },
                            visible: false,
                            editorType: 'dxTextArea',
                            editorOptions: {
                                height: 60,
                                placeholder: 'Option 1, Option 2, Option 3'
                            }
                        },
                        {
                            dataField: 'isRequired',
                            label: { text: 'Required' },
                            editorType: 'dxCheckBox'
                        }
                    ]
                });

                // Buttons
                $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                    $('<div>').css({ display: 'inline-block' }).dxButton({
                        text: 'Add Field',
                        type: 'success',
                        onClick: function() {
                            const formInstance = form.dxForm('instance');
                            if (formInstance.validate().isValid) {
                                const data = formInstance.option('formData');
                                const newField = {
                                    id: Date.now(),
                                    fieldName: data.fieldName,
                                    fieldLabel: data.fieldLabel,
                                    fieldType: data.fieldType,
                                    fieldOptions: data.fieldType === 'dropdown'
                                        ? JSON.stringify(data.fieldOptions.split(',').map(o => o.trim()).filter(o => o))
                                        : null,
                                    isRequired: data.isRequired,
                                    displayOrder: customFields.length
                                };

                                customFields.push(newField);
                                sendToCSharp('CustomFieldAdded', { field: newField });
                                popup.dxPopup('instance').hide();
                                if (onSave) onSave();
                            }
                        }
                    }),
                    $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                        text: 'Cancel',
                        onClick: function() {
                            popup.dxPopup('instance').hide();
                        }
                    })
                ).appendTo(container);
            },
            onHidden: function() {
                popup.remove();
            }
        });
    }

    /**
     * Show dialog to edit a custom field
     */
    function showEditCustomFieldDialog(field, onSave) {
        const popup = $('<div>').appendTo('body').dxPopup({
            title: 'Edit Custom Field',
            width: 450,
            height: 'auto',
            showTitle: true,
            visible: true,
            dragEnabled: true,
            closeOnOutsideClick: false,
            showCloseButton: true,
            contentTemplate: function(container) {
                const form = $('<div>').appendTo(container);

                const options = field.fieldOptions ? JSON.parse(field.fieldOptions).join(', ') : '';

                form.dxForm({
                    formData: {
                        fieldLabel: field.fieldLabel,
                        fieldName: field.fieldName,
                        fieldType: field.fieldType,
                        fieldOptions: options,
                        isRequired: field.isRequired
                    },
                    labelLocation: 'top',
                    items: [
                        {
                            dataField: 'fieldLabel',
                            label: { text: 'Field Label' },
                            validationRules: [{ type: 'required' }]
                        },
                        {
                            dataField: 'fieldName',
                            label: { text: 'Field Name (internal)' },
                            editorOptions: { readOnly: true }
                        },
                        {
                            dataField: 'fieldType',
                            label: { text: 'Field Type' },
                            editorType: 'dxSelectBox',
                            editorOptions: {
                                items: [
                                    { id: 'text', text: 'Text' },
                                    { id: 'number', text: 'Number' },
                                    { id: 'date', text: 'Date' },
                                    { id: 'dropdown', text: 'Dropdown' },
                                    { id: 'checkbox', text: 'Checkbox' }
                                ],
                                displayExpr: 'text',
                                valueExpr: 'id'
                            }
                        },
                        {
                            dataField: 'fieldOptions',
                            label: { text: 'Dropdown Options (comma-separated)' },
                            visible: field.fieldType === 'dropdown',
                            editorType: 'dxTextArea',
                            editorOptions: {
                                height: 60
                            }
                        },
                        {
                            dataField: 'isRequired',
                            label: { text: 'Required' },
                            editorType: 'dxCheckBox'
                        }
                    ]
                });

                // Buttons
                $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                    $('<div>').css({ display: 'inline-block' }).dxButton({
                        text: 'Save',
                        type: 'success',
                        onClick: function() {
                            const formInstance = form.dxForm('instance');
                            if (formInstance.validate().isValid) {
                                const data = formInstance.option('formData');
                                field.fieldLabel = data.fieldLabel;
                                field.fieldType = data.fieldType;
                                field.fieldOptions = data.fieldType === 'dropdown'
                                    ? JSON.stringify(data.fieldOptions.split(',').map(o => o.trim()).filter(o => o))
                                    : null;
                                field.isRequired = data.isRequired;

                                sendToCSharp('CustomFieldUpdated', { field: field });
                                popup.dxPopup('instance').hide();
                                if (onSave) onSave();
                            }
                        }
                    }),
                    $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                        text: 'Cancel',
                        onClick: function() {
                            popup.dxPopup('instance').hide();
                        }
                    })
                ).appendTo(container);
            },
            onHidden: function() {
                popup.remove();
            }
        });
    }

    /**
     * Render custom fields in card edit dialog
     */
    function renderCustomFieldsInCardDialog(container, card) {
        if (customFields.length === 0) return;

        const fieldValues = card.customFieldValues || {};

        $('<div>').css({ marginTop: '15px', fontWeight: '600', color: '#172b4d' })
            .text('Custom Fields')
            .appendTo(container);

        customFields.forEach(field => {
            const fieldContainer = $('<div>').css({ marginTop: '10px' }).appendTo(container);

            $('<label>').css({ display: 'block', marginBottom: '5px', color: '#666', fontSize: '12px' })
                .text(field.fieldLabel + (field.isRequired ? ' *' : ''))
                .appendTo(fieldContainer);

            const currentValue = fieldValues[field.fieldName] || '';

            switch (field.fieldType) {
                case 'text':
                    $('<div>').dxTextBox({
                        value: currentValue,
                        onValueChanged: function(e) {
                            if (!card.customFieldValues) card.customFieldValues = {};
                            card.customFieldValues[field.fieldName] = e.value;
                        }
                    }).appendTo(fieldContainer);
                    break;

                case 'number':
                    $('<div>').dxNumberBox({
                        value: currentValue ? parseFloat(currentValue) : null,
                        onValueChanged: function(e) {
                            if (!card.customFieldValues) card.customFieldValues = {};
                            card.customFieldValues[field.fieldName] = e.value;
                        }
                    }).appendTo(fieldContainer);
                    break;

                case 'date':
                    $('<div>').dxDateBox({
                        value: currentValue ? new Date(currentValue) : null,
                        type: 'date',
                        onValueChanged: function(e) {
                            if (!card.customFieldValues) card.customFieldValues = {};
                            card.customFieldValues[field.fieldName] = e.value ? formatDateForStorage(e.value) : '';
                        }
                    }).appendTo(fieldContainer);
                    break;

                case 'dropdown':
                    const options = field.fieldOptions ? JSON.parse(field.fieldOptions) : [];
                    $('<div>').dxSelectBox({
                        items: options,
                        value: currentValue,
                        placeholder: 'Select...',
                        onValueChanged: function(e) {
                            if (!card.customFieldValues) card.customFieldValues = {};
                            card.customFieldValues[field.fieldName] = e.value;
                        }
                    }).appendTo(fieldContainer);
                    break;

                case 'checkbox':
                    $('<div>').dxCheckBox({
                        value: currentValue === true || currentValue === 'true',
                        text: field.fieldLabel,
                        onValueChanged: function(e) {
                            if (!card.customFieldValues) card.customFieldValues = {};
                            card.customFieldValues[field.fieldName] = e.value;
                        }
                    }).appendTo(fieldContainer);
                    break;
            }
        });
    }

    // Global functions for custom fields
    window.showCustomFieldsDialog = showCustomFieldsDialog;
    window.setCustomFields = function(fields) {
        customFields = fields || [];
    };
    window.getCustomFields = function() {
        return customFields;
    };

    /**
     * Global function for C# to set boards list
     */
    window.setBoards = function(boardsData) {
        if (typeof boardsData === 'string') {
            boardState.boards = JSON.parse(boardsData);
        } else {
            boardState.boards = boardsData || [];
        }
        updateBoardSelectorText();
    };

    /**
     * Global function for C# to set current board
     */
    window.setCurrentBoard = function(boardId, boardName) {
        boardState.currentBoardId = boardId;
        boardState.currentBoardName = boardName;
        updateBoardSelectorText();
    };

    /**
     * Global function for C# to update board list after changes
     */
    window.updateBoardList = function(boardsData, currentId, currentName) {
        if (typeof boardsData === 'string') {
            boardState.boards = JSON.parse(boardsData);
        } else {
            boardState.boards = boardsData || [];
        }
        boardState.currentBoardId = currentId;
        boardState.currentBoardName = currentName;
        updateBoardSelectorText();
    };


    // ===================================================================
    // LABEL MANAGEMENT FUNCTIONS
    // ===================================================================

/**
 * Render card labels as HTML
 */
function renderCardLabels(card) {
    const cardLabelIds = card.labelIds || [];
    if (cardLabelIds.length === 0) {
        return '';
    }

    // Get labels for this card and sort alphabetically
    const cardLabels = cardLabelIds
        .map(labelId => boardState.labels.find(l => l.id === labelId))
        .filter(label => label != null)
        .sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: 'base' }));

    const labelPills = cardLabels.map(label =>
        `<span class="label-pill" style="background-color: ${escapeHtml(label.colorHex)}">${escapeHtml(label.name)}</span>`
    ).join('');

    if (labelPills) {
        return `<div class="card-labels">${labelPills}</div>`;
    }
    return '';
}

/**
 * Show priority manager dialog
 */
function showPriorityManagerDialog() {
    if (typeof DevExpress === 'undefined') {
        alert('Priority manager requires DevExtreme');
        return;
    }

    let prioritiesListContainer;

    const popup = $('<div>').appendTo('body').dxPopup({
        title: 'Manage Priorities',
        width: 500,
        height: 600,
        showTitle: true,
        visible: true,
        dragEnabled: true,
        closeOnOutsideClick: true,
        contentTemplate: function(container) {
            // Add Priority button
            $('<div>').css({ marginBottom: '15px' }).dxButton({
                text: 'Add Priority',
                icon: 'add',
                type: 'success',
                onClick: function() {
                    showAddEditPriorityDialog(null, function() {
                        renderPrioritiesList(prioritiesListContainer);
                    });
                }
            }).appendTo(container);

            // Priorities list container
            prioritiesListContainer = $('<div>').css({
                maxHeight: '400px',
                overflowY: 'auto',
                border: '1px solid #ddd',
                borderRadius: '4px',
                padding: '10px'
            }).appendTo(container);

            renderPrioritiesList(prioritiesListContainer);

            // Info text
            $('<div>').css({
                marginTop: '15px',
                padding: '10px',
                backgroundColor: '#fff3cd',
                borderRadius: '4px',
                fontSize: '12px',
                color: '#856404'
            }).html('<strong>Note:</strong> At least one priority must exist. Priorities in use by cards cannot be deleted.').appendTo(container);

            // Close button
            $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                $('<div>').dxButton({
                    text: 'Close',
                    onClick: function() {
                        popup.dxPopup('instance').hide();
                    }
                })
            ).appendTo(container);
        },
        onHidden: function() {
            popup.remove();
        }
    });
}

/**
 * Render priorities list in the priority manager with drag-and-drop reordering
 */
function renderPrioritiesList(container) {
    container.empty();

    if (boardState.priorities.length === 0) {
        $('<div>').css({ padding: '30px', textAlign: 'center', color: '#999' })
            .text('No priorities defined. Click "Add Priority" to create one.')
            .appendTo(container);
        return;
    }

    // Sort by order
    const sortedPriorities = [...boardState.priorities].sort((a, b) => (a.order || 0) - (b.order || 0));

    // Store container reference for drag handlers
    const containerEl = container[0] || container;

    sortedPriorities.forEach(priority => {
        const priorityEl = $('<div>')
            .addClass('priority-item')
            .attr('draggable', 'true')
            .attr('data-priority-id', priority.id)
            .css({
                padding: '12px',
                marginBottom: '8px',
                backgroundColor: '#f5f7fa',
                borderRadius: '4px',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between'
            }).appendTo(container);

        // Drag handle
        const dragHandle = $('<div>').addClass('priority-drag-handle').html(
            '<svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor"><path d="M11 18c0 1.1-.9 2-2 2s-2-.9-2-2 .9-2 2-2 2 .9 2 2zm-2-8c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2zm0-6c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2zm6 4c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm0 2c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2zm0 6c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2z"/></svg>'
        ).appendTo(priorityEl);

        // Priority preview and name
        const priorityInfo = $('<div>').css({ display: 'flex', alignItems: 'center', gap: '10px', flex: 1 }).appendTo(priorityEl);
        $('<span>').css({
            width: '60px',
            height: '24px',
            backgroundColor: priority.bgColor || lightenColor(priority.color, 0.9),
            borderLeft: `4px solid ${priority.color}`,
            borderRadius: '4px',
            display: 'inline-block'
        }).appendTo(priorityInfo);
        $('<span>').css({ fontWeight: '500' }).text(priority.name).appendTo(priorityInfo);

        // Action buttons
        const actions = $('<div>').css({ display: 'flex', gap: '5px' }).appendTo(priorityEl);

        $('<div>').dxButton({
            icon: 'edit',
            hint: 'Edit',
            stylingMode: 'text',
            onClick: function() {
                showAddEditPriorityDialog(priority, function() {
                    renderPrioritiesList(container);
                });
            }
        }).appendTo(actions);

        // Only allow delete if more than one priority exists and not in use
        const cardsUsingPriority = boardState.cards.filter(c => c.priority === priority.id).length;
        const canDelete = boardState.priorities.length > 1 && cardsUsingPriority === 0;

        $('<div>').dxButton({
            icon: 'trash',
            hint: canDelete ? 'Delete' : `Cannot delete - ${cardsUsingPriority} card(s) use this priority`,
            stylingMode: 'text',
            type: 'danger',
            disabled: !canDelete,
            onClick: function() {
                if (canDelete) {
                    DevExpress.ui.dialog.confirm('Delete this priority?', 'Confirm Delete')
                        .then(function(confirmed) {
                            if (confirmed) {
                                deletePriority(priority.id);
                                renderPrioritiesList(container);
                            }
                        });
                }
            }
        }).appendTo(actions);

        // Drag event handlers
        const el = priorityEl[0];
        el.addEventListener('dragstart', function(e) {
            e.dataTransfer.effectAllowed = 'move';
            e.dataTransfer.setData('text/plain', priority.id);
            setTimeout(() => el.classList.add('dragging'), 0);
        });

        el.addEventListener('dragend', function() {
            el.classList.remove('dragging');
            // Remove drag-over from all items
            container.find('.priority-item').removeClass('drag-over');
        });

        el.addEventListener('dragover', function(e) {
            e.preventDefault();
            e.dataTransfer.dropEffect = 'move';
            const dragging = container.find('.dragging')[0];
            if (dragging && dragging !== el) {
                el.classList.add('drag-over');
            }
        });

        el.addEventListener('dragleave', function() {
            el.classList.remove('drag-over');
        });

        el.addEventListener('drop', function(e) {
            e.preventDefault();
            el.classList.remove('drag-over');
            const draggedId = e.dataTransfer.getData('text/plain');
            const targetId = priority.id;
            if (draggedId && draggedId !== targetId) {
                reorderPriorities(draggedId, targetId, container);
            }
        });
    });
}

/**
 * Reorder priorities after drag-and-drop
 */
function reorderPriorities(draggedId, targetId, container) {
    // Find indices
    const draggedIndex = boardState.priorities.findIndex(p => p.id === draggedId);
    const targetIndex = boardState.priorities.findIndex(p => p.id === targetId);

    if (draggedIndex === -1 || targetIndex === -1) return;

    // Remove dragged item and insert at target position
    const [draggedItem] = boardState.priorities.splice(draggedIndex, 1);
    boardState.priorities.splice(targetIndex, 0, draggedItem);

    // Update order values for all priorities
    boardState.priorities.forEach((p, index) => {
        p.order = index + 1;
    });

    // Send to C# and update UI
    sendToCSharp('ReorderPriorities', { priorities: boardState.priorities.map(p => ({ id: p.id, order: p.order })) });
    updatePriorityFilterOptions();
    reinitializePriorityPopover();
    renderPrioritiesList(container);

    if (CONFIG.debug) {
        console.log('Reordered priorities:', boardState.priorities.map(p => p.name));
    }
}

/**
 * Show add/edit priority dialog
 */
function showAddEditPriorityDialog(priority, onSaveCallback) {
    const isEdit = priority !== null;
    const formData = {
        name: isEdit ? priority.name : '',
        color: isEdit ? priority.color : '#1976d2',
        order: isEdit ? (priority.order || 0) : boardState.priorities.length + 1
    };

    const popup = $('<div>').appendTo('body').dxPopup({
        title: isEdit ? 'Edit Priority' : 'Add Priority',
        width: 350,
        height: 'auto',
        showTitle: true,
        visible: true,
        dragEnabled: true,
        closeOnOutsideClick: true,
        contentTemplate: function(container) {
            const form = $('<div>').appendTo(container);

            form.dxForm({
                formData: formData,
                items: [
                    {
                        dataField: 'name',
                        label: { text: 'Priority Name' },
                        validationRules: [{ type: 'required', message: 'Name is required' }]
                    },
                    {
                        dataField: 'color',
                        label: { text: 'Color' },
                        editorType: 'dxColorBox'
                    },
                    {
                        dataField: 'order',
                        label: { text: 'Display Order' },
                        editorType: 'dxNumberBox',
                        editorOptions: { min: 1, showSpinButtons: true }
                    }
                ]
            });

            $('<div>').css({ marginTop: '20px', display: 'flex', justifyContent: 'flex-end', gap: '10px' }).append(
                $('<div>').dxButton({
                    text: 'Save',
                    type: 'success',
                    onClick: function() {
                        const formInstance = form.dxForm('instance');
                        const result = formInstance.validate();
                        if (result.isValid) {
                            const data = formInstance.option('formData');
                            if (isEdit) {
                                updatePriority(priority.id, data.name, data.color, data.order);
                            } else {
                                createPriority(data.name, data.color, data.order);
                            }
                            popup.dxPopup('instance').hide();
                            if (onSaveCallback) onSaveCallback();
                        }
                    }
                }),
                $('<div>').dxButton({
                    text: 'Cancel',
                    onClick: function() {
                        popup.dxPopup('instance').hide();
                    }
                })
            ).appendTo(container);
        },
        onHidden: function() {
            popup.remove();
        }
    });
}

/**
 * Create a new priority
 */
function createPriority(name, color, order) {
    // Generate unique ID
    const existingIds = boardState.priorities.map(p => p.id);
    let newId = name.toLowerCase().replace(/\s+/g, '-').replace(/[^a-z0-9-]/g, '');
    let counter = 1;
    while (existingIds.includes(newId)) {
        newId = `${name.toLowerCase().replace(/\s+/g, '-')}-${counter}`;
        counter++;
    }

    const newPriority = {
        id: newId,
        name: name,
        color: color,
        bgColor: lightenColor(color, 0.9),
        order: order
    };
    boardState.priorities.push(newPriority);
    sendToCSharp('CreatePriority', { priority: newPriority });
    updatePriorityFilterOptions();
    reinitializePriorityPopover();
    if (CONFIG.debug) {
        console.log('Created priority:', newPriority);
    }
}

/**
 * Update an existing priority
 */
function updatePriority(priorityId, name, color, order) {
    const priority = boardState.priorities.find(p => p.id === priorityId);
    if (priority) {
        priority.name = name;
        priority.color = color;
        priority.bgColor = lightenColor(color, 0.9);
        priority.order = order;
        sendToCSharp('UpdatePriority', { priorityId: priorityId, name: name, color: color, order: order });
        updatePriorityFilterOptions();
        reinitializePriorityPopover();
        renderBoard();
        if (CONFIG.debug) {
            console.log('Updated priority:', priority);
        }
    }
}

/**
 * Delete a priority
 */
function deletePriority(priorityId) {
    // Check if any cards use this priority
    const cardsUsingPriority = boardState.cards.filter(c => c.priority === priorityId);
    if (cardsUsingPriority.length > 0) {
        DevExpress.ui.notify('Cannot delete priority that is in use by cards', 'warning', 3000);
        return;
    }

    // Ensure at least one priority remains
    if (boardState.priorities.length <= 1) {
        DevExpress.ui.notify('At least one priority must exist', 'warning', 3000);
        return;
    }

    boardState.priorities = boardState.priorities.filter(p => p.id !== priorityId);
    sendToCSharp('DeletePriority', { priorityId: priorityId });
    updatePriorityFilterOptions();
    reinitializePriorityPopover();
    if (CONFIG.debug) {
        console.log('Deleted priority:', priorityId);
    }
}

/**
 * Reinitialize priority popover with updated priorities
 */
function reinitializePriorityPopover() {
    // Destroy and recreate the popover to update its content
    if (priorityPopover) {
        priorityPopover.dispose();
        const popoverEl = document.getElementById('priorityPopover');
        if (popoverEl) {
            popoverEl.remove();
        }
    }
    initializePriorityPopover();
}

/**
 * Show label manager dialog
 */
function showLabelManagerDialog() {
    if (typeof DevExpress === 'undefined') {
        alert('Label manager requires DevExtreme');
        return;
    }

    let labelsListContainer;

    const popup = $('<div>').appendTo('body').dxPopup({
        title: 'Manage Labels',
        width: 500,
        height: 600,
        showTitle: true,
        visible: true,
        dragEnabled: true,
        closeOnOutsideClick: true,
        contentTemplate: function(container) {
            // Add Label button
            $('<div>').css({ marginBottom: '15px' }).dxButton({
                text: 'Add Label',
                icon: 'add',
                type: 'success',
                onClick: function() {
                    showAddEditLabelDialog(null, function() {
                        renderLabelsList(labelsListContainer);
                    });
                }
            }).appendTo(container);

            // Labels list container
            labelsListContainer = $('<div>').css({
                maxHeight: '400px',
                overflowY: 'auto',
                border: '1px solid #ddd',
                borderRadius: '4px',
                padding: '10px'
            }).appendTo(container);

            renderLabelsList(labelsListContainer);

            // Close button
            $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                $('<div>').dxButton({
                    text: 'Close',
                    onClick: function() {
                        popup.dxPopup('instance').hide();
                    }
                })
            ).appendTo(container);
        },
        onHidden: function() {
            popup.remove();
        }
    });
}

/**
 * Render labels list in the label manager
 */
function renderLabelsList(container) {
    container.empty();

    if (boardState.labels.length === 0) {
        $('<div>').css({ padding: '30px', textAlign: 'center', color: '#999' })
            .text('No labels defined yet')
            .appendTo(container);
        return;
    }

    // Sort labels alphabetically
    const sortedLabels = [...boardState.labels].sort((a, b) =>
        a.name.localeCompare(b.name, undefined, { sensitivity: 'base' })
    );

    sortedLabels.forEach(label => {
        const labelEl = $('<div>').css({
            padding: '12px',
            marginBottom: '8px',
            backgroundColor: '#f5f7fa',
            borderRadius: '4px',
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'space-between'
        }).appendTo(container);

        // Label preview and name
        const labelInfo = $('<div>').css({ display: 'flex', alignItems: 'center', gap: '10px' }).appendTo(labelEl);
        $('<span>').css({
            width: '80px',
            height: '24px',
            backgroundColor: label.colorHex,
            borderRadius: '12px',
            display: 'inline-block'
        }).appendTo(labelInfo);
        $('<span>').css({ fontWeight: '500' }).text(label.name).appendTo(labelInfo);

        // Action buttons
        const actions = $('<div>').css({ display: 'flex', gap: '5px' }).appendTo(labelEl);

        $('<div>').dxButton({
            icon: 'edit',
            hint: 'Edit',
            onClick: function() {
                showAddEditLabelDialog(label, function() {
                    renderLabelsList(container);
                });
            }
        }).appendTo(actions);

        $('<div>').dxButton({
            icon: 'trash',
            hint: 'Delete',
            type: 'danger',
            onClick: function() {
                DevExpress.ui.dialog.confirm('Delete this label? It will be removed from all cards.', 'Confirm Delete')
                    .then(function(confirmed) {
                        if (confirmed) {
                            deleteLabel(label.id);
                            renderLabelsList(container);
                        }
                    });
            }
        }).appendTo(actions);
    });
}

/**
 * Show add/edit label dialog
 */
function showAddEditLabelDialog(label, onSaveCallback) {
    const isEdit = label !== null;
    const formData = {
        name: isEdit ? label.name : '',
        colorHex: isEdit ? label.colorHex : '#1976d2'
    };

    const popup = $('<div>').appendTo('body').dxPopup({
        title: isEdit ? 'Edit Label' : 'Add Label',
        width: 350,
        height: 'auto',
        showTitle: true,
        visible: true,
        dragEnabled: true,
        closeOnOutsideClick: true,
        contentTemplate: function(container) {
            const form = $('<div>').appendTo(container);

            form.dxForm({
                formData: formData,
                items: [
                    {
                        dataField: 'name',
                        label: { text: 'Label Name' },
                        validationRules: [{ type: 'required', message: 'Name is required' }]
                    },
                    {
                        dataField: 'colorHex',
                        label: { text: 'Color' },
                        editorType: 'dxColorBox'
                    }
                ]
            });

            $('<div>').css({ marginTop: '20px', textAlign: 'right' }).append(
                $('<div>').dxButton({
                    text: 'Save',
                    type: 'success',
                    onClick: function() {
                        const formInstance = form.dxForm('instance');
                        const result = formInstance.validate();
                        if (result.isValid) {
                            const data = formInstance.option('formData');
                            if (isEdit) {
                                updateLabel(label.id, data.name, data.colorHex);
                            } else {
                                createLabel(data.name, data.colorHex);
                            }
                            if (onSaveCallback) onSaveCallback();
                            popup.dxPopup('instance').hide();
                        }
                    }
                }),
                $('<div>').css({ display: 'inline-block', marginLeft: '10px' }).dxButton({
                    text: 'Cancel',
                    onClick: function() {
                        popup.dxPopup('instance').hide();
                    }
                })
            ).appendTo(container);
        },
        onHidden: function() {
            popup.remove();
        }
    });
}

/**
 * Create a new label
 */
function createLabel(name, colorHex) {
    const newId = Math.max(0, ...boardState.labels.map(l => l.id)) + 1;
    const newLabel = {
        id: newId,
        name: name,
        colorHex: colorHex
    };
    boardState.labels.push(newLabel);
    sendToCSharp('CreateLabel', { label: newLabel });
    updateLabelFilterOptions();
    if (CONFIG.debug) {
        console.log('Created label:', newLabel);
    }
}

/**
 * Update an existing label
 */
function updateLabel(labelId, name, colorHex) {
    const label = boardState.labels.find(l => l.id === labelId);
    if (label) {
        label.name = name;
        label.colorHex = colorHex;
        sendToCSharp('UpdateLabel', { labelId: labelId, name: name, colorHex: colorHex });
        renderBoard();
        if (CONFIG.debug) {
            console.log('Updated label:', label);
        }
    }
}

/**
 * Delete a label
 */
function deleteLabel(labelId) {
    boardState.labels = boardState.labels.filter(l => l.id !== labelId);

    // Remove label from all cards
    boardState.cards.forEach(card => {
        if (card.labelIds) {
            card.labelIds = card.labelIds.filter(id => id !== labelId);
        }
    });

    sendToCSharp('DeleteLabel', { labelId: labelId });
    renderBoard();
    if (CONFIG.debug) {
        console.log('Deleted label:', labelId);
    }
}

/**
 * Render label selector for card dialog
 */
function renderLabelSelector(container, selectedLabelIds) {
    if (boardState.labels.length === 0) {
        $('<div>').css({ padding: '10px', color: '#999', fontSize: '12px' })
            .text('No labels available. Create labels first.')
            .appendTo(container);
        return;
    }

    const labelCheckboxes = $('<div>').css({
        display: 'flex',
        flexDirection: 'column',
        gap: '8px',
        maxHeight: '150px',
        overflowY: 'auto',
        padding: '10px',
        border: '1px solid #ddd',
        borderRadius: '4px'
    }).appendTo(container);

    // Sort labels alphabetically
    const sortedLabels = [...boardState.labels].sort((a, b) =>
        a.name.localeCompare(b.name, undefined, { sensitivity: 'base' })
    );

    sortedLabels.forEach(label => {
        const isChecked = selectedLabelIds.includes(label.id);

        const labelRow = $('<div>').css({
            display: 'flex',
            alignItems: 'center',
            gap: '8px'
        }).appendTo(labelCheckboxes);

        $('<div>').dxCheckBox({
            value: isChecked,
            text: label.name,
            onValueChanged: function(e) {
                if (e.value) {
                    if (!selectedLabelIds.includes(label.id)) {
                        selectedLabelIds.push(label.id);
                    }
                } else {
                    const index = selectedLabelIds.indexOf(label.id);
                    if (index > -1) {
                        selectedLabelIds.splice(index, 1);
                    }
                }
            }
        }).appendTo(labelRow);

        $('<span>').css({
            width: '50px',
            height: '20px',
            backgroundColor: label.colorHex,
            borderRadius: '10px',
            display: 'inline-block',
            marginLeft: 'auto'
        }).appendTo(labelRow);
    });
}

/**
 * Show label manager dialog for a specific card
 * Modal dialog for adding/removing labels from a card
 */
function showCardLabelManagerDialog(card) {
    if (typeof DevExpress === 'undefined') {
        alert('Label manager requires DevExtreme');
        return;
    }

    // Create a working copy of label IDs
    const workingLabelIds = card.labelIds ? [...card.labelIds] : [];

    const popup = $('<div>').appendTo('body').dxPopup({
        title: 'Manage Card Labels',
        width: 400,
        height: 'auto',
        maxHeight: '80vh',
        showTitle: true,
        visible: true,
        dragEnabled: true,
        closeOnOutsideClick: true,
        contentTemplate: function(container) {
            // Card title reference
            $('<div>').css({
                marginBottom: '15px',
                padding: '10px',
                backgroundColor: '#f5f7fa',
                borderRadius: '4px',
                borderLeft: `4px solid ${card.color || '#1976d2'}`
            }).append(
                $('<div>').css({ fontWeight: '600', color: '#333' }).text(card.title)
            ).appendTo(container);

            // Section label
            $('<div>').css({
                marginBottom: '10px',
                fontWeight: '500',
                color: '#666'
            }).text('Select labels for this card:').appendTo(container);

            // Labels container
            const labelsContainer = $('<div>').appendTo(container);

            if (boardState.labels.length === 0) {
                $('<div>').css({
                    padding: '20px',
                    textAlign: 'center',
                    color: '#999'
                }).text('No labels available. Create labels using the toolbar menu.').appendTo(labelsContainer);
            } else {
                const labelList = $('<div>').css({
                    maxHeight: '300px',
                    overflowY: 'auto',
                    border: '1px solid #ddd',
                    borderRadius: '4px',
                    padding: '8px'
                }).appendTo(labelsContainer);

                // Sort labels alphabetically
                const sortedLabels = [...boardState.labels].sort((a, b) =>
                    a.name.localeCompare(b.name, undefined, { sensitivity: 'base' })
                );

                sortedLabels.forEach(label => {
                    const isChecked = workingLabelIds.includes(label.id);

                    const labelRow = $('<div>').css({
                        display: 'flex',
                        alignItems: 'center',
                        padding: '8px',
                        marginBottom: '4px',
                        borderRadius: '4px',
                        cursor: 'pointer',
                        transition: 'background-color 0.2s'
                    }).hover(
                        function() { $(this).css('backgroundColor', '#f0f0f0'); },
                        function() { $(this).css('backgroundColor', 'transparent'); }
                    ).appendTo(labelList);

                    $('<div>').dxCheckBox({
                        value: isChecked,
                        onValueChanged: function(e) {
                            if (e.value) {
                                if (!workingLabelIds.includes(label.id)) {
                                    workingLabelIds.push(label.id);
                                }
                            } else {
                                const index = workingLabelIds.indexOf(label.id);
                                if (index > -1) {
                                    workingLabelIds.splice(index, 1);
                                }
                            }
                        }
                    }).appendTo(labelRow);

                    $('<span>').css({
                        marginLeft: '10px',
                        flex: 1,
                        fontWeight: '500'
                    }).text(label.name).appendTo(labelRow);

                    $('<span>').css({
                        width: '60px',
                        height: '20px',
                        backgroundColor: label.colorHex,
                        borderRadius: '10px',
                        display: 'inline-block'
                    }).appendTo(labelRow);
                });
            }

            // Buttons
            $('<div>').css({
                marginTop: '20px',
                display: 'flex',
                justifyContent: 'flex-end',
                gap: '10px'
            }).append(
                $('<div>').dxButton({
                    text: 'Save',
                    type: 'success',
                    onClick: function() {
                        card.labelIds = [...workingLabelIds];
                        updateCard(card);
                        popup.dxPopup('instance').hide();
                    }
                }),
                $('<div>').dxButton({
                    text: 'Cancel',
                    onClick: function() {
                        popup.dxPopup('instance').hide();
                    }
                })
            ).appendTo(container);
        },
        onHidden: function() {
            popup.remove();
        }
    });
}

/**
 * Initialize label filter (legacy - now handled by filter popup)
 */
function initializeLabelFilter() {
    // No longer needed - filter popup handles labels
}

/**
 * Filter cards by label (legacy - now uses multi-select in filter popup)
 */
function filterByLabel(labelId) {
    // Convert single label to array format for backwards compatibility
    if (labelId) {
        boardState.currentLabelFilters = [labelId];
    } else {
        boardState.currentLabelFilters = [];
    }
    applyAllFilters();
}

/**
 * Update label filter options (legacy - no longer needed)
 */
function updateLabelFilterOptions() {
    // Labels are now shown dynamically in the filter popup
    // This is kept for backwards compatibility with setLabels()
}

    // Global functions for labels
    window.showLabelManagerDialog = showLabelManagerDialog;
    window.setLabels = function(labelsData) {
        if (typeof labelsData === 'string') {
            boardState.labels = JSON.parse(labelsData);
        } else {
            boardState.labels = labelsData || [];
        }
        updateLabelFilterOptions();
    };

    /**
     * Request and show order details sidebar for a card
     */
    function showOrderDetailsSidebar(cardId) {
        orderSidebarState.currentCardId = cardId;
        sendToCSharp('GetOrderDetails', { cardId: cardId });
    }

    /**
     * Render the order details sidebar with data from C#
     */
    function renderOrderSidebar(data) {
        // Remove existing sidebar if present
        const existingOverlay = document.querySelector('.order-sidebar-overlay');
        const existingSidebar = document.querySelector('.order-sidebar');
        if (existingOverlay) existingOverlay.remove();
        if (existingSidebar) existingSidebar.remove();

        // Create overlay
        const overlay = document.createElement('div');
        overlay.className = 'order-sidebar-overlay';
        overlay.addEventListener('click', closeOrderSidebar);
        document.body.appendChild(overlay);

        // Create sidebar
        const sidebar = document.createElement('div');
        sidebar.className = 'order-sidebar';

        if (!data.hasOrder) {
            sidebar.innerHTML = `
                <div class="order-sidebar-header">
                    <h2>Order Details</h2>
                    <button class="order-sidebar-close" onclick="closeOrderSidebar()">&times;</button>
                </div>
                <div class="order-sidebar-content">
                    <div class="order-sidebar-no-order">
                        <i class="dx-icon dx-icon-info"></i>
                        <p>No order is linked to this card.</p>
                    </div>
                </div>
            `;
        } else {
            const order = data.order;
            const customer = data.customer;
            const salesperson = data.salesperson;
            const items = data.items || [];
            const activity = data.activity || [];

            sidebar.innerHTML = `
                <div class="order-sidebar-header">
                    <h2>Order ${escapeHtml(order.orderNumber)}</h2>
                    <button class="order-sidebar-close" onclick="closeOrderSidebar()">&times;</button>
                </div>
                <div class="order-sidebar-content">
                    <!-- Order Information -->
                    <div class="order-section">
                        <div class="order-section-header">
                            <i class="dx-icon dx-icon-doc"></i>
                            <h3>Order Information</h3>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Order #:</span>
                            <span class="order-field-value">${escapeHtml(order.orderNumber)}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Status:</span>
                            <span class="order-field-value">
                                <span class="order-status ${order.status}">${escapeHtml(order.status)}</span>
                            </span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Order Date:</span>
                            <span class="order-field-value">${formatDate(order.orderDate)}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Required By:</span>
                            <span class="order-field-value">${order.requiredDate ? formatDate(order.requiredDate) : '—'}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Shipped:</span>
                            <span class="order-field-value">${order.shippedDate ? formatDate(order.shippedDate) : '—'}</span>
                        </div>
                        ${order.notes ? `
                        <div class="order-field">
                            <span class="order-field-label">Notes:</span>
                            <span class="order-field-value">${escapeHtml(order.notes)}</span>
                        </div>
                        ` : ''}
                    </div>

                    <!-- Customer Information -->
                    <div class="order-section">
                        <div class="order-section-header">
                            <i class="dx-icon dx-icon-user"></i>
                            <h3>Customer</h3>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Company:</span>
                            <span class="order-field-value">${escapeHtml(customer.companyName)}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Contact:</span>
                            <span class="order-field-value">${escapeHtml(customer.contactName || '—')}${customer.contactTitle ? ' (' + escapeHtml(customer.contactTitle) + ')' : ''}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Phone:</span>
                            <span class="order-field-value">${escapeHtml(customer.phone || '—')}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Email:</span>
                            <span class="order-field-value">${escapeHtml(customer.email || '—')}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Address:</span>
                            <span class="order-field-value">${escapeHtml(customer.address || '—')}</span>
                        </div>
                    </div>

                    <!-- Salesperson Information -->
                    <div class="order-section">
                        <div class="order-section-header">
                            <i class="dx-icon dx-icon-card"></i>
                            <h3>Salesperson</h3>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Name:</span>
                            <span class="order-field-value">${escapeHtml(salesperson.name || '—')}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Email:</span>
                            <span class="order-field-value">${escapeHtml(salesperson.email || '—')}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Phone:</span>
                            <span class="order-field-value">${escapeHtml(salesperson.phone || '—')}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Region:</span>
                            <span class="order-field-value">${escapeHtml(salesperson.region || '—')}</span>
                        </div>
                        <div class="order-field">
                            <span class="order-field-label">Commission:</span>
                            <span class="order-field-value">${salesperson.commissionRate ? (salesperson.commissionRate * 100).toFixed(1) + '%' : '—'}</span>
                        </div>
                    </div>

                    <!-- Line Items -->
                    <div class="order-section">
                        <div class="order-section-header">
                            <i class="dx-icon dx-icon-box"></i>
                            <h3>Line Items</h3>
                        </div>
                        <table class="order-items-table">
                            <thead>
                                <tr>
                                    <th>Product</th>
                                    <th>Qty</th>
                                    <th class="amount">Price</th>
                                    <th class="amount">Total</th>
                                </tr>
                            </thead>
                            <tbody>
                                ${items.map(item => `
                                    <tr>
                                        <td>
                                            <strong>${escapeHtml(item.productCode)}</strong><br>
                                            <small>${escapeHtml(item.productDescription)}</small>
                                        </td>
                                        <td>${item.quantity}</td>
                                        <td class="amount">$${item.unitPrice.toFixed(2)}</td>
                                        <td class="amount">$${item.lineTotal.toFixed(2)}</td>
                                    </tr>
                                `).join('')}
                                <tr class="order-items-total">
                                    <td colspan="3" style="text-align: right;">Subtotal:</td>
                                    <td class="amount">$${order.subtotal.toFixed(2)}</td>
                                </tr>
                                <tr>
                                    <td colspan="3" style="text-align: right;">Tax:</td>
                                    <td class="amount">$${order.taxAmount.toFixed(2)}</td>
                                </tr>
                                <tr>
                                    <td colspan="3" style="text-align: right;">Shipping:</td>
                                    <td class="amount">$${order.shippingAmount.toFixed(2)}</td>
                                </tr>
                                <tr class="order-items-total">
                                    <td colspan="3" style="text-align: right;"><strong>Total:</strong></td>
                                    <td class="amount"><strong>$${order.totalAmount.toFixed(2)}</strong></td>
                                </tr>
                            </tbody>
                        </table>
                    </div>

                    <!-- Activity Timeline -->
                    <div class="order-section">
                        <div class="order-section-header">
                            <i class="dx-icon dx-icon-clock"></i>
                            <h3>Activity</h3>
                        </div>
                        <div class="activity-timeline">
                            ${activity.map(item => `
                                <div class="activity-item ${item.activityType}">
                                    <div class="activity-description">${escapeHtml(item.description)}</div>
                                    <div class="activity-meta">${escapeHtml(item.performedBy)} — ${formatDateTime(item.performedAt)}</div>
                                </div>
                            `).join('')}
                        </div>
                    </div>
                </div>
            `;
        }

        document.body.appendChild(sidebar);

        // Trigger animation with double RAF for reliable transition
        requestAnimationFrame(() => {
            requestAnimationFrame(() => {
                overlay.classList.add('visible');
                sidebar.classList.add('open');
            });
        });

        orderSidebarState.isOpen = true;
    }

    /**
     * Close the order details sidebar
     */
    function closeOrderSidebar() {
        const overlay = document.querySelector('.order-sidebar-overlay');
        const sidebar = document.querySelector('.order-sidebar');

        if (sidebar) {
            sidebar.classList.remove('open');
        }
        if (overlay) {
            overlay.classList.remove('visible');
        }

        // Remove after animation completes (350ms matches CSS transition)
        setTimeout(() => {
            if (overlay) overlay.remove();
            if (sidebar) sidebar.remove();
        }, 350);

        orderSidebarState.isOpen = false;
        orderSidebarState.currentCardId = null;
    }

    /**
     * Format date for display
     */
    function formatDate(dateStr) {
        if (!dateStr) return '—';
        try {
            const date = new Date(dateStr);
            return date.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' });
        } catch (e) {
            return dateStr;
        }
    }

    /**
     * Format datetime for display
     */
    function formatDateTime(dateStr) {
        if (!dateStr) return '—';
        try {
            const date = new Date(dateStr);
            return date.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' }) +
                   ' ' + date.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit' });
        } catch (e) {
            return dateStr;
        }
    }

    // Global functions for order sidebar
    window.closeOrderSidebar = closeOrderSidebar;
    window.handleOrderDetailsResponse = function(response) {
        if (response && response.data && response.data.orderDetails) {
            renderOrderSidebar(response.data.orderDetails);
        }
    };

    // Initialize when DOM is ready
    if (typeof $ !== 'undefined') {
        $(function() {
            initializeControl();
        });
    } else {
        document.addEventListener('DOMContentLoaded', function() {
            initializeControl();
        });
    }

})();
