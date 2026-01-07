using System;
using System.Runtime.InteropServices;

namespace WebKanBanCOM
{
    /// <summary>
    /// Main COM interface for the WebKanBanCOM Control.
    /// This defines all properties and methods that Clarion can call.
    /// </summary>
    [ComVisible(true)]
    [Guid("132A6990-12A5-4353-98AA-7143FDF4E58D")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IWebKanBanCOMControl
    {
        #region Base Properties

        /// <summary>
        /// Gets whether WebView2 is fully initialized and ready.
        /// </summary>
        [DispId(1)]
        bool IsReady { get; }

        /// <summary>
        /// Gets the last error message.
        /// </summary>
        [DispId(2)]
        string LastError { get; }

        /// <summary>
        /// Gets the current source URL.
        /// </summary>
        [DispId(3)]
        string Source { get; }

        #endregion

        #region Kanban Properties

        /// <summary>
        /// Gets or sets the database connection string for SQLite.
        /// </summary>
        [DispId(10)]
        string DatabasePath { get; set; }

        /// <summary>
        /// Gets or sets the JSON data for the Kanban board columns.
        /// Format: [{"id": "todo", "title": "To Do"}, {"id": "inprogress", "title": "In Progress"}, {"id": "done", "title": "Done"}]
        /// </summary>
        [DispId(11)]
        string ColumnsJson { get; set; }

        /// <summary>
        /// Gets or sets the JSON data for the Kanban cards.
        /// Format: [{"id": 1, "title": "Task 1", "column": "todo", "priority": "high", "color": "#ff0000", "dueDate": "2025-12-31"}]
        /// </summary>
        [DispId(12)]
        string CardsJson { get; set; }

        /// <summary>
        /// Gets or sets the JSON data for swimlanes.
        /// Format: [{"id": "frontend", "title": "Frontend"}, {"id": "backend", "title": "Backend"}]
        /// </summary>
        [DispId(13)]
        string SwimlanesJson { get; set; }

        /// <summary>
        /// Gets or sets whether swimlanes are enabled.
        /// </summary>
        [DispId(14)]
        bool SwimlanesEnabled { get; set; }

        /// <summary>
        /// Gets the currently selected card ID, or 0 if none selected.
        /// </summary>
        [DispId(15)]
        int SelectedCardId { get; }

        #endregion

        #region Board Properties

        /// <summary>
        /// Gets the current board ID.
        /// </summary>
        [DispId(16)]
        string CurrentBoardId { get; }

        /// <summary>
        /// Gets the current board name.
        /// </summary>
        [DispId(17)]
        string CurrentBoardName { get; }

        /// <summary>
        /// Gets JSON array of all boards in the database.
        /// Format: [{"id": "...", "name": "...", "isDefault": true}, ...]
        /// </summary>
        [DispId(18)]
        string BoardsJson { get; }

        /// <summary>
        /// Gets the total count of boards in the database.
        /// </summary>
        [DispId(19)]
        int BoardCount { get; }

        #endregion

        #region Base Methods

        /// <summary>
        /// Navigate to a URL.
        /// </summary>
        /// <param name="url">The URL to navigate to</param>
        [DispId(100)]
        void Navigate(string url);

        /// <summary>
        /// Refresh the current page.
        /// </summary>
        [DispId(101)]
        void Refresh();

        /// <summary>
        /// Execute JavaScript code in the current page.
        /// </summary>
        /// <param name="script">The JavaScript code to execute</param>
        [DispId(102)]
        void ExecuteScript(string script);

        /// <summary>
        /// Post a message to JavaScript.
        /// JavaScript can receive via: window.chrome.webview.addEventListener('message', handler)
        /// </summary>
        /// <param name="message">The message to send (string or JSON)</param>
        [DispId(103)]
        void PostMessage(string message);

        /// <summary>
        /// Displays control name and version information in a MessageBox.
        /// </summary>
        [DispId(104)]
        void About();

        #endregion

        #region Kanban Methods

        /// <summary>
        /// Loads the Kanban board with the current columns and cards data.
        /// </summary>
        [DispId(200)]
        void LoadBoard();

        /// <summary>
        /// Adds a new card to the specified column.
        /// </summary>
        /// <param name="title">Card title</param>
        /// <param name="columnId">Column ID to add the card to</param>
        /// <param name="priority">Priority: "low", "normal", or "high"</param>
        /// <param name="color">Card color in hex format (e.g., "#ff0000")</param>
        /// <returns>The ID of the newly created card</returns>
        [DispId(201)]
        int AddCard(string title, string columnId, string priority, string color);

        /// <summary>
        /// Removes a card by its ID.
        /// </summary>
        /// <param name="cardId">The ID of the card to remove</param>
        [DispId(202)]
        void RemoveCard(int cardId);

        /// <summary>
        /// Updates a card's properties.
        /// </summary>
        /// <param name="cardId">The ID of the card to update</param>
        /// <param name="title">New title (or empty to keep current)</param>
        /// <param name="priority">New priority (or empty to keep current)</param>
        /// <param name="color">New color (or empty to keep current)</param>
        /// <param name="dueDate">New due date in ISO format (or empty to keep current)</param>
        [DispId(203)]
        void UpdateCard(int cardId, string title, string priority, string color, string dueDate);

        /// <summary>
        /// Moves a card to a different column.
        /// </summary>
        /// <param name="cardId">The ID of the card to move</param>
        /// <param name="targetColumnId">The target column ID</param>
        /// <param name="targetIndex">The position within the column (0-based)</param>
        [DispId(204)]
        void MoveCard(int cardId, string targetColumnId, int targetIndex);

        /// <summary>
        /// Loads cards from the SQLite database.
        /// Requires DatabasePath to be set.
        /// </summary>
        /// <param name="tableName">The table name containing card data</param>
        [DispId(205)]
        void LoadCardsFromDatabase(string tableName);

        /// <summary>
        /// Saves all cards to the SQLite database.
        /// Requires DatabasePath to be set.
        /// </summary>
        /// <param name="tableName">The table name to save card data</param>
        [DispId(206)]
        void SaveCardsToDatabase(string tableName);

        /// <summary>
        /// Gets a card's data as JSON by its ID.
        /// </summary>
        /// <param name="cardId">The card ID</param>
        /// <returns>JSON string with card data</returns>
        [DispId(207)]
        string GetCardJson(int cardId);

        /// <summary>
        /// Filters cards by priority.
        /// </summary>
        /// <param name="priority">Priority to filter by ("all", "low", "normal", "high")</param>
        [DispId(208)]
        void FilterByPriority(string priority);

        /// <summary>
        /// Clears all filters and shows all cards.
        /// </summary>
        [DispId(209)]
        void ClearFilters();

        /// <summary>
        /// Sets a card's swimlane.
        /// </summary>
        /// <param name="cardId">The card ID</param>
        /// <param name="swimlaneId">The swimlane ID</param>
        [DispId(210)]
        void SetCardSwimlane(int cardId, string swimlaneId);

        /// <summary>
        /// Sets the database connection parameters for SQLite.
        /// </summary>
        /// <param name="databasePath">Path to the SQLite database file</param>
        /// <param name="password">Optional password for encrypted databases</param>
        [DispId(211)]
        void SetDatabaseConnection(string databasePath, string password);

        /// <summary>
        /// Tests the database connection.
        /// </summary>
        /// <returns>True if connection successful, false otherwise</returns>
        [DispId(212)]
        bool TestDatabaseConnection();

        /// <summary>
        /// Loads the Kanban board from a SQLite database file.
        /// Creates the database and KanbanCards table if they don't exist.
        /// </summary>
        /// <param name="filename">Path to the SQLite database file</param>
        /// <returns>True if loaded successfully, false otherwise</returns>
        [DispId(213)]
        bool LoadDatabase(string filename);

        /// <summary>
        /// Saves all cards to the currently loaded database.
        /// Requires LoadDatabase to be called first.
        /// </summary>
        /// <returns>True if saved successfully, false otherwise</returns>
        [DispId(214)]
        bool SaveDatabase();

        #endregion

        #region Column Management Methods

        /// <summary>
        /// Adds a new column to the board at the specified index.
        /// </summary>
        /// <param name="id">Unique column ID (or null to auto-generate)</param>
        /// <param name="title">Column title</param>
        /// <param name="insertIndex">Index to insert at (-1 to append at end)</param>
        [DispId(300)]
        void AddColumn(string id, string title, int insertIndex);

        /// <summary>
        /// Updates a column's settings from a JSON object.
        /// </summary>
        /// <param name="columnId">The column ID to update</param>
        /// <param name="settingsJson">JSON with properties to update (title, wipLimit, headerColor, headerTextColor, isCollapsed, description)</param>
        [DispId(301)]
        void UpdateColumn(string columnId, string settingsJson);

        /// <summary>
        /// Removes a column from the board.
        /// Fails if the column contains any cards.
        /// </summary>
        /// <param name="columnId">The column ID to remove</param>
        /// <returns>True if removed, false if column has cards or not found</returns>
        [DispId(302)]
        bool RemoveColumn(string columnId);

        /// <summary>
        /// Gets a column's data as JSON.
        /// </summary>
        /// <param name="columnId">The column ID</param>
        /// <returns>JSON string with column data</returns>
        [DispId(303)]
        string GetColumnJson(string columnId);

        /// <summary>
        /// Reorders columns based on a JSON array of column IDs.
        /// </summary>
        /// <param name="columnIdsJson">JSON array of column IDs in the new order</param>
        [DispId(304)]
        void ReorderColumns(string columnIdsJson);

        /// <summary>
        /// Sets the WIP (Work In Progress) limit for a column.
        /// </summary>
        /// <param name="columnId">The column ID</param>
        /// <param name="limit">The WIP limit (0 = unlimited)</param>
        [DispId(305)]
        void SetColumnWipLimit(string columnId, int limit);

        /// <summary>
        /// Toggles a column's collapsed state.
        /// </summary>
        /// <param name="columnId">The column ID</param>
        [DispId(306)]
        void ToggleColumnCollapse(string columnId);

        #endregion

        #region Board Management Methods

        /// <summary>
        /// Switches to a different board by ID.
        /// Loads all columns and cards for the specified board.
        /// </summary>
        /// <param name="boardId">The board ID to switch to</param>
        /// <returns>True if switch was successful</returns>
        [DispId(400)]
        bool SwitchBoard(string boardId);

        /// <summary>
        /// Creates a new board with the specified name.
        /// </summary>
        /// <param name="name">Display name for the new board</param>
        /// <param name="backgroundColor">Background color hex (e.g., "#ffffff")</param>
        /// <returns>The new board ID, or empty string on failure</returns>
        [DispId(401)]
        string CreateBoard(string name, string backgroundColor);

        /// <summary>
        /// Renames an existing board.
        /// </summary>
        /// <param name="boardId">The board ID to rename</param>
        /// <param name="newName">The new name</param>
        /// <returns>True if rename was successful</returns>
        [DispId(402)]
        bool RenameBoard(string boardId, string newName);

        /// <summary>
        /// Deletes a board and all its columns and cards.
        /// Cannot delete the last remaining board.
        /// </summary>
        /// <param name="boardId">The board ID to delete</param>
        /// <returns>True if deletion was successful</returns>
        [DispId(403)]
        bool DeleteBoard(string boardId);

        /// <summary>
        /// Gets a specific board's data as JSON.
        /// </summary>
        /// <param name="boardId">The board ID</param>
        /// <returns>JSON string with board data</returns>
        [DispId(404)]
        string GetBoardJson(string boardId);

        /// <summary>
        /// Duplicates an existing board with all its columns (optionally cards).
        /// </summary>
        /// <param name="sourceBoardId">The board to copy from</param>
        /// <param name="newName">Name for the new board</param>
        /// <param name="includeCards">Whether to copy cards as well</param>
        /// <returns>The new board ID, or empty string on failure</returns>
        [DispId(405)]
        string DuplicateBoard(string sourceBoardId, string newName, bool includeCards);

        /// <summary>
        /// Sets the display order for boards.
        /// </summary>
        /// <param name="boardIdsJson">JSON array of board IDs in desired order</param>
        [DispId(406)]
        void ReorderBoards(string boardIdsJson);

        #endregion

        #region Label Management Methods

        /// <summary>
        /// Creates a new label for the current board.
        /// </summary>
        /// <param name="name">Label name</param>
        /// <param name="colorHex">Label color in hex format (e.g., "#ff0000")</param>
        /// <returns>The new label ID, or empty string on failure</returns>
        [DispId(500)]
        string CreateLabel(string name, string colorHex);

        /// <summary>
        /// Updates an existing label.
        /// </summary>
        /// <param name="labelId">The label ID to update</param>
        /// <param name="name">New name (or empty to keep current)</param>
        /// <param name="colorHex">New color (or empty to keep current)</param>
        /// <returns>True if update was successful</returns>
        [DispId(501)]
        bool UpdateLabel(string labelId, string name, string colorHex);

        /// <summary>
        /// Deletes a label and removes it from all cards.
        /// </summary>
        /// <param name="labelId">The label ID to delete</param>
        /// <returns>True if deletion was successful</returns>
        [DispId(502)]
        bool DeleteLabel(string labelId);

        /// <summary>
        /// Adds a label to a card.
        /// </summary>
        /// <param name="cardId">The card ID</param>
        /// <param name="labelId">The label ID to add</param>
        /// <returns>True if successful</returns>
        [DispId(503)]
        bool AddLabelToCard(int cardId, string labelId);

        /// <summary>
        /// Removes a label from a card.
        /// </summary>
        /// <param name="cardId">The card ID</param>
        /// <param name="labelId">The label ID to remove</param>
        /// <returns>True if successful</returns>
        [DispId(504)]
        bool RemoveLabelFromCard(int cardId, string labelId);

        /// <summary>
        /// Gets all labels for the current board as JSON.
        /// </summary>
        /// <returns>JSON array of labels</returns>
        [DispId(505)]
        string GetLabelsJson();

        #endregion

        #region Search Methods

        /// <summary>
        /// Searches cards by title, description, and label names.
        /// Cards that don't match the query will be dimmed.
        /// </summary>
        /// <param name="query">Search query string (case-insensitive)</param>
        [DispId(600)]
        void Search(string query);

        /// <summary>
        /// Clears the current search and shows all cards normally.
        /// </summary>
        [DispId(601)]
        void ClearSearch();

        #endregion

        #region Order Details Methods

        /// <summary>
        /// Gets complete order details for a card as JSON.
        /// Returns JSON with hasOrder boolean and full order data if exists.
        /// Includes customer, salesperson, items, and activity.
        /// </summary>
        /// <param name="cardId">The card ID to get order details for</param>
        /// <returns>JSON string with order details or { "hasOrder": false } if no order exists</returns>
        [DispId(700)]
        string GetOrderDetailsJson(string cardId);

        /// <summary>
        /// Checks if an order exists for the given card ID.
        /// </summary>
        /// <param name="cardId">The card ID to check</param>
        /// <returns>True if an order exists for the card, false otherwise</returns>
        [DispId(701)]
        bool HasOrder(string cardId);

        #endregion
    }
}
